//! Model requests, the iteration loop, and compaction for [`TurnLoop`]; see
//! `agent/turn_loop.rs`.

use super::support::*;
use super::*;

/// Additional attempts after the first; with 1s doubling backoff this spans
/// roughly 15s of waiting, still bounded by the turn deadline.
const MAX_PROVIDER_RETRIES: u32 = 4;

pub(super) fn provider_retry_allowed(error: &BusinessError) -> bool {
    error.retryable
        && matches!(error.code.as_str(), "transient" | "provider_protocol")
        && !is_context_overflow_error(error)
        && error.details["response_started"].as_bool() != Some(true)
}

pub(super) fn delegate_agent_definition() -> suncode_llm::ToolDefinition {
    suncode_llm::ToolDefinition {
        name: "delegate_agent".into(),
        description: suncode_agents::prompt::delegation(suncode_agents::specialists()),
        parameters: json!({
            "type": "object",
            "properties": {
                "agent": {
                    "type": "string",
                    "description": "Name of the specialist to delegate to.",
                    "enum": suncode_agents::specialists().iter().map(|agent| agent.name).collect::<Vec<_>>(),
                },
                "task": {
                    "type": "string",
                    "description": "Self-contained task for the specialist.",
                    "minLength": 1,
                    "maxLength": 16000
                }
            },
            "required": ["agent", "task"],
            "additionalProperties": false
        }),
    }
}

pub(super) fn skill_guidance(
    project_root: &str,
    user_directory: Option<&std::path::Path>,
) -> Option<String> {
    let catalog = suncode_skills::SkillCatalog::discover(
        &suncode_skills::DiscoveryOptions::for_user(project_root, user_directory),
    );
    Some(suncode_skills::render_available_skills(
        catalog.visible().cloned(),
    ))
}

pub(super) enum TurnStart {
    /// A new submission whose user message is appended to the session.
    Submit(Message),
    /// A new turn that continues from the persisted context of the failed turn.
    Retry,
    /// An already admitted turn resuming after approval or a question.
    Resume,
}

pub(super) use suncode_llm::finish_is_complete;

impl TurnLoop<'_> {
    pub(super) async fn effective_tools(
        &self,
    ) -> Result<Vec<suncode_llm::ToolDefinition>, BusinessError> {
        self.check_active()?;
        if !self
            .services
            .providers
            .supports_tool_use(&self.context.model)
        {
            return Ok(Vec::new());
        }
        let agent = self.context.agent();
        let mut tool_definitions = suncode_tool::definitions::all();
        let lsp_enabled = db_blocking(|| {
            self.services.store.language_servers().map(|servers| {
                servers.iter().any(|server| {
                    server.enabled
                        && server.config.project_id.as_deref()
                            == Some(self.context.project_id.as_str())
                })
            })
        })?;
        if agent.can_delegate {
            tool_definitions.push(delegate_agent_definition());
        }
        if agent.can_use_external_tools {
            // The static set already lists the built-in tools; add only
            // tools that providers contribute beyond it.
            let catalog = suncode_common::tool::CatalogContext {
                project_id: &self.context.project_id,
                computer_use: self
                    .services
                    .providers
                    .supports_computer_use(&self.context.model),
            };
            let provider_tools = self
                .wait_active(self.services.tool_providers.catalog(&catalog))
                .await?
                .into_iter()
                .filter(|tool| {
                    !tool_definitions
                        .iter()
                        .any(|existing| existing.name == tool.name)
                })
                .collect::<Vec<_>>();
            logging::debug(
                "agent.tools",
                format!(
                    "provider_catalog session={} project={} count={}",
                    self.context.session_id,
                    self.context.project_id,
                    provider_tools.len()
                ),
            );
            tool_definitions.extend(provider_tools);
        }
        // Host settings can narrow a restored snapshot after a restart.
        let host = self
            .services
            .config
            .runtime(&Default::default())
            .map_err(BusinessError::invalid)?;
        tool_definitions.retain(|definition| {
            let name = definition.name.as_str();
            let interactive = !self.services.non_interactive;
            self.context.allows_tool(name)
                && host
                    .tool_allowlist
                    .as_ref()
                    .is_none_or(|scope| scope.contains(name))
                && match name {
                    "question" => interactive && agent.can_ask_user,
                    "bash" => self.context.shell.is_some(),
                    "skill" => agent.can_use_skills,
                    _ if name.starts_with("browser_") => {
                        interactive && self.services.host_capabilities.browser_use
                    }
                    _ if name.starts_with("computer_") => {
                        interactive
                            && self.services.host_capabilities.computer_use
                            && self
                                .services
                                .providers
                                .supports_computer_use(&self.context.model)
                    }
                    _ if suncode_lsp::is_lsp_tool(name) => lsp_enabled,
                    _ => true,
                }
        });
        Ok(tool_definitions)
    }

    /// Retries one immutable provider request, never the tools that produced it.
    pub(super) async fn complete_with_retries(
        &mut self,
        provider: &ModelRoute,
        llm_messages: &[suncode_llm::Message],
        tool_definitions: &[suncode_llm::ToolDefinition],
    ) -> Result<suncode_llm::Completion, BusinessError> {
        for attempt in 0..=MAX_PROVIDER_RETRIES {
            self.check_active()?;
            let exchange_id = suncode_common::id::new(suncode_common::id::IdKind::Exchange);
            self.context.active_call_id = Some(exchange_id.clone());
            self.services.emit(
                &self.context.session_id,
                EventPayload::ProviderExchangeStarted(ProviderExchangeStartedPayload {
                    exchange_id: exchange_id.clone(),
                    turn_id: self.context.turn_id.clone(),
                    provider: provider.provider_id.clone(),
                    model_id: self.context.model.clone(),
                    wire_model: provider.wire_model.clone(),
                    iteration: self.context.iterations,
                }),
            )?;
            let result = {
                let mut response_started = false;
                let (delta_sender, mut delta_receiver) = mpsc::unbounded_channel();
                let (transfer_sender, mut transfer_receiver) = mpsc::unbounded_channel();
                let mut uploaded_bytes = 0_u64;
                let mut downloaded_bytes = 0_u64;
                let mut published_transfer = (0_u64, 0_u64);
                let mut transfer_tick = tokio::time::interval(Duration::from_millis(100));
                transfer_tick.set_missed_tick_behavior(tokio::time::MissedTickBehavior::Skip);
                let provider_call = provider.provider.complete(
                    CompletionRequest {
                        messages: llm_messages,
                        wire_model: &provider.wire_model,
                        tools: tool_definitions,
                        client_toolsets: &[],
                        reasoning_effort: self.context.reasoning_effort.as_deref(),
                        max_output_tokens: self
                            .services
                            .providers
                            .limits(&self.context.model)
                            .and_then(|limits| limits.max_output_tokens),
                        transfer_progress: transfer_sender,
                    },
                    &self.token,
                    delta_sender,
                );
                tokio::pin!(provider_call);
                let turn_remaining = self.context.remaining_time();
                let turn_deadline = tokio::time::sleep(turn_remaining);
                tokio::pin!(turn_deadline);
                let result = loop {
                    tokio::select! {
                        _ = self.token.cancelled() => break Err(BusinessError::new("cancelled", "Turn was cancelled")),
                        value = &mut provider_call => break value,
                        _ = &mut turn_deadline => break Err(BusinessError::new("turn_timeout", "Turn exceeded its wall-clock budget")),
                        Some(delta) = delta_receiver.recv() => {
                            response_started |= !delta.is_empty();
                            self.services.emit_live(&self.context.session_id, EventPayload::AssistantDelta(AssistantDeltaPayload { turn_id: self.context.turn_id.clone(), text: delta }));
                        }
                        Some(progress) = transfer_receiver.recv() => {
                            uploaded_bytes = uploaded_bytes.saturating_add(progress.uploaded_bytes);
                            downloaded_bytes = downloaded_bytes.saturating_add(progress.downloaded_bytes);
                        }
                        _ = transfer_tick.tick() => {
                            if published_transfer != (uploaded_bytes, downloaded_bytes) {
                                self.services.emit_live(&self.context.session_id, EventPayload::ProviderExchangeProgress(ProviderExchangeProgressPayload {
                                    exchange_id: exchange_id.clone(),
                                    turn_id: self.context.turn_id.clone(),
                                    provider: provider.provider_id.clone(),
                                    model_id: self.context.model.clone(),
                                    uploaded_bytes,
                                    downloaded_bytes,
                                }));
                                published_transfer = (uploaded_bytes, downloaded_bytes);
                            }
                        }
                    }
                };
                while let Ok(delta) = delta_receiver.try_recv() {
                    response_started |= !delta.is_empty();
                    self.services.emit_live(
                        &self.context.session_id,
                        EventPayload::AssistantDelta(AssistantDeltaPayload {
                            turn_id: self.context.turn_id.clone(),
                            text: delta,
                        }),
                    );
                }
                while let Ok(progress) = transfer_receiver.try_recv() {
                    uploaded_bytes = uploaded_bytes.saturating_add(progress.uploaded_bytes);
                    downloaded_bytes = downloaded_bytes.saturating_add(progress.downloaded_bytes);
                }
                if published_transfer != (uploaded_bytes, downloaded_bytes) {
                    self.services.emit_live(
                        &self.context.session_id,
                        EventPayload::ProviderExchangeProgress(ProviderExchangeProgressPayload {
                            exchange_id: exchange_id.clone(),
                            turn_id: self.context.turn_id.clone(),
                            provider: provider.provider_id.clone(),
                            model_id: self.context.model.clone(),
                            uploaded_bytes,
                            downloaded_bytes,
                        }),
                    );
                }
                result.map_err(|mut error| {
                    if response_started {
                        error.details["response_started"] = json!(true);
                    }
                    error
                })
            };
            let error = match result {
                Ok(completion) => match db_blocking(|| {
                    self.services
                        .store
                        .validate_tool_call_ids(&self.context.turn_id, &completion.tool_calls)
                }) {
                    Ok(()) => return Ok(completion),
                    Err(error) => error,
                },
                Err(error) => error,
            };
            self.services.emit(
                &self.context.session_id,
                EventPayload::ProviderExchangeFailed(ProviderExchangeFailedPayload {
                    exchange_id: exchange_id.clone(),
                    turn_id: self.context.turn_id.clone(),
                    error: ProviderErrorPayload {
                        code: error.code.clone(),
                        message: error.message.clone(),
                        retryable: error.retryable,
                        details: Some(error.details.clone()),
                    },
                    provider_request_id: error.provider_request_id.clone(),
                }),
            )?;
            if attempt == MAX_PROVIDER_RETRIES || !provider_retry_allowed(&error) {
                return Err(error);
            }
            let jitter = suncode_common::random::below(251);
            let delay_ms = (1000_u64 << attempt)
                .saturating_add(jitter)
                .max(error.details["retry_after_ms"].as_u64().unwrap_or(0));
            let remaining = self.context.remaining_time();
            // Surface the provider's own failure so the user sees the real
            // cause (for example a rate limit) instead of a generic timeout.
            if Duration::from_millis(delay_ms) >= remaining {
                return Err(error);
            }
            self.services.emit_live(
                &self.context.session_id,
                EventPayload::ProviderRetryScheduled(ProviderRetryScheduledPayload {
                    exchange_id,
                    turn_id: self.context.turn_id.clone(),
                    retry_attempt: attempt + 1,
                    max_retries: MAX_PROVIDER_RETRIES,
                    delay_ms,
                    error_code: error.code.clone(),
                }),
            );
            tokio::select! {
                biased;
                _ = self.token.cancelled() => return Err(BusinessError::new("cancelled", "Turn was cancelled")),
                _ = tokio::time::sleep(remaining) => return Err(BusinessError::new("turn_timeout", "Turn exceeded its wall-clock budget")),
                _ = tokio::time::sleep(Duration::from_millis(delay_ms)) => {}
            }
        }
        unreachable!("provider attempts are bounded")
    }

    pub(super) async fn run(
        &mut self,
        start: TurnStart,
        provider: ModelRoute,
    ) -> Result<TurnResponse, BusinessError> {
        match start {
            TurnStart::Submit(message) => {
                self.services
                    .turn_state(self.context, TurnState::Admitted, None)?;
                self.context.messages.push(message.clone());
                self.services.emit(
                    &self.context.session_id,
                    EventPayload::MessageUser(MessageUserPayload {
                        message_id: suncode_common::id::new(suncode_common::id::IdKind::Message),
                        turn_id: self.context.turn_id.clone(),
                        queued_id: None,
                        queued_idempotency_key: None,
                        message,
                    }),
                )?;
            }
            TurnStart::Retry => {
                self.services
                    .turn_state(self.context, TurnState::Admitted, None)?
            }
            TurnStart::Resume => {}
        }
        self.services
            .turn_state(self.context, TurnState::Preparing, None)?;
        let mut base_system_messages = Vec::new();
        let mut prompt_tools = Vec::new();
        while self.context.iterations < 1024 {
            self.check_active()?;
            self.drain_queued_messages()?;
            self.context.iterations += 1;
            self.services
                .turn_state(self.context, TurnState::CallingModel, None)?;
            let tool_definitions = self.effective_tools().await?;
            let names: Vec<_> = tool_definitions
                .iter()
                .map(|tool| tool.name.clone())
                .collect();
            if base_system_messages.is_empty() || prompt_tools != names {
                base_system_messages =
                    system_prompt::build_messages(system_prompt::PromptContext {
                        shell: self.context.shell.as_ref(),
                        model_id: &self.context.model,
                        provider_id: &provider.provider_id,
                        project_root: &self.context.project_root,
                        session_started_at: &self.context.session_started_at,
                        non_interactive: self.services.non_interactive,
                        host_capabilities: self.services.host_capabilities,
                        allowed_tools: &names,
                        agent: self.context.agent(),
                        dependency_context: self
                            .services
                            .dependency_context_message(&self.context.project_id)?,
                        skill_guidance: if names.iter().any(|name| name == "skill") {
                            skill_guidance(
                                &self.context.project_root,
                                Some(&self.services.config.user_directory),
                            )
                        } else {
                            None
                        },
                    })?;
                prompt_tools.clone_from(&names);
            }
            self.context.offered_tools = Some(names);
            let fixed_request_tokens =
                serde_json::to_string(&(&base_system_messages, &tool_definitions))
                    .map(|value| value.len().div_ceil(4))
                    .unwrap_or(0)
                    .saturating_add(
                        self.services
                            .providers
                            .limits(&self.context.model)
                            .and_then(|limits| limits.max_output_tokens)
                            .and_then(|value| usize::try_from(value).ok())
                            .unwrap_or(0),
                    );
            let mut prompt = context::build_for_model_with_overhead(
                &self.context.messages,
                self.services
                    .providers
                    .limits(&self.context.model)
                    .and_then(|limits| limits.max_input_tokens),
                self.services
                    .providers
                    .limits(&self.context.model)
                    .and_then(|limits| limits.auto_compact_tokens),
                fixed_request_tokens,
            );
            if prompt.compacted && prompt.dropped_messages > 0 {
                self.generate_compaction_summary(&mut prompt, &provider)
                    .await?;
            }
            if prompt.max_retained_tokens == 0
                || prompt.retained_tokens > prompt.max_retained_tokens
            {
                return self.services.fail_context(
                    self.context,
                    "context_budget_exceeded",
                    "Compacted context still exceeds the selected model's request budget",
                );
            }
            if prompt.compacted {
                self.services
                    .emit_context_compacted(self.context, &prompt)?;
                self.context.messages = prompt.messages;
                self.context.loaded_instruction_paths.clear();
            }
            let mut llm_messages = base_system_messages.clone();
            llm_messages.extend(
                self.context
                    .messages
                    .iter()
                    .map(|message| {
                        self.services
                            .to_llm_message_with_images(&self.context.session_id, message)
                    })
                    .collect::<Result<Vec<_>, _>>()?,
            );
            let result = self
                .complete_with_retries(&provider, &llm_messages, &tool_definitions)
                .await;
            let result = match result {
                Ok(result) => result,
                Err(error) => {
                    if !self.context.overflow_recovery_attempted
                        && is_context_overflow_error(&error)
                        && error.details["response_started"].as_bool() != Some(true)
                    {
                        self.context.overflow_recovery_attempted = true;
                        let mut forced = context::force_compact(&self.context.messages);
                        if forced.compacted {
                            self.generate_compaction_summary(&mut forced, &provider)
                                .await?;
                            if forced.retained_tokens <= forced.max_retained_tokens {
                                self.services
                                    .emit_context_compacted(self.context, &forced)?;
                                self.context.messages = forced.messages;
                                self.context.loaded_instruction_paths.clear();
                                continue;
                            }
                        }
                    }
                    return Err(error);
                }
            };
            let exchange_id = self
                .context
                .active_call_id
                .clone()
                .expect("successful provider attempt has an exchange ID");
            if result.text.len() > 8 * 1024 * 1024 {
                return self.services.fail_context(
                    self.context,
                    "output_budget_exceeded",
                    "Provider output exceeded its budget",
                );
            }
            self.record_usage(result.usage.as_ref())?;
            let tool_calls = result.tool_calls.clone();
            let mut assistant = Message {
                role: "assistant".into(),
                content: if result.text.is_empty() {
                    Vec::new()
                } else {
                    Message::text("assistant", result.text).content
                },
                tool_calls: tool_calls.clone(),
                tool_call_id: None,
            };
            self.services.emit(
                &self.context.session_id,
                EventPayload::ProviderExchangeCompleted(ProviderExchangeCompletedPayload {
                    exchange_id: exchange_id.clone(),
                    turn_id: self.context.turn_id.clone(),
                    output_message: assistant.clone(),
                    tool_calls: tool_calls.clone(),
                    usage: result.usage.clone(),
                    provider_request_id: result.provider_request_id.clone(),
                    provider_response_id: result.provider_response_id.clone(),
                    finish_reason: result.finish_reason.clone(),
                }),
            )?;
            let complete = finish_is_complete(&result.finish_reason, !tool_calls.is_empty());
            if !complete {
                // The trace retains the provider payload. Partial calls cannot enter replay history.
                assistant.tool_calls.clear();
            }
            self.context.messages.push(assistant.clone());
            self.services.emit(
                &self.context.session_id,
                EventPayload::MessageAssistant(MessageAssistantPayload {
                    message_id: suncode_common::id::new(suncode_common::id::IdKind::Message),
                    turn_id: self.context.turn_id.clone(),
                    call_id: self.context.active_call_id.clone(),
                    message: assistant.clone(),
                    usage: self.context.usage.clone(),
                    finish_reason: result.finish_reason.clone(),
                }),
            )?;
            self.check_active()?;
            if !complete {
                return Err(BusinessError::new(
                    "provider_incomplete",
                    format!(
                        "Provider stopped before completing its response ({})",
                        result.finish_reason
                    ),
                )
                .details(json!({"finish_reason": result.finish_reason})));
            }
            if tool_calls.is_empty() {
                if self.drain_queued_messages()? {
                    self.services
                        .turn_state(self.context, TurnState::Preparing, None)?;
                    continue;
                }
                let response = TurnResponse::Completed {
                    turn_id: self.context.turn_id.clone(),
                    message: assistant,
                    usage: self.context.usage.clone(),
                    iterations: self.context.iterations,
                    tool_calls: self.context.tool_calls,
                };
                db_blocking(|| {
                    self.services.store.complete_turn(
                        &self.context.session_id,
                        &self.context.submission_key,
                        &serde_json::to_value(&response).map_err(|_| {
                            BusinessError::new(
                                "agent_unavailable",
                                "turn response could not be stored",
                            )
                        })?,
                    )
                })?;
                // Once the response is committed, a failed notification cannot turn it
                // into a failed submission or invite another execution.
                if let Err(error) =
                    self.services
                        .turn_state(self.context, TurnState::Completed, None)
                {
                    logging::write_business_error(
                        "turn",
                        "publish_completed_state",
                        &error,
                        "response persisted",
                    );
                }
                if let Err(error) = self.services.emit(
                    &self.context.session_id,
                    EventPayload::TurnCompleted(TurnCompletedPayload {
                        turn_id: self.context.turn_id.clone(),
                        usage: self.context.usage.clone(),
                        iterations: self.context.iterations,
                        tool_calls: self.context.tool_calls,
                    }),
                ) {
                    logging::write_business_error(
                        "turn",
                        "publish_completion",
                        &error,
                        "response persisted",
                    );
                }
                return Ok(response);
            }
            self.services
                .turn_state(self.context, TurnState::ResolvingCalls, None)?;
            self.context.approval_batch_failed = false;
            self.resolve_calls(tool_calls).await?;
            self.drain_queued_messages()?;
            self.services
                .turn_state(self.context, TurnState::Preparing, None)?;
        }
        self.services.fail_context(
            self.context,
            "iteration_budget_exceeded",
            "Turn exceeded its iteration budget",
        )
    }

    pub(super) fn drain_queued_messages(&mut self) -> Result<bool, BusinessError> {
        let item = {
            let queues =
                self.services.queued_messages.lock().map_err(|_| {
                    BusinessError::new("agent_unavailable", "turn queue unavailable")
                })?;
            let Some(item) = queues.get(&self.context.session_id).and_then(|queue| {
                queue
                    .iter()
                    .find(|item| item.mode == QueuedMessageMode::Steering)
            }) else {
                return Ok(false);
            };
            item.clone()
        };
        if item.mode != QueuedMessageMode::Steering {
            return Ok(false);
        }
        let images = match self.services.validate_message_images(
            &self.context.session_id,
            &self.context.model,
            &item.image_ids,
            true,
        ) {
            Ok(images) => images,
            Err(_) => return Ok(false),
        };
        {
            let mut queues =
                self.services.queued_messages.lock().map_err(|_| {
                    BusinessError::new("agent_unavailable", "turn queue unavailable")
                })?;
            let Some(queue) = queues.get_mut(&self.context.session_id) else {
                return Ok(false);
            };
            let Some(index) = queue
                .iter()
                .position(|queued| queued.queued_id == item.queued_id)
            else {
                return Ok(false);
            };
            queue.remove(index);
        }
        let message = message_with_image_refs(&item.input, &images);
        self.context.messages.push(message.clone());
        self.services.emit(
            &self.context.session_id,
            EventPayload::MessageUser(MessageUserPayload {
                message_id: suncode_common::id::new(suncode_common::id::IdKind::Message),
                turn_id: self.context.turn_id.clone(),
                queued_id: Some(item.queued_id),
                queued_idempotency_key: Some(item.idempotency_key),
                message,
            }),
        )?;
        Ok(true)
    }

    fn record_usage(&mut self, usage: Option<&Usage>) -> Result<(), BusinessError> {
        if let Some(usage) = usage {
            self.context.usage.add(usage);
            self.services.emit(
                &self.context.session_id,
                EventPayload::UsageUpdated(UsageUpdatedPayload {
                    turn_id: self.context.turn_id.clone(),
                    usage: self.context.usage.clone(),
                }),
            )?;
        }
        Ok(())
    }

    pub(super) async fn generate_compaction_summary(
        &mut self,
        result: &mut context::ContextBuildResult,
        provider: &ModelRoute,
    ) -> Result<(), BusinessError> {
        if result.dropped_messages == 0 || result.summary_input.is_empty() {
            return Ok(());
        }
        self.check_active()?;
        let system = suncode_llm::Message::text("system", suncode_agents::prompt::COMPACTION);
        let user = suncode_llm::Message::text("user", std::mem::take(&mut result.summary_input));
        let messages = [system, user];
        let (delta_sender, _delta_receiver) = mpsc::unbounded_channel();
        let (transfer_sender, _transfer_receiver) = mpsc::unbounded_channel();
        let request = CompletionRequest {
            messages: &messages,
            wire_model: &provider.wire_model,
            tools: &[],
            client_toolsets: &[],
            reasoning_effort: None,
            max_output_tokens: Some(2_048),
            transfer_progress: transfer_sender,
        };
        let exchange_id = suncode_common::id::new(suncode_common::id::IdKind::Exchange);
        self.services.emit(
            &self.context.session_id,
            EventPayload::ProviderExchangeStarted(ProviderExchangeStartedPayload {
                exchange_id: exchange_id.clone(),
                turn_id: self.context.turn_id.clone(),
                provider: provider.provider_id.clone(),
                model_id: self.context.model.clone(),
                wire_model: provider.wire_model.clone(),
                iteration: self.context.iterations,
            }),
        )?;
        let completion = tokio::time::timeout(
            self.context.remaining_time().min(Duration::from_secs(30)),
            provider
                .provider
                .complete(request, &self.token, delta_sender),
        )
        .await;
        let completion = match completion {
            Ok(Ok(completion)) => completion,
            outcome => {
                let (code, message, retryable, details, provider_request_id) = match outcome {
                    Ok(Err(error)) => (
                        error.code,
                        error.message,
                        error.retryable,
                        Some(error.details),
                        error.provider_request_id,
                    ),
                    Err(_) => (
                        "compaction_timeout".into(),
                        "Summary generation timed out".into(),
                        false,
                        None,
                        None,
                    ),
                    Ok(Ok(_)) => unreachable!(),
                };
                self.services.emit(
                    &self.context.session_id,
                    EventPayload::ProviderExchangeFailed(ProviderExchangeFailedPayload {
                        exchange_id,
                        turn_id: self.context.turn_id.clone(),
                        error: ProviderErrorPayload {
                            code,
                            message,
                            retryable,
                            details,
                        },
                        provider_request_id,
                    }),
                )?;
                return self.check_active();
            }
        };
        self.record_usage(completion.usage.as_ref())?;
        self.services.emit(
            &self.context.session_id,
            EventPayload::ProviderExchangeCompleted(ProviderExchangeCompletedPayload {
                exchange_id,
                turn_id: self.context.turn_id.clone(),
                output_message: Message::text("assistant", completion.text.clone()),
                tool_calls: Vec::new(),
                usage: completion.usage,
                provider_request_id: completion.provider_request_id,
                provider_response_id: completion.provider_response_id,
                finish_reason: completion.finish_reason.clone(),
            }),
        )?;
        self.check_active()?;
        if !completion.tool_calls.is_empty()
            || !finish_is_complete(&completion.finish_reason, !completion.tool_calls.is_empty())
        {
            return Ok(());
        }
        if let Some(summary) = context::ContextSummary::generated(&completion.text) {
            context::apply_generated_summary(result, summary);
        }
        Ok(())
    }
}
