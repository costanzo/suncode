//! Part of the `AgentRuntime` implementation; see `agent/mod.rs`.

use super::*;

impl AgentRuntime {
    pub(super) fn ensure_running(&self) -> Result<(), BusinessError> {
        if self
            .shutting_down
            .load(std::sync::atomic::Ordering::Acquire)
        {
            Err(BusinessError::new(
                "agent_shutting_down",
                "agent shutdown is in progress",
            ))
        } else {
            Ok(())
        }
    }

    pub async fn shutdown(&self) -> Result<(), BusinessError> {
        if self
            .shutting_down
            .swap(true, std::sync::atomic::Ordering::AcqRel)
        {
            return Ok(());
        }

        let (tokens, cancellation_state_available) = match self.cancellations.lock() {
            Ok(cancellations) => (cancellations.values().cloned().collect::<Vec<_>>(), true),
            Err(_) => (Vec::new(), false),
        };
        for token in tokens {
            token.cancel();
        }
        if let Ok(mut queued) = self.services.queued_messages.lock() {
            queued.clear();
        }

        let computer_result = self.computer.emergency_stop();
        tokio::join!(
            self.browser.shutdown(),
            self.mcp.shutdown(),
            self.lsp.shutdown()
        );
        self.preview.shutdown();

        let turns_stopped = tokio::time::timeout(Duration::from_secs(5), async {
            loop {
                let active = self
                    .active_turns
                    .lock()
                    .map(|turns| turns.is_empty())
                    .unwrap_or(false);
                if active {
                    break;
                }
                tokio::time::sleep(Duration::from_millis(10)).await;
            }
        })
        .await
        .is_ok();

        self.services.events.close_all();
        self.services.attention_events.close_all();

        computer_result?;
        if !cancellation_state_available {
            return Err(BusinessError::unavailable(
                "cancellation state was unavailable during shutdown",
            ));
        }
        if !turns_stopped {
            return Err(BusinessError::unavailable(
                "active turns did not stop before the shutdown deadline",
            ));
        }
        Ok(())
    }

    pub fn attention_event_hub(&self) -> AttentionEventHub {
        self.services.attention_events.clone()
    }

    pub(super) async fn session_lock(&self, session_id: &str) -> Arc<AsyncMutex<()>> {
        let mut locks = self.session_locks.lock().await;
        locks
            .entry(session_id.to_string())
            .or_insert_with(|| Arc::new(AsyncMutex::new(())))
            .clone()
    }

    pub async fn recover(&self) -> Result<(), BusinessError> {
        for event in db_blocking(|| self.services.store.recover_startup())? {
            let payload = EventPayload::TurnState(TurnStatePayload {
                turn_id: event.payload["turn_id"]
                    .as_str()
                    .unwrap_or_default()
                    .to_string(),
                state: event.payload["state"]
                    .as_str()
                    .unwrap_or_default()
                    .to_string(),
                model_id: event.payload["model_id"].as_str().map(str::to_string),
                submission_idempotency_key: event.payload["submission_idempotency_key"]
                    .as_str()
                    .map(str::to_string),
                reason: event.payload["reason"].as_str().map(str::to_string),
            });
            self.services.events.publish(AgentEvent {
                session_id: event.session_id,
                occurred_at: event.occurred_at,
                payload,
            });
        }
        for suspended in db_blocking(|| self.services.store.resuming_turns())? {
            let mut continuation: Continuation = serde_json::from_value(suspended.snapshot)
                .map_err(|_| {
                    BusinessError::new("agent_unavailable", "approval continuation is invalid")
                })?;
            // Startup validated the exchange, pending call, arguments and untouched
            // suffix. Reuse a durable outcome without repeating the operation or
            // publishing a second tool result. Only undispatched calls may run.
            let pending = continuation.pending_call.as_ref().ok_or_else(|| {
                BusinessError::unavailable("recovery continuation has no pending call")
            })?;
            let recorded = db_blocking(|| {
                self.services
                    .store
                    .turn_tool_use(&continuation.turn_id, &pending.call_id)
            })?
            .ok_or_else(|| BusinessError::unavailable("recovery tool is missing"))?;
            match (recorded.state.as_str(), recorded.result) {
                ("succeeded" | "failed", Some(result)) => {
                    let mut message = Message::text("tool", result.to_string());
                    message.tool_call_id = Some(pending.call_id.clone());
                    continuation.messages.push(message);
                    if recorded.state == "failed"
                        && continuation
                            .approved_batch_call_ids
                            .contains(&pending.call_id)
                    {
                        continuation.approval_batch_failed = true;
                    }
                    continuation
                        .approved_batch_call_ids
                        .retain(|id| id != &pending.call_id);
                    continuation.pending_call = None;
                    continuation.pending_approval_pin = None;
                    continuation.question_answers = None;
                }
                ("awaiting_approval" | "awaiting_question" | "authorized", None) => {}
                _ => return Err(BusinessError::unavailable("recovery tool state changed")),
            }
            self.resume_turn(continuation, suspended.approval_id)
                .await?;
        }
        Ok(())
    }
}
