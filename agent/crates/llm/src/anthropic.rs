use crate::http::{read_error_response, request_id, HttpClientFactory};
use crate::normalize::cancelled;
use crate::stream::{finish_is_complete, tracked_json_body};
use crate::{
    ApiKeyResolver, BusinessError, Completion, CompletionFuture, CompletionRequest, ContentPart,
    LlmProvider, Message, ToolCall, Usage,
};
use base64::{engine::general_purpose::STANDARD, Engine as _};
use bytes::BytesMut;
use futures_util::StreamExt;
use serde_json::{json, Map, Value};
use std::collections::HashMap;
use std::path::PathBuf;
use std::sync::{atomic::AtomicBool, Arc, RwLock};
use suncode_common::HttpProxyConfiguration;
use tokio::sync::mpsc;
use tokio_util::sync::CancellationToken;

const ANTHROPIC_VERSION: &str = "2023-06-01";
const DEFAULT_MAX_TOKENS: u64 = 4096;

#[derive(Clone)]
pub struct AnthropicProvider {
    provider_id: String,
    provider_label: String,
    endpoint: String,
    keys: Arc<dyn ApiKeyResolver>,
    http: HttpClientFactory,
}

impl AnthropicProvider {
    #[allow(clippy::too_many_arguments)]
    pub fn new_with_network_configuration(
        provider_id: impl Into<String>,
        provider_label: impl Into<String>,
        endpoint: impl Into<String>,
        keys: Arc<dyn ApiKeyResolver>,
        verify_https_certificates: Arc<AtomicBool>,
        use_system_certificates: Arc<AtomicBool>,
        certificate_path: Arc<RwLock<Option<PathBuf>>>,
        proxy_configuration: Arc<RwLock<HttpProxyConfiguration>>,
    ) -> Self {
        Self {
            provider_id: provider_id.into(),
            provider_label: provider_label.into(),
            endpoint: endpoint.into().trim_end_matches('/').to_string(),
            keys,
            http: HttpClientFactory::new(
                verify_https_certificates,
                use_system_certificates,
                certificate_path,
                proxy_configuration,
            ),
        }
    }

    fn client(&self) -> Result<reqwest::Client, BusinessError> {
        self.http.client()
    }

    async fn complete_inner(
        &self,
        request: CompletionRequest<'_>,
        cancellation: &CancellationToken,
        deltas: mpsc::UnboundedSender<String>,
    ) -> Result<Completion, BusinessError> {
        let key = self.keys.api_key(&self.provider_id)?.ok_or_else(|| {
            BusinessError::new(
                "provider_unconfigured",
                format!("{} API key is not configured", self.provider_label),
            )
        })?;
        let (system, messages) = anthropic_messages(request.messages)?;
        let tools = anthropic_tools(&request);
        let mut body = json!({
            "model": request.wire_model,
            "max_tokens": request.max_output_tokens.unwrap_or(DEFAULT_MAX_TOKENS),
            "messages": messages,
        });
        if !system.is_empty() {
            body["system"] = Value::String(system);
        }
        if !tools.is_empty() {
            body["tools"] = Value::Array(tools);
        }
        if let Some(effort) = request.reasoning_effort {
            body["output_config"] = json!({"effort": effort});
        }
        let transfer_progress = request.transfer_progress.clone();
        let request_body = tracked_json_body(&body, transfer_progress.clone())?;

        let response = tokio::select! {
            _ = cancellation.cancelled() => return Err(cancelled()),
            value = self.client()?.post(format!("{}/messages", self.endpoint))
                .header("x-api-key", key)
                .header("anthropic-version", ANTHROPIC_VERSION)
                .header(reqwest::header::CONTENT_TYPE, "application/json")
                .body(request_body)
                .send() => value.map_err(|error| crate::errors::transport_error(error, &self.provider_label, None, false))?,
        };
        let provider_request_id = request_id(response.headers());
        if !response.status().is_success() {
            return Err(read_error_response(
                response,
                &self.provider_label,
                request.wire_model,
                provider_request_id,
                &transfer_progress,
                cancellation,
            )
            .await);
        }
        let mut stream = response.bytes_stream();
        let mut response_body = BytesMut::new();
        loop {
            let chunk = tokio::select! {
                _ = cancellation.cancelled() => return Err(cancelled()),
                value = stream.next() => value,
            };
            let Some(chunk) = chunk else { break };
            // This adapter buffers the response; any received body may contain
            // generated text or tool calls, so recovery is conservative.
            let chunk = chunk.map_err(|error| {
                crate::errors::transport_error(
                    error,
                    &self.provider_label,
                    provider_request_id.clone(),
                    !response_body.is_empty(),
                )
            })?;
            let _ = transfer_progress.send(crate::TransferProgressDelta {
                uploaded_bytes: 0,
                downloaded_bytes: chunk.len() as u64,
            });
            response_body.extend_from_slice(&chunk);
        }
        let value = serde_json::from_slice::<Value>(&response_body).map_err(|error| {
            BusinessError::provider(
                "provider_protocol",
                format!("{} response was invalid: {error}", self.provider_label),
                false,
                provider_request_id.clone(),
            )
        })?;
        parse_completion(value, provider_request_id, &deltas)
    }
}

impl LlmProvider for AnthropicProvider {
    fn complete<'a>(
        &'a self,
        request: CompletionRequest<'a>,
        cancellation: &'a CancellationToken,
        deltas: mpsc::UnboundedSender<String>,
    ) -> CompletionFuture<'a> {
        Box::pin(self.complete_inner(request, cancellation, deltas))
    }
}

fn anthropic_tools(request: &CompletionRequest<'_>) -> Vec<Value> {
    let mut tools = request
        .tools
        .iter()
        .map(|tool| {
            json!({
                "name": tool.name,
                "description": tool.description,
                "input_schema": tool.parameters,
            })
        })
        .collect::<Vec<_>>();
    tools.extend(request.client_toolsets.iter().map(|toolset| {
        let mut entry = toolset
            .configuration
            .as_object()
            .cloned()
            .unwrap_or_default();
        entry.insert("type".into(), Value::String(toolset.type_name.clone()));
        Value::Object(entry)
    }));
    tools
}

fn anthropic_messages(messages: &[Message]) -> Result<(String, Vec<Value>), BusinessError> {
    let mut system = Vec::new();
    let toolsets = messages
        .iter()
        .flat_map(|message| message.tool_calls.iter())
        .filter_map(|call| {
            call.toolset_name
                .as_ref()
                .map(|name| (call.call_id.clone(), name.clone()))
        })
        .collect::<HashMap<_, _>>();
    let mut wire = Vec::new();
    for message in messages {
        if message.role == "system" {
            if message.content.iter().any(|part| part.kind != "text") {
                return Err(provider_protocol("Anthropic system messages must be text"));
            }
            system.push(message.text_content());
            continue;
        }
        let (role, blocks) = if message.role == "tool" {
            let tool_use_id = message
                .tool_call_id
                .as_deref()
                .ok_or_else(|| provider_protocol("tool result is missing its tool use ID"))?;
            let mut result = Map::from_iter([
                ("type".into(), Value::String("tool_result".into())),
                ("tool_use_id".into(), Value::String(tool_use_id.into())),
                (
                    "content".into(),
                    Value::Array(content_blocks(&message.content)?),
                ),
            ]);
            if let Some(toolset_name) = toolsets.get(tool_use_id) {
                result.insert("toolset_name".into(), Value::String(toolset_name.clone()));
            }
            ("user", vec![Value::Object(result)])
        } else {
            let role = match message.role.as_str() {
                "user" => "user",
                "assistant" => "assistant",
                _ => return Err(provider_protocol("Anthropic message role is unsupported")),
            };
            let mut blocks = content_blocks(&message.content)?;
            if role == "assistant" {
                blocks.extend(message.tool_calls.iter().map(|call| {
                    let mut block = json!({
                        "type": "tool_use",
                        "id": call.call_id,
                        "name": call.name,
                        "input": call.arguments,
                    });
                    if let Some(toolset_name) = &call.toolset_name {
                        block["toolset_name"] = Value::String(toolset_name.clone());
                    }
                    block
                }));
            }
            (role, blocks)
        };
        push_message(&mut wire, role, blocks);
    }
    Ok((system.join("\n\n"), wire))
}

fn push_message(messages: &mut Vec<Value>, role: &str, mut blocks: Vec<Value>) {
    if let Some(last) = messages.last_mut() {
        if last.get("role").and_then(Value::as_str) == Some(role) {
            if let Some(content) = last.get_mut("content").and_then(Value::as_array_mut) {
                content.append(&mut blocks);
                return;
            }
        }
    }
    messages.push(json!({"role": role, "content": blocks}));
}

fn content_blocks(parts: &[ContentPart]) -> Result<Vec<Value>, BusinessError> {
    parts
        .iter()
        .map(|part| match part.kind.as_str() {
            "text" => Ok(json!({"type": "text", "text": part.text})),
            "image_url" => {
                let (media_type, data) = parse_image_data_url(&part.text)?;
                Ok(json!({
                    "type": "image",
                    "source": {
                        "type": "base64",
                        "media_type": media_type,
                        "data": data,
                    }
                }))
            }
            _ => Err(provider_protocol("Anthropic content part is unsupported")),
        })
        .collect()
}

fn parse_image_data_url(value: &str) -> Result<(&str, &str), BusinessError> {
    let value = value
        .strip_prefix("data:")
        .ok_or_else(|| provider_protocol("Anthropic image content must be a data URL"))?;
    let (metadata, data) = value
        .split_once(',')
        .ok_or_else(|| provider_protocol("Anthropic image data URL is invalid"))?;
    let media_type = metadata
        .strip_suffix(";base64")
        .ok_or_else(|| provider_protocol("Anthropic image data URL must use base64"))?;
    if !matches!(
        media_type,
        "image/png" | "image/jpeg" | "image/gif" | "image/webp"
    ) {
        return Err(provider_protocol(
            "Anthropic image media type is unsupported",
        ));
    }
    STANDARD
        .decode(data)
        .map_err(|_| provider_protocol("Anthropic image data is invalid base64"))?;
    Ok((media_type, data))
}

fn parse_completion(
    value: Value,
    provider_request_id: Option<String>,
    deltas: &mpsc::UnboundedSender<String>,
) -> Result<Completion, BusinessError> {
    let content = value
        .get("content")
        .and_then(Value::as_array)
        .ok_or_else(|| provider_protocol("Anthropic response content is missing"))?;
    let mut text = Vec::new();
    let mut tool_calls = Vec::new();
    let finish_reason = value
        .get("stop_reason")
        .and_then(Value::as_str)
        .unwrap_or("incomplete");
    for block in content {
        match block.get("type").and_then(Value::as_str) {
            Some("text") => {
                let value = block
                    .get("text")
                    .and_then(Value::as_str)
                    .ok_or_else(|| provider_protocol("Anthropic text block is invalid"))?;
                text.push(value.to_string());
                let _ = deltas.send(value.to_string());
            }
            Some("tool_use") if finish_is_complete(finish_reason, true) => {
                tool_calls.push(ToolCall {
                    call_id: required_string(block, "id")?,
                    name: required_string(block, "name")?,
                    arguments: block
                        .get("input")
                        .filter(|input| input.is_object())
                        .cloned()
                        .ok_or_else(|| provider_protocol("Anthropic tool input is invalid"))?,
                    toolset_name: block
                        .get("toolset_name")
                        .and_then(Value::as_str)
                        .map(str::to_owned),
                })
            }
            Some(_) => {}
            None => return Err(provider_protocol("Anthropic content block type is missing")),
        }
    }
    let input_tokens = value
        .pointer("/usage/input_tokens")
        .and_then(Value::as_u64)
        .unwrap_or(0);
    let output_tokens = value
        .pointer("/usage/output_tokens")
        .and_then(Value::as_u64)
        .unwrap_or(0);
    Ok(Completion {
        text: text.join("\n"),
        tool_calls,
        finish_reason: finish_reason.to_string(),
        usage: Some(Usage {
            input_tokens,
            output_tokens,
            total_tokens: input_tokens.saturating_add(output_tokens),
            cache_read_tokens: value
                .pointer("/usage/cache_read_input_tokens")
                .and_then(Value::as_u64),
            cache_miss_tokens: None,
            cache_write_tokens: value
                .pointer("/usage/cache_creation_input_tokens")
                .and_then(Value::as_u64),
            reasoning_tokens: None,
        }),
        provider_request_id,
        provider_response_id: value.get("id").and_then(Value::as_str).map(str::to_owned),
    })
}

fn required_string(value: &Value, key: &str) -> Result<String, BusinessError> {
    value
        .get(key)
        .and_then(Value::as_str)
        .filter(|value| !value.is_empty())
        .map(str::to_owned)
        .ok_or_else(|| provider_protocol("Anthropic tool use block is invalid"))
}

fn provider_protocol(message: &'static str) -> BusinessError {
    BusinessError::provider("provider_protocol", message, false, None)
}

#[cfg(test)]
mod tests {
    use super::*;
    use axum::{
        body::Bytes, extract::Json, http::HeaderMap, response::IntoResponse, routing::post, Router,
    };
    use std::sync::atomic::AtomicBool;

    struct TestKeys;

    impl ApiKeyResolver for TestKeys {
        fn api_key(
            &self,
            provider_id: &str,
        ) -> Result<Option<String>, suncode_common::BusinessError> {
            Ok((provider_id == "anthropic").then(|| "anthropic-test-key".into()))
        }
    }

    async fn mock_messages(headers: HeaderMap, body: Bytes) -> impl IntoResponse {
        assert_eq!(
            headers
                .get("x-api-key")
                .and_then(|value| value.to_str().ok()),
            Some("anthropic-test-key")
        );
        let body: Value = serde_json::from_slice(&body).unwrap();
        assert_eq!(body["model"], "claude-test");
        (
            [("request-id", "anthropic-request-1")],
            Json(json!({
                "id":"msg_test",
                "content":[{"type":"text","text":"hello"}],
                "stop_reason":"end_turn",
                "usage":{"input_tokens":2,"output_tokens":1}
            })),
        )
    }

    #[tokio::test]
    async fn reports_upload_and_download_body_bytes() {
        let listener = tokio::net::TcpListener::bind("127.0.0.1:0").await.unwrap();
        let address = listener.local_addr().unwrap();
        let server = tokio::spawn(async move {
            axum::serve(
                listener,
                Router::new().route("/messages", post(mock_messages)),
            )
            .await
            .unwrap();
        });
        let provider = AnthropicProvider::new_with_network_configuration(
            "anthropic",
            "Anthropic",
            format!("http://{address}"),
            Arc::new(TestKeys),
            Arc::new(AtomicBool::new(true)),
            Arc::new(AtomicBool::new(true)),
            Arc::new(RwLock::new(None)),
            Arc::new(RwLock::new(HttpProxyConfiguration::default())),
        );
        let messages = vec![Message::text("user", "hello")];
        let (delta_sender, _delta_receiver) = mpsc::unbounded_channel();
        let (transfer_sender, mut transfer_receiver) = mpsc::unbounded_channel();
        let result = provider
            .complete(
                CompletionRequest {
                    messages: &messages,
                    wire_model: "claude-test",
                    tools: &[],
                    client_toolsets: &[],
                    reasoning_effort: None,
                    max_output_tokens: Some(1024),
                    transfer_progress: transfer_sender,
                },
                &CancellationToken::new(),
                delta_sender,
            )
            .await
            .unwrap();
        assert_eq!(result.text, "hello");
        let mut uploaded = 0_u64;
        let mut downloaded = 0_u64;
        while let Ok(progress) = transfer_receiver.try_recv() {
            uploaded += progress.uploaded_bytes;
            downloaded += progress.downloaded_bytes;
        }
        assert!(uploaded > 0);
        assert!(downloaded > 0);
        server.abort();
    }

    #[test]
    fn max_tokens_retains_text_and_usage_without_accepting_unfinished_tool_use() {
        for reason in ["max_tokens", "pause_turn", "tool_use"] {
            let (sender, mut receiver) = mpsc::unbounded_channel();
            let result = parse_completion(
                json!({
                    "id":"msg_1",
                    "content":[
                        {"type":"text","text":"partial"},
                        {"type":"tool_use","id":"a","name":"read","input":{}},
                        {"type":"tool_use","id":"b","name":"write","input":"{"}
                    ],
                    "stop_reason":reason,
                    "usage":{"input_tokens":5,"output_tokens":3}
                }),
                None,
                &sender,
            );
            if reason == "tool_use" {
                assert_eq!(result.unwrap_err().code, "provider_protocol");
                continue;
            }
            let completion = result.unwrap();
            assert_eq!(completion.finish_reason, reason);
            assert_eq!(completion.text, "partial");
            assert_eq!(receiver.try_recv().unwrap(), "partial");
            assert_eq!(completion.usage.unwrap().total_tokens, 8);
            assert!(completion.tool_calls.is_empty());
        }
    }

    #[test]
    fn preserves_computer_toolset_identity_and_image_results() {
        let assistant = Message {
            role: "assistant".into(),
            content: Vec::new(),
            tool_calls: vec![ToolCall {
                call_id: "toolu_1".into(),
                name: "screenshot".into(),
                arguments: json!({}),
                toolset_name: Some("computer".into()),
            }],
            tool_call_id: None,
        };
        let tool = Message {
            role: "tool".into(),
            content: vec![ContentPart {
                kind: "image_url".into(),
                text: "data:image/png;base64,iVBORw0KGgo=".into(),
            }],
            tool_calls: Vec::new(),
            tool_call_id: Some("toolu_1".into()),
        };
        let (_, messages) = anthropic_messages(&[assistant, tool]).unwrap();
        assert_eq!(messages[0]["content"][0]["toolset_name"], "computer");
        assert_eq!(messages[1]["content"][0]["toolset_name"], "computer");

        let (sender, _receiver) = mpsc::unbounded_channel();
        let completion = parse_completion(
            json!({
                "id":"msg_1",
                "content":[{
                    "type":"tool_use",
                    "id":"toolu_2",
                    "name":"left_click",
                    "toolset_name":"computer",
                    "input":{"coordinate":[10,20]}
                }],
                "stop_reason":"tool_use",
                "usage":{"input_tokens":10,"output_tokens":5}
            }),
            None,
            &sender,
        )
        .unwrap();
        assert_eq!(
            completion.tool_calls[0].toolset_name.as_deref(),
            Some("computer")
        );
    }
}
