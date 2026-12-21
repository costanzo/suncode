//! Operations for `session_tool_use`.

use crate::{
    domain::*,
    store::{lock, Store},
};
use diesel::prelude::*;
use diesel::sql_query;
use diesel::sql_types::Text;
use std::collections::HashSet;
use suncode_common::BusinessError;

pub(crate) fn tool_rows(
    c: &mut diesel::sqlite::SqliteConnection,
    sql: &str,
    key: &str,
) -> Result<Vec<SessionCallToolUse>, BusinessError> {
    let rows = sql_query(sql)
        .bind::<Text, _>(key)
        .load::<crate::rows::ToolRow>(c)
        .map_err(crate::database_error)?;
    rows.into_iter()
        .map(|r| {
            Ok(SessionCallToolUse {
                turn_id: r.turn_id,
                tool_call_id: r.tool_call_id,
                session_call_id: r.session_call_id,
                name: r.name,
                request: r
                    .request_json
                    .map(|v| serde_json::from_str(&v))
                    .transpose()?,
                result: r
                    .result_json
                    .map(|v| serde_json::from_str(&v))
                    .transpose()?,
                state: r.state,
                ordinal: r.ordinal.map(i64::from),
                created_at: r.created_at,
                updated_at: r.updated_at,
                completed_at: r.completed_at,
                error_code: r.error_code,
            })
        })
        .collect()
}
pub(crate) fn load_tool_uses(
    c: &mut diesel::sqlite::SqliteConnection,
    turn_id: &str,
) -> Result<Vec<SessionCallToolUse>, BusinessError> {
    tool_rows(c, "SELECT turn_id,tool_call_id,session_call_id,name,request_json,result_json,state,ordinal,created_at,updated_at,completed_at,error_code FROM session_tool_use WHERE turn_id=? ORDER BY created_at,COALESCE(ordinal,9223372036854775807),tool_call_id", turn_id)
}
pub(crate) fn load_tool_uses_by_call(
    c: &mut diesel::sqlite::SqliteConnection,
    call_id: &str,
) -> Result<Vec<SessionCallToolUse>, BusinessError> {
    tool_rows(c, "SELECT turn_id,tool_call_id,session_call_id,name,request_json,result_json,state,ordinal,created_at,updated_at,completed_at,error_code FROM session_tool_use WHERE session_call_id=? ORDER BY COALESCE(ordinal,9223372036854775807),created_at,tool_call_id", call_id)
}

pub(crate) fn unique_call_ids<'a>(
    calls: &'a [ToolCall],
    prior: impl Iterator<Item = &'a str>,
) -> bool {
    let mut ids: HashSet<_> = prior.collect();
    calls
        .iter()
        .all(|call| !call.call_id.trim().is_empty() && ids.insert(call.call_id.as_str()))
}

impl Store {
    /// The dispatch key and persisted primary key are both scoped to a turn.
    /// Validate the entire batch before its first member can have side effects.
    pub fn validate_tool_call_ids(
        &self,
        turn_id: &str,
        calls: &[ToolCall],
    ) -> Result<(), BusinessError> {
        if calls.is_empty() {
            return Ok(());
        }
        let mut c = lock(&self.connection)?;
        let existing =
            sql_query("SELECT tool_call_id AS value FROM session_tool_use WHERE turn_id=?")
                .bind::<Text, _>(turn_id)
                .load::<crate::rows::StringRow>(&mut *c)
                .map_err(crate::database_error)?;
        if !unique_call_ids(calls, existing.iter().map(|row| row.value.as_str())) {
            return Err(BusinessError::new(
                "provider_protocol",
                "Tool call IDs must be nonempty and unique within a turn",
            ));
        }
        Ok(())
    }

    pub fn session_call_tool_uses(
        &self,
        call_id: &str,
    ) -> Result<Vec<SessionCallToolUse>, BusinessError> {
        let mut c = lock(&self.connection)?;
        load_tool_uses_by_call(&mut c, call_id)
    }

    /// The recorded state and result of one tool call in a turn, if any.
    pub fn turn_tool_use(
        &self,
        turn_id: &str,
        tool_call_id: &str,
    ) -> Result<Option<SessionCallToolUse>, BusinessError> {
        let mut c = lock(&self.connection)?;
        Ok(load_tool_uses(&mut c, turn_id)?
            .into_iter()
            .find(|tool| tool.tool_call_id == tool_call_id))
    }
}
