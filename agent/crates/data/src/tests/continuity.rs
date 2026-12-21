use super::*;

fn history() -> (Store, String, String) {
    let store = Store::open_memory().unwrap();
    let project = store.project("/tmp/suncode-continuity", "History").unwrap();
    let session = store
        .create_session(&project.project_id, None, None)
        .unwrap();
    let turn = store
        .begin_turn(&session.session_id, "key", "input", "model")
        .unwrap();
    (store, session.session_id, turn.turn_id)
}

fn assistant(ids: &[&str]) -> Message {
    let mut assistant = Message::text("assistant", "");
    assistant.tool_calls = ids
        .iter()
        .map(|id| ToolCall {
            name: "read".into(),
            call_id: id.to_string(),
            arguments: json!({}),
            toolset_name: None,
        })
        .collect();
    assistant
}

fn result(id: &str) -> Message {
    let mut tool = Message::text("tool", id);
    tool.tool_call_id = Some(id.to_string());
    tool
}

#[test]
fn live_context_correlates_results_by_exchange_in_assistant_order() {
    let (store, session, turn) = history();
    let emit = |kind, payload| store.append_content(&session, kind, &payload).unwrap();
    emit(
        "message.assistant",
        json!({
            "message_id":"partial","turn_id":turn,"call_id":"broken","message":assistant(&["missing", "one"])
        }),
    );
    emit(
        "message.user",
        json!({
            "message_id":"later","turn_id":turn,"message":Message::text("user", "continue")
        }),
    );
    emit(
        "message.assistant",
        json!({
            "message_id":"complete","turn_id":turn,"call_id":"later","message":assistant(&["one", "two"])
        }),
    );
    for (id, call) in [("two", "later"), ("missing", "different"), ("one", "later")] {
        emit(
            "tool.state",
            json!({
                "turn_id":turn,"call_id":call,"tool_call_id":id,"state":"succeeded","name":"read"
            }),
        );
        emit(
            "tool.result",
            json!({"turn_id":turn,"tool_call_id":id,"result":{"id":id}}),
        );
    }
    let context = store.context_messages(&session).unwrap();
    assert_eq!(context.len(), 4);
    assert_eq!(context[0].text_content(), "continue");
    assert_eq!(context[1], assistant(&["one", "two"]));
    assert_eq!(context[2].tool_call_id.as_deref(), Some("one"));
    assert_eq!(context[3].tool_call_id.as_deref(), Some("two"));
}

#[test]
fn checkpoint_discards_orphans_and_partial_groups_without_truncating_later_history() {
    let (store, session, turn) = history();
    store.append_content(&session, "context.compacted", &json!({
        "exchange_id":"checkpoint","turn_id":turn,"iteration":1,
        "retained_messages":[
            result("orphan"), assistant(&["one", "missing"]), result("one"),
            Message::text("user","retained"), assistant(&["a","b"]), result("b"), result("a"),
            assistant(&["incomplete"])
        ]
    })).unwrap();
    store
        .append_content(
            &session,
            "message.user",
            &json!({
                "message_id":"later","turn_id":turn,"message":Message::text("user", "new request")
            }),
        )
        .unwrap();
    let context = store.context_messages(&session).unwrap();
    assert_eq!(context[0].role, "system");
    assert_eq!(
        context[1..],
        [
            Message::text("user", "retained"),
            assistant(&["a", "b"]),
            result("a"),
            result("b"),
            Message::text("user", "new request")
        ]
    );
}

#[test]
fn cancellation_preserves_earlier_outcomes_and_the_next_user_message() {
    let (store, session, turn) = history();
    let emit = |kind, payload| store.append_content(&session, kind, &payload).unwrap();
    emit(
        "message.assistant",
        json!({
            "message_id":"assistant","turn_id":turn,"call_id":"exchange","message":assistant(&["one","two"])
        }),
    );
    emit(
        "tool.state",
        json!({
            "turn_id":turn,"call_id":"exchange","name":"read","tool_call_id":"one","state":"succeeded"
        }),
    );
    emit(
        "tool.result",
        json!({"turn_id":turn,"tool_call_id":"one","result":{"value":"read"}}),
    );
    emit(
        "tool.state",
        json!({
            "turn_id":turn,"call_id":"exchange","name":"read","tool_call_id":"two","state":"failed",
            "reason":"cancelled"
        }),
    );
    emit(
        "message.user",
        json!({
            "message_id":"later","turn_id":"new","message":Message::text("user", "resume")
        }),
    );
    let messages = store.context_messages(&session).unwrap();
    assert_eq!(messages.len(), 4);
    assert_eq!(messages[1].text_content(), r#"{"value":"read"}"#);
    assert!(messages[2].text_content().contains("cancelled"));
    assert_eq!(messages[3].text_content(), "resume");
}

#[test]
fn completed_turn_with_stale_recovery_metadata_cannot_be_resumed() {
    let (store, session, turn) = history();
    store
        .complete_turn(&session, "key", &json!({"value":1}))
        .unwrap();
    sql_query(
        "UPDATE session_turn SET recovery_status='resuming', recovery_approval_id='stale',
        recovery_snapshot_json='{}' WHERE turn_id=?",
    )
    .bind::<diesel::sql_types::Text, _>(&turn)
    .execute(&mut *store.connection.lock().unwrap())
    .unwrap();
    assert!(store.recover_startup().unwrap().is_empty());
    assert!(store.resuming_turns().unwrap().is_empty());
    let replay = store.begin_turn(&session, "key", "input", "model").unwrap();
    assert_eq!(replay.status, "completed");
    assert_eq!(replay.response, Some(json!({"value":1})));
}

#[test]
fn completion_requires_an_admitted_nonterminal_turn_and_never_overwrites_a_response() {
    let (store, session, turn) = history();
    assert!(store
        .complete_turn(&session, "missing", &json!({}))
        .is_err());
    store
        .complete_turn(&session, "key", &json!({"value":1}))
        .unwrap();
    assert!(store
        .complete_turn(&session, "key", &json!({"value":2}))
        .is_err());
    store
        .append_content(
            &session,
            "turn.state",
            &json!({"turn_id":turn,"state":"failed","reason":"notification_failed"}),
        )
        .unwrap();
    store
        .fail_turn(&session, "key", &json!({"code":"notification_failed"}))
        .unwrap();
    let replay = store.begin_turn(&session, "key", "input", "model").unwrap();
    assert!(!replay.created);
    assert_eq!(replay.status, "completed");
    assert_eq!(replay.response, Some(json!({"value":1})));
}

#[test]
fn conflicting_tool_ids_cannot_overwrite_an_earlier_request() {
    let (store, session, turn) = history();
    let request = json!({
        "turn_id":turn,"call_id":"first","tool_call_id":"used","name":"read",
        "arguments":{"path":"README.md"},"ordinal":0
    });
    store
        .append_content(&session, "tool.requested", &request)
        .unwrap();
    for ids in [&["new", "used"][..], &["new", "new"][..], &[" "][..]] {
        let error = store
            .validate_tool_call_ids(&turn, &assistant(ids).tool_calls)
            .unwrap_err();
        assert_eq!(error.code, "provider_protocol");
    }
    let mut conflicting = request.clone();
    conflicting["arguments"]["path"] = json!("other.md");
    conflicting["call_id"] = json!("later");
    let error = store
        .append_content(&session, "tool.requested", &conflicting)
        .unwrap_err();
    assert_eq!(error.code, "provider_protocol");
    let recorded = store.turn_tool_use(&turn, "used").unwrap().unwrap();
    assert_eq!(recorded.session_call_id.as_deref(), Some("first"));
    assert_eq!(recorded.request.as_ref(), Some(&request["arguments"]));
    let second = store
        .begin_turn(&session, "key-2", "next", "model")
        .unwrap();
    store
        .validate_tool_call_ids(&second.turn_id, &assistant(&["used"]).tool_calls)
        .unwrap();
}
