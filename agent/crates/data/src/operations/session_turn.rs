//! Operations for `session_turn`.

use crate::operations::session::by_id as session_by_id;
use crate::{
    domain::*,
    rows::{RetryInputRow, StringRow, SubmissionRow, TurnRow},
    store::{business_transaction, lock, nonnegative, now, Store},
};
use diesel::prelude::*;
use diesel::sql_query;
use diesel::sql_types::{BigInt, Integer, Nullable, Text};
use serde_json::{json, Value};
use suncode_common::BusinessError;

fn to_trace(row: TurnRow) -> Result<SessionTraceTurn, BusinessError> {
    Ok(SessionTraceTurn {
        turn_id: row.turn_id,
        session_id: row.session_id,
        state: row.state,
        model_id: row.model_id,
        created_at: row.created_at,
        updated_at: row.updated_at,
        started_at: row.started_at,
        completed_at: row.completed_at,
        error_code: row.error_code,
        input_tokens: nonnegative(row.input_tokens as i64)?,
        output_tokens: nonnegative(row.output_tokens as i64)?,
        total_tokens: nonnegative(row.total_tokens as i64)?,
    })
}

impl Store {
    pub fn session_usage(&self, session_id: &str) -> Result<Usage, BusinessError> {
        #[derive(QueryableByName)]
        struct Row {
            #[diesel(sql_type=BigInt)]
            input_tokens: i64,
            #[diesel(sql_type=BigInt)]
            output_tokens: i64,
            #[diesel(sql_type=BigInt)]
            total_tokens: i64,
        }
        let mut c = lock(&self.connection)?;
        let r=sql_query("SELECT COALESCE(SUM(input_tokens),0) AS input_tokens,COALESCE(SUM(output_tokens),0) AS output_tokens,COALESCE(SUM(total_tokens),0) AS total_tokens FROM session_turn WHERE session_id=?").bind::<Text,_>(session_id).get_result::<Row>(&mut *c).map_err(crate::database_error)?;
        Ok(Usage::totals(
            nonnegative(r.input_tokens)?,
            nonnegative(r.output_tokens)?,
            nonnegative(r.total_tokens)?,
        ))
    }
    pub fn session_trace_turns(
        &self,
        session_id: &str,
    ) -> Result<Vec<SessionTraceTurn>, BusinessError> {
        let mut c = lock(&self.connection)?;
        sql_query("SELECT turn_id,session_id,state,model_id,created_at,updated_at,started_at,completed_at,error_code,input_tokens,output_tokens,total_tokens FROM session_turn WHERE session_id=? ORDER BY created_at DESC,turn_id DESC").bind::<Text,_>(session_id).load::<TurnRow>(&mut *c).map_err(crate::database_error)?.into_iter().map(to_trace).collect()
    }
    pub fn begin_turn(
        &self,
        session_id: &str,
        key: &str,
        input: &str,
        model: &str,
    ) -> Result<TurnAdmission, BusinessError> {
        self.begin_turn_with_images(session_id, key, input, model, None, &[])
    }

    pub fn begin_turn_with_images(
        &self,
        session_id: &str,
        key: &str,
        input: &str,
        model: &str,
        reasoning_effort: Option<&str>,
        image_ids: &[String],
    ) -> Result<TurnAdmission, BusinessError> {
        let mut c = lock(&self.connection)?;
        business_transaction(&mut c, |c| {
            let old=sql_query("SELECT state,turn_id,input_json,model_id,response_json FROM session_turn WHERE session_id=? AND submission_idempotency_key=?").bind::<Text,_>(session_id).bind::<Text,_>(key).get_result::<SubmissionRow>(c).optional().map_err(crate::database_error)?;
            if let Some(r) = old {
                let requested = serde_json::to_string(
                    &json!({"input":input,"image_ids":image_ids,"reasoning_effort":reasoning_effort}),
                )?;
                if r.input_json.as_deref() != Some(&requested)
                    || r.model_id.as_deref() != Some(model)
                {
                    return Err(BusinessError::invalid(
                        "idempotency key was reused with different turn input",
                    ));
                }
                return Ok(TurnAdmission {
                    created: false,
                    turn_id: r.turn_id,
                    status: r.state,
                    response: r
                        .response_json
                        .map(|v| serde_json::from_str(&v))
                        .transpose()?,
                });
            }
            let s = session_by_id(c, session_id)?
                .ok_or_else(|| BusinessError::invalid("session not found"))?;
            if s.status != "active" {
                return Err(BusinessError::invalid("session is archived"));
            }
            let id = suncode_common::id::new(suncode_common::id::IdKind::Turn);
            let t = now();
            let input_json = serde_json::to_string(
                &json!({"input":input,"image_ids":image_ids,"reasoning_effort":reasoning_effort}),
            )?;
            sql_query("INSERT INTO session_turn(session_id,submission_idempotency_key,state,created_at,updated_at,turn_id,input_json,model_id,admitted_at) VALUES (?,?, 'admitted',?,?,?,?,?,?)").bind::<Text,_>(session_id).bind::<Text,_>(key).bind::<Text,_>(&t).bind::<Text,_>(&t).bind::<Text,_>(&id).bind::<Text,_>(&input_json).bind::<Text,_>(model).bind::<Text,_>(&t).execute(c).map_err(crate::database_error)?;
            sql_query("UPDATE session SET model_id=?,reasoning_effort=?,updated_at=?,last_activity_at=? WHERE session_id=?")
                .bind::<Text, _>(model)
                .bind::<Nullable<Text>, _>(reasoning_effort)
                .bind::<Text, _>(&t)
                .bind::<Text, _>(&t)
                .bind::<Text, _>(session_id)
                .execute(c)
                .map_err(crate::database_error)?;
            Ok(TurnAdmission {
                created: true,
                turn_id: id,
                status: "pending".into(),
                response: None,
            })
        })
    }

    /// Return the session's latest turn input and image attachments when that turn failed.
    /// The caller is responsible for submitting it with a fresh idempotency key.
    pub fn latest_failed_turn_input(
        &self,
        session_id: &str,
    ) -> Result<Option<(String, String, Vec<String>)>, BusinessError> {
        let mut c = lock(&self.connection)?;
        let Some(row) = sql_query(
            "SELECT input_json, model_id FROM (SELECT input_json, model_id, state FROM session_turn WHERE session_id=? ORDER BY created_at DESC, rowid DESC LIMIT 1) WHERE state='failed'",
        )
        .bind::<Text, _>(session_id)
        .get_result::<RetryInputRow>(&mut *c)
        .optional()
        .map_err(crate::database_error)? else {
            return Ok(None);
        };
        let Some(input_json) = row.input_json else {
            return Ok(None);
        };
        let value: Value = serde_json::from_str(&input_json)
            .map_err(|_| BusinessError::invalid("stored turn input is invalid"))?;
        let input = value
            .get("input")
            .and_then(Value::as_str)
            .ok_or_else(|| BusinessError::invalid("stored turn input is invalid"))?
            .to_string();
        let image_ids = value
            .get("image_ids")
            .and_then(Value::as_array)
            .map(|items| {
                items
                    .iter()
                    .filter_map(Value::as_str)
                    .map(str::to_owned)
                    .collect()
            })
            .unwrap_or_default();
        Ok(Some((input, row.model_id.unwrap_or_default(), image_ids)))
    }
    pub fn mark_turn_started(&self, session_id: &str, key: &str) -> Result<(), BusinessError> {
        let mut c = lock(&self.connection)?;
        let t = now();
        sql_query("UPDATE session_turn SET started_at=COALESCE(started_at,?),updated_at=? WHERE session_id=? AND submission_idempotency_key=? AND state NOT IN ('completed','failed','cancelled','interrupted')").bind::<Text,_>(&t).bind::<Text,_>(&t).bind::<Text,_>(session_id).bind::<Text,_>(key).execute(&mut *c).map_err(crate::database_error)?;
        Ok(())
    }
    pub fn complete_turn(
        &self,
        session_id: &str,
        key: &str,
        response: &Value,
    ) -> Result<(), BusinessError> {
        let mut c = lock(&self.connection)?;
        let t = now();
        let value = serde_json::to_string(response)?;
        let changed = sql_query(
            "UPDATE session_turn SET state='completed',response_json=?,error_json=NULL,
                 error_code=NULL,completed_at=?,updated_at=?,
                 recovery_updated_at=CASE WHEN recovery_status='resuming' THEN ? ELSE recovery_updated_at END,
                 recovery_snapshot_json=CASE WHEN recovery_status='resuming' THEN '{}' ELSE recovery_snapshot_json END,
                 recovery_status=CASE WHEN recovery_status='resuming' THEN 'completed' ELSE recovery_status END
             WHERE session_id=? AND submission_idempotency_key=?
                 AND state NOT IN ('completed','failed','cancelled','interrupted')",
        )
        .bind::<Text, _>(&value)
        .bind::<Text, _>(&t)
        .bind::<Text, _>(&t)
        .bind::<Text, _>(&t)
        .bind::<Text, _>(session_id)
        .bind::<Text, _>(key)
        .execute(&mut *c)
        .map_err(crate::database_error)?;
        if changed != 1 {
            return Err(BusinessError::new(
                "idempotency_conflict",
                "turn is missing or already terminal",
            ));
        }
        Ok(())
    }
    pub fn fail_turn(
        &self,
        session_id: &str,
        key: &str,
        error: &Value,
    ) -> Result<(), BusinessError> {
        let mut c = lock(&self.connection)?;
        let t = now();
        let value = serde_json::to_string(error)?;
        let code = error.get("code").and_then(Value::as_str);
        sql_query("UPDATE session_turn SET state='failed',error_json=?,error_code=COALESCE(?,error_code),completed_at=COALESCE(completed_at,?),updated_at=? WHERE session_id=? AND submission_idempotency_key=? AND state NOT IN ('completed','cancelled','interrupted')").bind::<Text,_>(&value).bind::<Nullable<Text>,_>(code).bind::<Text,_>(&t).bind::<Text,_>(&t).bind::<Text,_>(session_id).bind::<Text,_>(key).execute(&mut *c).map_err(crate::database_error)?;
        Ok(())
    }
    pub fn create_question(
        &self,
        request_id: &str,
        turn_id: &str,
        snapshot: &Value,
    ) -> Result<(), BusinessError> {
        let mut c = lock(&self.connection)?;
        let t = now();
        let value = serde_json::to_string(snapshot)?;
        let changed=sql_query("UPDATE session_turn SET recovery_approval_id=?,recovery_snapshot_json=?,recovery_status='pending',recovery_created_at=?,recovery_updated_at=? WHERE turn_id=? AND (recovery_status IS NULL OR recovery_status='resuming')").bind::<Text,_>(request_id).bind::<Text,_>(&value).bind::<Text,_>(&t).bind::<Text,_>(&t).bind::<Text,_>(turn_id).execute(&mut *c).map_err(crate::database_error)?;
        if changed == 0 {
            Err(BusinessError::invalid(
                "question recovery is already pending or turn is unavailable",
            ))
        } else {
            Ok(())
        }
    }
    pub fn pending_question(&self, session_id: &str) -> Result<Option<Value>, BusinessError> {
        let mut c = lock(&self.connection)?;
        #[derive(QueryableByName)]
        struct Row {
            #[diesel(sql_type=Text)]
            request_id: String,
            #[diesel(sql_type=Text)]
            snapshot: String,
        }
        let Some(row)=sql_query("SELECT recovery_approval_id AS request_id,recovery_snapshot_json AS snapshot FROM session_turn WHERE session_id=? AND recovery_status='pending'").bind::<Text,_>(session_id).get_result::<Row>(&mut *c).optional().map_err(crate::database_error)? else{return Ok(None)};
        let snapshot: Value = serde_json::from_str(&row.snapshot)?;
        let Some(call) = snapshot
            .get("pending_call")
            .filter(|v| v.get("name").and_then(Value::as_str) == Some("question"))
        else {
            return Ok(None);
        };
        Ok(Some(
            json!({"request_id":row.request_id,"session_id":session_id,"turn_id":snapshot.get("turn_id"),"tool_call_id":call.get("call_id"),"questions":call.get("arguments").and_then(|v|v.get("questions")).cloned().unwrap_or_else(||json!([]))}),
        ))
    }
    pub fn question_snapshot(&self, request_id: &str) -> Result<Option<Value>, BusinessError> {
        let mut c = lock(&self.connection)?;
        sql_query("SELECT recovery_snapshot_json AS value FROM session_turn WHERE recovery_approval_id=? AND recovery_status='pending'").bind::<Text,_>(request_id).get_result::<StringRow>(&mut *c).optional().map_err(crate::database_error)?.map(|r|Ok(serde_json::from_str(&r.value)?)).transpose()
    }
    pub fn resolve_question(
        &self,
        id: &str,
        answers: &[Vec<String>],
        rejected: bool,
    ) -> Result<Option<SuspendedTurn>, BusinessError> {
        let mut c = lock(&self.connection)?;
        #[derive(QueryableByName)]
        struct Row {
            #[diesel(sql_type=Text)]
            approval_id: String,
            #[diesel(sql_type=Text)]
            session_id: String,
            #[diesel(sql_type=Text)]
            turn_id: String,
            #[diesel(sql_type=Text)]
            snapshot: String,
        }
        let Some(row)=sql_query("SELECT recovery_approval_id AS approval_id,session_id,turn_id,recovery_snapshot_json AS snapshot FROM session_turn WHERE recovery_approval_id=? AND recovery_status='pending'").bind::<Text,_>(id).get_result::<Row>(&mut *c).optional().map_err(crate::database_error)? else{return Ok(None)};
        let mut snapshot: Value = serde_json::from_str(&row.snapshot)?;
        snapshot["question_answers"] = serde_json::to_value(answers)?;
        snapshot["question_rejected"] = json!(rejected);
        let value = serde_json::to_string(&snapshot)?;
        sql_query("UPDATE session_turn SET recovery_status='resuming',recovery_snapshot_json=?,recovery_updated_at=? WHERE recovery_approval_id=? AND recovery_status='pending'").bind::<Text,_>(&value).bind::<Text,_>(&now()).bind::<Text,_>(id).execute(&mut *c).map_err(crate::database_error)?;
        Ok(Some(SuspendedTurn {
            approval_id: row.approval_id,
            session_id: row.session_id,
            turn_id: row.turn_id,
            snapshot,
            status: "resuming".into(),
        }))
    }
    pub fn finish_suspended(&self, id: &str, status: &str) -> Result<(), BusinessError> {
        let mut c = lock(&self.connection)?;
        let terminal = matches!(status, "completed" | "denied" | "failed");
        sql_query("UPDATE session_turn SET recovery_status=?,recovery_updated_at=?,recovery_snapshot_json=CASE WHEN ? THEN '{}' ELSE recovery_snapshot_json END WHERE recovery_approval_id=?").bind::<Text,_>(status).bind::<Text,_>(&now()).bind::<Integer,_>(terminal as i32).bind::<Text,_>(id).execute(&mut *c).map_err(crate::database_error)?;
        Ok(())
    }

    pub fn cancel_dormant_turn(
        &self,
        session_id: &str,
        turn_id: &str,
    ) -> Result<Option<DormantCancellation>, BusinessError> {
        #[derive(QueryableByName)]
        struct TurnRow {
            #[diesel(sql_type=Text)]
            state: String,
            #[diesel(sql_type=Nullable<Text>)]
            submission_idempotency_key: Option<String>,
            #[diesel(sql_type=Nullable<Text>)]
            model_id: Option<String>,
            #[diesel(sql_type=Nullable<Text>)]
            recovery_approval_id: Option<String>,
            #[diesel(sql_type=Nullable<Text>)]
            recovery_status: Option<String>,
            #[diesel(sql_type=Nullable<Text>)]
            recovery_snapshot_json: Option<String>,
        }
        #[derive(QueryableByName)]
        struct ApprovalRow {
            #[diesel(sql_type=Nullable<Text>)]
            tool_call_id: Option<String>,
        }
        #[derive(QueryableByName)]
        struct ToolUseRow {
            #[diesel(sql_type=Nullable<Text>)]
            session_call_id: Option<String>,
            #[diesel(sql_type=Nullable<Text>)]
            name: Option<String>,
        }
        let mut c = lock(&self.connection)?;
        let row = sql_query(
            "SELECT state,submission_idempotency_key,model_id,recovery_approval_id,recovery_status,recovery_snapshot_json FROM session_turn WHERE session_id=? AND turn_id=?"
        ).bind::<Text,_>(session_id)
            .bind::<Text,_>(turn_id)
            .get_result::<TurnRow>(&mut *c)
            .optional()
            .map_err(crate::database_error)?;
        let Some(row) = row else {
            return Ok(None);
        };
        if matches!(
            row.state.as_str(),
            "completed" | "failed" | "cancelled" | "interrupted"
        ) {
            return Ok(None);
        }
        let pending_kind = match row.recovery_status.as_deref() {
            Some("pending") => {
                let is_question = row
                    .recovery_snapshot_json
                    .as_deref()
                    .and_then(|v| serde_json::from_str::<Value>(v).ok())
                    .and_then(|v| {
                        v.get("pending_call")
                            .and_then(|c| c.get("name"))
                            .and_then(Value::as_str)
                            .map(|name| name == "question")
                    })
                    .unwrap_or(false);
                Some(if is_question { "question" } else { "approval" }.to_string())
            }
            _ => None,
        };
        let pending_request_id = row.recovery_approval_id.clone();
        let pending_tool_call_id = if let Some(request_id) = pending_request_id.as_deref() {
            sql_query("SELECT tool_call_id FROM session_approval_request WHERE approval_id=?")
                .bind::<Text, _>(request_id)
                .get_result::<ApprovalRow>(&mut *c)
                .optional()
                .map_err(crate::database_error)?
                .and_then(|r| r.tool_call_id)
        } else {
            None
        };
        let (pending_call_id, pending_tool_name) = if let Some(tool_call_id) =
            pending_tool_call_id.as_deref()
        {
            sql_query("SELECT session_call_id,name FROM session_tool_use WHERE turn_id=? AND tool_call_id=?")
                    .bind::<Text,_>(turn_id)
                    .bind::<Text,_>(tool_call_id)
                    .get_result::<ToolUseRow>(&mut *c)
                    .optional()
                    .map_err(crate::database_error)?
                    .map(|r| (r.session_call_id, r.name))
                    .unwrap_or((None, None))
        } else {
            (None, None)
        };

        let t = now();
        let changed = business_transaction(&mut c, |c| {
            if let Some(request_id) = pending_request_id.as_deref() {
                sql_query("UPDATE session_approval_request SET status='denied', decision='deny', decision_source='user_cancelled', updated_at=? WHERE approval_id=? AND status='pending'")
                    .bind::<Text, _>(&t)
                    .bind::<Text, _>(request_id)
                    .execute(c)
                    .map_err(crate::database_error)?;
            }
            sql_query("UPDATE session_turn SET state='cancelled', error_code='user_cancelled', completed_at=COALESCE(completed_at,?), updated_at=?, recovery_status='denied', recovery_snapshot_json='{}', recovery_updated_at=? WHERE session_id=? AND turn_id=? AND state NOT IN ('completed','failed','cancelled','interrupted')")
                .bind::<Text, _>(&t)
                .bind::<Text, _>(&t)
                .bind::<Text, _>(&t)
                .bind::<Text, _>(session_id)
                .bind::<Text, _>(turn_id)
                .execute(c)
                .map_err(crate::database_error)
        })?;
        if changed == 0 {
            return Ok(None);
        }
        Ok(Some(DormantCancellation {
            session_id: session_id.to_string(),
            turn_id: turn_id.to_string(),
            submission_idempotency_key: row.submission_idempotency_key,
            model_id: row.model_id,
            pending_request_id,
            pending_tool_call_id,
            pending_call_id,
            pending_tool_name,
            pending_kind,
        }))
    }
}
