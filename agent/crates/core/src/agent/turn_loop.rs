//! The agent loop for one turn: model requests, tool execution, compaction,
//! and resumption after an approval or a question.
//!
//! [`AgentRuntime`] admits a turn and owns session bookkeeping and the
//! runtimes it starts and stops. A `TurnLoop` borrows only the runtime's
//! [`TurnServices`] and the [`ChildTurns`] it may delegate to, with the turn's
//! state, and runs the turn to completion or suspension. Every agent, primary
//! or specialist, runs through this loop; what differs comes from its
//! `suncode_agents::AgentDefinition`.

use super::run::*;
use super::services::{ChildTurns, TurnServices};
use super::*;

pub(super) struct TurnLoop<'a> {
    pub(super) services: &'a TurnServices,
    pub(super) children: &'a dyn ChildTurns,
    pub(super) context: &'a mut Continuation,
    pub(super) token: CancellationToken,
}

impl<'a> TurnLoop<'a> {
    pub(super) fn new(
        runtime: &'a AgentRuntime,
        context: &'a mut Continuation,
        token: CancellationToken,
    ) -> Self {
        context.active_since = Some(Instant::now());
        Self {
            services: &runtime.services,
            children: runtime,
            context,
            token,
        }
    }

    pub(super) fn check_active(&self) -> Result<(), BusinessError> {
        if self.token.is_cancelled() {
            return Err(BusinessError::new("cancelled", "Turn was cancelled"));
        }
        if self.context.remaining_time().is_zero() {
            return Err(BusinessError::new(
                "turn_timeout",
                "Turn exceeded its active time budget",
            ));
        }
        Ok(())
    }

    // Only for passive lookups. An executing provider must drain on cancellation.
    pub(super) async fn wait_active<T>(
        &self,
        future: impl std::future::Future<Output = T>,
    ) -> Result<T, BusinessError> {
        self.check_active()?;
        tokio::select! {
            biased;
            _ = self.token.cancelled() => Err(BusinessError::new("cancelled", "Turn was cancelled")),
            _ = tokio::time::sleep(self.context.remaining_time()) => Err(BusinessError::new("turn_timeout", "Turn exceeded its active time budget")),
            value = future => Ok(value),
        }
    }
}

/// Resumption of a turn suspended on a question or an approval.
impl TurnLoop<'_> {
    pub(super) async fn continue_question(&mut self) -> Result<TurnResponse, BusinessError> {
        if let Some(call) = self.context.pending_call.take() {
            let answers = self.context.question_answers.take().unwrap_or_default();
            let result = json!({"answers": answers, "rejected": self.context.question_rejected});
            self.services
                .tool_state(self.context, &call, ToolState::Succeeded, None)?;
            self.services.emit(
                &self.context.session_id,
                EventPayload::ToolResult(ToolResultPayload {
                    turn_id: self.context.turn_id.clone(),
                    call_id: self.context.active_call_id.clone(),
                    tool_call_id: call.call_id.clone(),
                    result: result.clone(),
                }),
            )?;
            let mut tool = Message::text(
                "tool",
                serde_json::to_string(&result).unwrap_or_else(|_| "{}".into()),
            );
            tool.tool_call_id = Some(call.call_id.clone());
            self.context.messages.push(tool.clone());
            self.services.emit(
                &self.context.session_id,
                EventPayload::MessageTool(MessageToolPayload {
                    turn_id: self.context.turn_id.clone(),
                    call_id: self.context.active_call_id.clone(),
                    tool_call_id: call.call_id.clone(),
                    message: tool,
                }),
            )?;
        }
        self.continue_siblings().await
    }

    pub(super) async fn continue_approved(&mut self) -> Result<TurnResponse, BusinessError> {
        if let Some(call) = self.context.pending_call.take() {
            let pending = async {
                self.refresh_offered_tools().await?;
                self.require_offered(&call)?;
                let approval_pin = self.context.pending_approval_pin.take();
                self.execute_call(&call, approval_pin).await
            }
            .await;
            if let Err(error) = self.check_active().and(pending) {
                let offset = self.sibling_offset();
                self.stop_unfinished_calls(
                    std::slice::from_ref(&call),
                    offset.saturating_sub(1),
                    &error.code,
                )?;
                self.stop_unfinished_calls(&self.context.remaining_calls, offset, &error.code)?;
                return Err(error);
            }
            self.context
                .approved_batch_call_ids
                .retain(|call_id| call_id != &call.call_id);
        }
        self.continue_siblings().await
    }

    pub(super) async fn refresh_offered_tools(&mut self) -> Result<(), BusinessError> {
        let current = self.effective_tools().await?;
        // A continuation may lose tools, never gain tools absent from the original request.
        self.context.offered_tools = Some(
            current
                .into_iter()
                .map(|tool| tool.name)
                .filter(|name| {
                    self.context
                        .offered_tools
                        .as_ref()
                        .is_none_or(|tools| tools.contains(name))
                })
                .collect(),
        );
        Ok(())
    }

    fn sibling_offset(&self) -> usize {
        // Older snapshots did not store the offset. Recover it from the model message.
        if self.context.next_tool_ordinal > 0 {
            return self.context.next_tool_ordinal;
        }
        self.context
            .messages
            .iter()
            .rev()
            .find(|message| message.role == "assistant")
            .map_or(0, |message| {
                message
                    .tool_calls
                    .len()
                    .saturating_sub(self.context.remaining_calls.len())
            })
    }

    async fn continue_siblings(&mut self) -> Result<TurnResponse, BusinessError> {
        let offset = self.sibling_offset();
        let siblings = std::mem::take(&mut self.context.remaining_calls);
        if !siblings.is_empty() {
            if let Err(error) = self.refresh_offered_tools().await {
                self.stop_unfinished_calls(&siblings, offset, &error.code)?;
                return Err(error);
            }
            self.resolve_admitted_calls(siblings, offset).await?;
        }
        let provider = self
            .services
            .providers
            .route(&self.context.model)
            .ok_or_else(|| BusinessError::new("model_unavailable", "model is not advertised"))?;
        self.run(TurnStart::Resume, provider).await
    }
}
