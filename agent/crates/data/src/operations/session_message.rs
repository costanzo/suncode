//! Operations for `session_message`.

use crate::{
    domain::*,
    store::{lock, Store},
};
use diesel::prelude::*;
use diesel::sql_query;
use diesel::sql_types::{Nullable, Text};
use std::collections::HashMap;
use suncode_common::BusinessError;

#[derive(QueryableByName)]
struct ContextTool {
    #[diesel(sql_type=Text)]
    turn_id: String,
    #[diesel(sql_type=Nullable<Text>)]
    session_call_id: Option<String>,
    #[diesel(sql_type=Text)]
    tool_call_id: String,
    #[diesel(sql_type=Text)]
    payload: String,
}

pub(crate) fn load_messages(
    c: &mut diesel::sqlite::SqliteConnection,
    session_id: &str,
    turn_id: &str,
) -> Result<Vec<SessionCallMessage>, BusinessError> {
    let rows = sql_query("SELECT message_id,session_id,turn_id,session_call_id,role,message_json,created_at FROM session_message WHERE session_id=? AND turn_id=? AND role IN ('user','assistant','thinking') ORDER BY created_at,rowid").bind::<Text,_>(session_id).bind::<Text,_>(turn_id).load::<crate::rows::MessageRow>(c).map_err(crate::database_error)?;
    rows.into_iter()
        .map(|r| {
            Ok(SessionCallMessage {
                message_id: r.message_id,
                session_id: r.session_id,
                turn_id: r.turn_id,
                session_call_id: r.session_call_id,
                role: r.role,
                message: serde_json::from_str(&r.message_json)?,
                created_at: r.created_at,
            })
        })
        .collect()
}

pub(crate) fn load_call_messages(
    c: &mut diesel::sqlite::SqliteConnection,
    session_id: &str,
    call_id: &str,
) -> Result<Vec<SessionCallMessage>, BusinessError> {
    let rows = sql_query("SELECT message_id,session_id,turn_id,session_call_id,role,message_json,created_at FROM session_message WHERE session_id=? AND session_call_id=? AND role IN ('user','assistant','thinking') ORDER BY created_at,rowid").bind::<Text,_>(session_id).bind::<Text,_>(call_id).load::<crate::rows::MessageRow>(c).map_err(crate::database_error)?;
    rows.into_iter()
        .map(|r| {
            Ok(SessionCallMessage {
                message_id: r.message_id,
                session_id: r.session_id,
                turn_id: r.turn_id,
                session_call_id: r.session_call_id,
                role: r.role,
                message: serde_json::from_str(&r.message_json)?,
                created_at: r.created_at,
            })
        })
        .collect()
}

// The provider requires one result per call, adjacent to the assistant message.
// Drop only the broken exchange. A later user message starts independent history.
fn append_exchange(
    out: &mut Vec<Message>,
    message: Message,
    mut results: HashMap<String, Message>,
) {
    let ordered = message
        .tool_calls
        .iter()
        .map(|call| results.remove(&call.call_id))
        .collect::<Option<Vec<_>>>();
    if let Some(ordered) = ordered {
        out.push(message);
        out.extend(ordered);
    }
}

fn repair_incomplete_tool_exchanges(messages: Vec<Message>) -> Vec<Message> {
    let mut out = Vec::with_capacity(messages.len());
    let mut messages = messages.into_iter().peekable();
    while let Some(message) = messages.next() {
        if message.role == "tool" {
            continue;
        }
        if message.role == "assistant" && !message.tool_calls.is_empty() {
            let mut results = HashMap::new();
            while let Some(tool) = messages.next_if(|item| item.role == "tool") {
                if let Some(id) = tool.tool_call_id.clone() {
                    results.insert(id, tool);
                }
            }
            append_exchange(&mut out, message, results);
        } else {
            out.push(message);
        }
    }
    out
}

impl Store {
    pub fn message_page(
        &self,
        session_id: &str,
        limit: usize,
        before_created_at: Option<&str>,
        before_message_id: Option<&str>,
    ) -> Result<SessionMessagePage, BusinessError> {
        #[derive(QueryableByName)]
        struct Row {
            #[diesel(sql_type=Text)]
            message_id: String,
            #[diesel(sql_type=Text)]
            session_id: String,
            #[diesel(sql_type=Nullable<Text>)]
            turn_id: Option<String>,
            #[diesel(sql_type=Nullable<Text>)]
            session_call_id: Option<String>,
            #[diesel(sql_type=Text)]
            role: String,
            #[diesel(sql_type=Text)]
            message_json: String,
            #[diesel(sql_type=Text)]
            created_at: String,
        }
        let page_size = limit.clamp(1, 100);
        let mut c = lock(&self.connection)?;
        let rows = if let (Some(created_at), Some(message_id)) =
            (before_created_at, before_message_id)
        {
            sql_query("SELECT message_id,session_id,turn_id,session_call_id,role,message_json,created_at FROM session_message WHERE session_id=? AND role IN ('user','assistant','thinking') AND (created_at < ? OR (created_at = ? AND message_id < ?)) ORDER BY created_at DESC,message_id DESC LIMIT ?")
                .bind::<Text, _>(session_id)
                .bind::<Text, _>(created_at)
                .bind::<Text, _>(created_at)
                .bind::<Text, _>(message_id)
                .bind::<diesel::sql_types::Integer, _>((page_size + 1) as i32)
                .load::<Row>(&mut *c)
                .map_err(crate::database_error)?
        } else {
            sql_query("SELECT message_id,session_id,turn_id,session_call_id,role,message_json,created_at FROM session_message WHERE session_id=? AND role IN ('user','assistant','thinking') ORDER BY created_at DESC,message_id DESC LIMIT ?")
                .bind::<Text, _>(session_id)
                .bind::<diesel::sql_types::Integer, _>((page_size + 1) as i32)
                .load::<Row>(&mut *c)
                .map_err(crate::database_error)?
        };
        let has_more = rows.len() > page_size;
        let mut rows = rows;
        if has_more {
            rows.truncate(page_size);
        }
        rows.reverse();
        let oldest_created_at = rows.first().map(|row| row.created_at.clone());
        let oldest_message_id = rows.first().map(|row| row.message_id.clone());
        let messages = rows
            .into_iter()
            .map(|row| {
                Ok(SessionCallMessage {
                    message_id: row.message_id,
                    session_id: row.session_id,
                    turn_id: row.turn_id,
                    session_call_id: row.session_call_id,
                    role: row.role,
                    message: serde_json::from_str(&row.message_json)?,
                    created_at: row.created_at,
                })
            })
            .collect::<Result<Vec<_>, BusinessError>>()?;
        Ok(SessionMessagePage {
            messages,
            has_more,
            oldest_created_at,
            oldest_message_id,
        })
    }

    pub fn messages(&self, session_id: &str) -> Result<Vec<Message>, BusinessError> {
        #[derive(QueryableByName)]
        struct Row {
            #[diesel(sql_type=Text)]
            message_json: String,
        }
        let mut c = lock(&self.connection)?;
        let rows=sql_query("SELECT message_json FROM session_message WHERE session_id=? AND role IN ('user','assistant','thinking') ORDER BY created_at,rowid").bind::<Text,_>(session_id).load::<Row>(&mut *c).map_err(crate::database_error)?;
        rows.into_iter()
            .map(|r| Ok(serde_json::from_str(&r.message_json)?))
            .collect()
    }
    pub fn context_messages(&self, session_id: &str) -> Result<Vec<Message>, BusinessError> {
        let mut c = lock(&self.connection)?;
        #[derive(QueryableByName)]
        struct CompactionRow {
            #[diesel(sql_type=Text)]
            output: String,
        }
        let compaction: Option<CompactionRow> = sql_query("SELECT output_message_json AS output FROM session_call WHERE session_id=? AND finish_reason='context_compacted' ORDER BY rowid DESC LIMIT 1").bind::<Text,_>(session_id).get_result::<CompactionRow>(&mut *c).optional().map_err(crate::database_error)?;
        let Some(compaction) = compaction else {
            return self.load_live_context_messages(session_id, &mut c);
        };
        let value: serde_json::Value = serde_json::from_str(&compaction.output)?;
        let retained = value.get("retained_messages").cloned().ok_or_else(|| {
            BusinessError::database("compaction checkpoint is missing retained messages")
        })?;
        let mut out = repair_incomplete_tool_exchanges(serde_json::from_value(retained)?);
        let summary = value
            .get("summary")
            .cloned()
            .unwrap_or_else(|| serde_json::json!({}));
        if !out.iter().any(|message| {
            message.role == "system" && message.text_content().contains("suncode_context_summary")
        }) {
            out.insert(
                0,
                Message::text(
                    "system",
                    serde_json::to_string(
                        &serde_json::json!({"type":"suncode_context_summary","summary":summary}),
                    )
                    .unwrap_or_default(),
                ),
            );
        }
        let message_boundary = value
            .get("message_rowid_boundary")
            .and_then(serde_json::Value::as_i64)
            .ok_or_else(|| {
                BusinessError::database("compaction checkpoint is missing its message boundary")
            })?;
        let tool_boundary = value
            .get("tool_rowid_boundary")
            .and_then(serde_json::Value::as_i64)
            .ok_or_else(|| {
                BusinessError::database("compaction checkpoint is missing its tool boundary")
            })?;
        out.extend(self.load_context_rows_after(
            session_id,
            message_boundary,
            tool_boundary,
            &mut c,
        )?);
        Ok(out)
    }

    fn load_live_context_messages(
        &self,
        session_id: &str,
        c: &mut diesel::sqlite::SqliteConnection,
    ) -> Result<Vec<Message>, BusinessError> {
        self.load_context_rows_after(session_id, 0, 0, c)
    }

    fn load_context_rows_after(
        &self,
        session_id: &str,
        message_boundary: i64,
        tool_boundary: i64,
        c: &mut diesel::sqlite::SqliteConnection,
    ) -> Result<Vec<Message>, BusinessError> {
        // Concurrent tools may finish in any order. Match them to the originating
        // exchange, never to a neighboring message with a similar timestamp or ID.
        let tools = sql_query(
            "SELECT tool.turn_id, tool.session_call_id, tool.tool_call_id,
                    COALESCE(tool.result_json, json_object('status', tool.state,
                        'error', json_object('code', COALESCE(tool.error_code, tool.state)))) AS payload
             FROM session_tool_use AS tool JOIN session_turn AS turn ON turn.turn_id=tool.turn_id
             WHERE turn.session_id=? AND tool.rowid>? AND
                 ((tool.state IN ('succeeded','failed') AND tool.result_json IS NOT NULL)
                  OR (tool.state='failed' AND tool.error_code IN ('cancelled','user_cancelled','turn_timeout'))
                  OR tool.state IN ('denied','timed_out','unknown_completion'))",
        )
            .bind::<Text, _>(session_id)
            .bind::<diesel::sql_types::BigInt, _>(tool_boundary)
            .load::<ContextTool>(c)
            .map_err(crate::database_error)?;
        let mut exchanges = HashMap::new();
        for tool in tools {
            let mut result = Message::text("tool", tool.payload);
            result.tool_call_id = Some(tool.tool_call_id.clone());
            exchanges
                .entry((Some(tool.turn_id), tool.session_call_id))
                .or_insert_with(HashMap::new)
                .insert(tool.tool_call_id, result);
        }
        let rows = sql_query(
            "SELECT message_id, session_id, turn_id, session_call_id, role, message_json, created_at
             FROM session_message WHERE session_id=? AND rowid>? AND role IN ('user','assistant','thinking')
             ORDER BY created_at, rowid",
        )
        .bind::<Text, _>(session_id)
        .bind::<diesel::sql_types::BigInt, _>(message_boundary)
        .load::<crate::rows::MessageRow>(c)
        .map_err(crate::database_error)?;
        let mut out = Vec::with_capacity(rows.len());
        for row in rows {
            let message: Message = serde_json::from_str(&row.message_json)?;
            if message.role == "assistant" && !message.tool_calls.is_empty() {
                if let Some(results) = exchanges.remove(&(row.turn_id, row.session_call_id)) {
                    append_exchange(&mut out, message, results);
                }
            } else {
                out.push(message);
            }
        }
        Ok(out)
    }
    pub fn session_call_messages(
        &self,
        session_id: &str,
        call_id: &str,
    ) -> Result<Vec<SessionCallMessage>, BusinessError> {
        let mut c = lock(&self.connection)?;
        load_call_messages(&mut c, session_id, call_id)
    }
}
