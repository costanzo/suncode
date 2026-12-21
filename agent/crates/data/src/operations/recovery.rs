//! Cross-table startup and suspended-turn recovery operations.

use crate::operations::{projection, session_tool_use::unique_call_ids};
use crate::{
    domain::*,
    rows::RecoveryRow,
    store::{business_transaction, lock, now, Store},
};
use diesel::prelude::*;
use diesel::sql_query;
use diesel::sql_types::{Nullable, Text};
use serde_json::{json, Value};
use suncode_common::BusinessError;

fn resuming_rows(c: &mut SqliteConnection) -> Result<Vec<RecoveryRow>, BusinessError> {
    sql_query(
        "SELECT COALESCE(recovery_approval_id,'') AS approval_id, session_id, turn_id,
                COALESCE(recovery_snapshot_json,'{}') AS snapshot_json, recovery_status AS status
         FROM session_turn WHERE recovery_status='resuming'",
    )
    .load::<RecoveryRow>(c)
    .map_err(crate::database_error)
}

// A decision is durable before dispatch. Its snapshot stops being a safe restart
// point as soon as any sibling or subsequent provider exchange has started.
fn can_resume(c: &mut SqliteConnection, row: &RecoveryRow) -> Result<bool, BusinessError> {
    #[derive(QueryableByName)]
    struct Recorded {
        #[diesel(sql_type=Text)]
        request_json: String,
        #[diesel(sql_type=Text)]
        tool_calls_json: String,
    }
    let snapshot: Value = serde_json::from_str(&row.snapshot_json)?;
    let (Some(exchange), Ok(pending), Ok(remaining)) = (
        snapshot["active_call_id"].as_str(),
        serde_json::from_value::<ToolCall>(snapshot["pending_call"].clone()),
        serde_json::from_value::<Vec<ToolCall>>(snapshot["remaining_calls"].clone()),
    ) else {
        return Ok(false);
    };
    if row.approval_id.is_empty()
        || snapshot["turn_id"] != row.turn_id
        || snapshot["session_id"] != row.session_id
        || (pending.name == "question" && !snapshot["question_answers"].is_array())
    {
        return Ok(false);
    }
    let recorded = sql_query(
        "SELECT tool.request_json, call.tool_calls_json
         FROM session_turn AS turn
         JOIN session_call AS call ON call.turn_id=turn.turn_id AND call.session_id=turn.session_id
         JOIN session_tool_use AS tool ON tool.turn_id=turn.turn_id AND tool.session_call_id=call.call_id
         WHERE turn.turn_id=? AND turn.state='resolving_calls'
           AND turn.submission_idempotency_key=? AND turn.model_id=?
           AND call.call_id=? AND call.state='completed'
           AND tool.tool_call_id=? AND tool.name=? AND tool.request_json IS NOT NULL
           AND ((tool.state IN ('succeeded','failed') AND tool.result_json IS NOT NULL)
                OR (tool.result_json IS NULL AND
                    ((tool.name='question' AND tool.state='awaiting_question') OR
                     (tool.name!='question' AND tool.state IN ('awaiting_approval','authorized')))))
           AND (tool.name='question' OR EXISTS (
               SELECT 1 FROM session_approval_request AS approval
               WHERE approval.approval_id=turn.recovery_approval_id AND approval.status='approved'
                 AND approval.turn_id=turn.turn_id AND approval.session_id=turn.session_id
                 AND approval.tool_call_id=tool.tool_call_id))
           AND NOT EXISTS (SELECT 1 FROM session_call AS later
                           WHERE later.turn_id=turn.turn_id AND later.rowid>call.rowid)
           AND NOT EXISTS (SELECT 1 FROM session_tool_use AS sibling
                           WHERE sibling.turn_id=turn.turn_id AND sibling.rowid>tool.rowid)",
    )
    .bind::<Text, _>(&row.turn_id)
    .bind::<Nullable<Text>, _>(snapshot["submission_key"].as_str())
    .bind::<Nullable<Text>, _>(snapshot["model"].as_str())
    .bind::<Text, _>(exchange)
    .bind::<Text, _>(&pending.call_id)
    .bind::<Text, _>(&pending.name)
    .get_result::<Recorded>(c)
    .optional()
    .map_err(crate::database_error)?;
    let Some(recorded) = recorded else {
        return Ok(false);
    };
    let Ok(calls) = serde_json::from_str::<Vec<ToolCall>>(&recorded.tool_calls_json) else {
        return Ok(false);
    };
    let Some(index) = calls.iter().position(|call| call == &pending) else {
        return Ok(false);
    };
    Ok(unique_call_ids(&calls, std::iter::empty())
        && calls[index + 1..] == remaining
        && serde_json::from_str::<Value>(&recorded.request_json)? == pending.arguments)
}

impl Store {
    pub fn recover_startup(&self) -> Result<Vec<SessionEvent>, BusinessError> {
        #[derive(QueryableByName)]
        struct Row {
            #[diesel(sql_type=Text)]
            turn_id: String,
            #[diesel(sql_type=Text)]
            session_id: String,
            #[diesel(sql_type=Nullable<Text>)]
            key: Option<String>,
            #[diesel(sql_type=Nullable<Text>)]
            model_id: Option<String>,
        }
        let error =
            json!({"code":"runtime_restarted","message":"Runtime restarted during the turn"});
        let error_json = serde_json::to_string(&error)?;
        let mut c = lock(&self.connection)?;
        // One transaction so a crash during recovery cannot leave turns half-recovered.
        business_transaction(&mut c, |c| {
            let timestamp = now();
            for row in resuming_rows(c)? {
                if !can_resume(c, &row)? {
                    sql_query(
                        "UPDATE session_turn SET recovery_snapshot_json='{}', recovery_updated_at=?,
                         recovery_status=CASE WHEN state='completed' THEN 'completed' ELSE 'failed' END
                         WHERE turn_id=?",
                    )
                    .bind::<Text, _>(&timestamp)
                    .bind::<Text, _>(&row.turn_id)
                    .execute(c)
                    .map_err(crate::database_error)?;
                }
            }
            let rows=sql_query("SELECT turn_id,session_id,submission_idempotency_key AS key,model_id FROM session_turn WHERE state NOT IN ('completed','failed','cancelled','interrupted') AND (recovery_status IS NULL OR recovery_status NOT IN ('pending','resuming'))").load::<Row>(c).map_err(crate::database_error)?;
            sql_query(
                "UPDATE session_subagent_invocation SET state='interrupted',error_code='runtime_restarted',
                 completed_at=COALESCE(completed_at,?) WHERE state IN ('created','running')
                 AND NOT EXISTS (SELECT 1 FROM session_turn
                                 WHERE session_id=child_session_id AND recovery_status='resuming')",
            )
                .bind::<Text,_>(&timestamp)
                .execute(c)
                .map_err(crate::database_error)?;
            let mut events = Vec::new();
            for r in rows {
                let uncertain = sql_query(
                    "UPDATE session_tool_use SET state='unknown_completion',error_code='unknown_completion',
                     updated_at=? WHERE turn_id=? AND state='executing'",
                )
                .bind::<Text, _>(&timestamp)
                .bind::<Text, _>(&r.turn_id)
                .execute(c)
                .map_err(crate::database_error)?;
                sql_query(
                    "UPDATE session_call SET state='failed',completed_at=?,error_json=?
                     WHERE turn_id=? AND state='started'",
                )
                .bind::<Text, _>(&timestamp)
                .bind::<Text, _>(&error_json)
                .bind::<Text, _>(&r.turn_id)
                .execute(c)
                .map_err(crate::database_error)?;
                let reason = if uncertain > 0 {
                    "unknown_completion"
                } else {
                    "runtime_restarted"
                };
                let payload = json!({"turn_id":r.turn_id,"state":"interrupted","reason":reason,"submission_idempotency_key":r.key,"model_id":r.model_id});
                projection::apply(c, &r.session_id, &timestamp, "turn.state", &payload)?;
                sql_query("UPDATE session SET updated_at=?,last_activity_at=? WHERE session_id=?")
                    .bind::<Text, _>(&timestamp)
                    .bind::<Text, _>(&timestamp)
                    .bind::<Text, _>(&r.session_id)
                    .execute(c)
                    .map_err(crate::database_error)?;
                // The projection above already marked the turn interrupted; record why.
                let turn_error = if uncertain > 0 {
                    json!({"code":reason,"message":"Runtime restarted during tool execution. Verify its outcome before retrying."}).to_string()
                } else {
                    error_json.clone()
                };
                sql_query("UPDATE session_turn SET error_json=? WHERE turn_id=?")
                    .bind::<Text, _>(&turn_error)
                    .bind::<Text, _>(&r.turn_id)
                    .execute(c)
                    .map_err(crate::database_error)?;
                events.push(SessionEvent {
                    session_id: r.session_id,
                    occurred_at: timestamp.clone(),
                    event_type: "turn.state".into(),
                    payload,
                });
            }
            Ok(events)
        })
    }
    pub fn resuming_turns(&self) -> Result<Vec<SuspendedTurn>, BusinessError> {
        let mut c = lock(&self.connection)?;
        let mut suspended = Vec::new();
        for r in resuming_rows(&mut c)? {
            if can_resume(&mut c, &r)? {
                suspended.push(SuspendedTurn {
                    approval_id: r.approval_id,
                    session_id: r.session_id,
                    turn_id: r.turn_id,
                    snapshot: serde_json::from_str(&r.snapshot_json)?,
                    status: r.status,
                });
            }
        }
        Ok(suspended)
    }
}
