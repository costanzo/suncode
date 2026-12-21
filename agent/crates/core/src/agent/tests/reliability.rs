use super::*;

#[test]
fn partial_finishes_never_authorize_calls_or_success() {
    for reason in [
        "length",
        "max_tokens",
        "incomplete",
        "content_filter",
        "pause_turn",
        "refusal",
        "",
    ] {
        for calls in [false, true] {
            assert!(!run::finish_is_complete(reason, calls), "{reason}");
        }
    }
    for reason in ["tool_calls", "tool_use"] {
        assert!(!run::finish_is_complete(reason, false));
        assert!(run::finish_is_complete(reason, true));
    }
}

fn call(index: usize, name: &str, args: Value) -> Value {
    json!({"index":index, "id":format!("step-{index}"),
        "function":{"name":name, "arguments":args.to_string()}})
}

fn scripted_router(release: Arc<tokio::sync::Notify>) -> Router {
    Router::new().route("/responses", post(move |Json(body): Json<Value>| {
        let release = release.clone();
        async move {
            let input = body["input"].as_array().unwrap();
            let user = input.iter().rev().find(|item| item["role"] == "user").unwrap()["content"].as_str().unwrap();
            let done = input.last().unwrap()["type"] == "function_call_output";
            let write = |i| call(i, "write", json!({"path":"marker.txt","content":"written"}));
            let question = call(0, "question", json!({"questions":[{
                "header":"Choice","question":"Continue?", "custom":false,
                "options":[{"label":"Yes","description":"Continue"}]
            }]}));
            let calls = match (user, done) {
                ("gated", false) => {
                    release.notified().await;
                    vec![write(0)]
                }
                ("ask", false) => vec![question],
                ("two writes", false) => vec![
                    write(0),
                    call(1, "write", json!({"path":"second.txt","content":"second"})),
                ],
                ("batch", false) => vec![question, write(1), call(2,"read",json!({"path":"marker.txt"}))],
                ("partial", false) => vec![write(0)],
                ("stop" | "revoke" | "deadline", false) => {
                    let command = if user == "deadline" {
                        if cfg!(windows) { "Start-Sleep -Seconds 3" } else { "sleep 3" }
                    } else if cfg!(windows) {
                        "Set-Content ready.txt ready; while (!(Test-Path release.txt)) { Start-Sleep -Milliseconds 30 }"
                    } else {
                        "echo ready > ready.txt; while [ ! -f release.txt ]; do sleep 0.05; done"
                    };
                    vec![call(0, "bash", json!({"command":command,"timeout":10000})), write(1)]
                }
                _ => vec![],
            };
            let text = if user == "partial" { "fragment" } else if calls.is_empty() { "ok" } else { "" };
            let mut stream = responses_stream(vec![json!({"choices":[{"delta":{"content":text,"tool_calls":calls}}],
                "usage":{"input_tokens":7,"output_tokens":2,"total_tokens":9}})]);
            if user == "partial" {
                stream = stream.replace("completed", "incomplete");
            }
            ([(header::CONTENT_TYPE, "text/event-stream")], stream)
        }
    }))
}

async fn until(mut predicate: impl FnMut() -> bool) {
    tokio::time::timeout(Duration::from_secs(8), async {
        while !predicate() {
            tokio::time::sleep(Duration::from_millis(10)).await;
        }
    })
    .await
    .expect("expected turn progress");
}

#[tokio::test]
async fn incomplete_response_keeps_partial_text_and_usage_without_dispatch() {
    let (agent, store, root, server, id) =
        fixture_with_router(47_616, scripted_router(Default::default())).await;
    store
        .set_setting("session", &id, "full_control", &json!(true))
        .unwrap();
    let error = agent
        .submit(&id, "key", "partial", None, None)
        .await
        .unwrap_err();
    assert_eq!(error.code, "provider_incomplete");
    assert_eq!(error.details["finish_reason"], "incomplete");
    assert!(!root.join("marker.txt").exists());
    let messages = store.messages(&id).unwrap();
    let partial = messages.last().unwrap();
    assert_eq!(partial.text_content(), "fragment");
    assert!(partial.tool_calls.is_empty());
    assert_eq!(store.session_trace_turns(&id).unwrap()[0].total_tokens, 9);
    assert_eq!(store.session_trace_turns(&id).unwrap()[0].state, "failed");
    server.abort();
}

#[tokio::test]
async fn undecodable_read_is_recoverable_and_grep_preserves_both_columns() {
    let router = Router::new().route(
        "/responses",
        post(|Json(body): Json<Value>| async move {
            let results = body["input"]
                .as_array()
                .unwrap()
                .iter()
                .filter(|item| item["type"] == "function_call_output")
                .map(|item| &item["output"])
                .collect::<Vec<_>>();
            let delta = if results.is_empty() {
                json!({"tool_calls":[
                    call(0, "read", json!({"path":"legacy.txt"})),
                    call(1, "grep", json!({"pattern":"needle","path":"README.md"}))
                ]})
            } else {
                json!({"content":serde_json::to_string(&results).unwrap()})
            };
            (
                [(header::CONTENT_TYPE, "text/event-stream")],
                responses_stream(vec![json!({"choices":[{"delta":delta}]})]),
            )
        }),
    );
    let (agent, store, root, server, id) = fixture_with_router(47_616, router).await;
    fs::write(root.join("legacy.txt"), [0xd6, 0xd0, 0xce, 0xc4]).unwrap();
    fs::write(root.join("README.md"), "中文needle").unwrap();
    let response = agent
        .submit(&id, "key", "inspect", None, None)
        .await
        .unwrap();
    server.abort();
    assert!(matches!(
        response,
        TurnResponse::Completed { tool_calls: 2, .. }
    ));

    let turns = store.session_conversation_turns(&id).unwrap();
    let tools = &turns[0].tool_uses;
    assert_eq!(tools.len(), 2);
    assert_eq!(tools[0].state, "failed", "{tools:#?}");
    assert_eq!(tools[0].error_code.as_deref(), Some("encoding_unsupported"));
    let read = tools[0].result.as_ref().unwrap();
    assert_eq!(read["error"]["code"], "encoding_unsupported");
    for key in [
        "content",
        "data_base64",
        "sha256",
        "source_sha256",
        "file_observation",
    ] {
        assert!(read.get(key).is_none(), "{key} present in {read}");
    }
    let grep = tools[1].result.as_ref().unwrap();
    assert_eq!(grep["matches"][0]["column"], 7);
    assert_eq!(grep["matches"][0]["unicode_column"], 3);

    // The provider echoed both outputs. Check what reached the next model iteration.
    let reply = store.messages(&id).unwrap().last().unwrap().text_content();
    let outputs: Vec<String> = serde_json::from_str(&reply).unwrap();
    assert_eq!(outputs.len(), 2);
    assert_eq!(&serde_json::from_str::<Value>(&outputs[0]).unwrap(), read);
    assert_eq!(&serde_json::from_str::<Value>(&outputs[1]).unwrap(), grep);
}

#[tokio::test]
async fn noninteractive_question_returns_a_tool_error_without_suspension() {
    let (mut agent, store, _, server, id) =
        fixture_with_router(47_616, scripted_router(Default::default())).await;
    agent.services.non_interactive = true;
    assert!(matches!(
        agent.submit(&id, "key", "ask", None, None).await.unwrap(),
        TurnResponse::Completed { .. }
    ));
    assert!(store.pending_question(&id).unwrap().is_none());
    let turns = store.session_conversation_turns(&id).unwrap();
    assert_eq!(
        turns[0].tool_uses[0].error_code.as_deref(),
        Some("tool_unavailable")
    );
    server.abort();
}

#[tokio::test]
async fn child_cannot_expand_a_session_ceiling_even_when_the_intersection_is_empty() {
    for scope in ["read,delegate_agent", "delegate_agent"] {
        let (agent, store, _, server, id) = fixture().await;
        store
            .set_setting("session", &id, "tool_allowlist", &json!(scope))
            .unwrap();
        agent
            .submit(&id, "key", "delegate SWE to write", None, None)
            .await
            .unwrap();
        let invocations = store.subagent_invocations_for_parent(&id).unwrap();
        assert_eq!(
            invocations[0].error_code.as_deref(),
            Some("agent_tool_denied")
        );
        assert!(store
            .pending_approval(&invocations[0].child_session_id)
            .unwrap()
            .is_none());
        server.abort();
    }
}

#[tokio::test]
async fn question_then_approval_reuses_admission_and_ordinals() {
    let (agent, store, root, server, id) =
        fixture_with_router(47_616, scripted_router(Default::default())).await;
    let project = store
        .session_by_id(&id)
        .unwrap()
        .unwrap()
        .project_id
        .unwrap();
    store
        .set_setting("project", &project, "tool_call_limit", &json!(3))
        .unwrap();
    let question = agent
        .submit(&id, "key", "batch", None, None)
        .await
        .unwrap_err();
    let request_id = question.details["request_id"].as_str().unwrap();
    let mut snapshot: Continuation =
        serde_json::from_value(store.question_snapshot(request_id).unwrap().unwrap()).unwrap();
    assert_eq!(snapshot.tool_calls, 3);
    assert_eq!(snapshot.next_tool_ordinal, 1);
    snapshot.active_since = Some(Instant::now() - Duration::from_secs(2));
    let saved = support::continuation_snapshot(&snapshot).unwrap();
    assert!(saved["turn_timeout_ms"].as_u64().unwrap() <= snapshot.turn_timeout_ms - 2_000);
    agent
        .resolve_question(request_id, vec![vec!["Yes".into()]], false)
        .await
        .unwrap();
    until(|| store.pending_approval(&id).unwrap().is_some()).await;
    assert!(!root.join("marker.txt").exists());
    let approval = store.pending_approval(&id).unwrap().unwrap();
    agent
        .resolve_approval(&approval.approval_id, "allow_once")
        .await
        .unwrap();
    until(|| !agent.active_turns.lock().unwrap().contains_key(&id)).await;
    let turns = store.session_conversation_turns(&id).unwrap();
    assert_eq!(turns[0].state, "completed");
    let mut ordinals = turns[0]
        .tool_uses
        .iter()
        .map(|tool| tool.ordinal.unwrap())
        .collect::<Vec<_>>();
    ordinals.sort_unstable();
    assert_eq!(ordinals, [0, 1, 2]);
    assert!(turns[0]
        .tool_uses
        .iter()
        .all(|tool| tool.state == "succeeded"));
    let response = agent.submit(&id, "key", "batch", None, None).await.unwrap();
    assert!(matches!(
        response,
        TurnResponse::Completed { tool_calls: 3, .. }
    ));
    server.abort();
}

#[tokio::test]
async fn followups_resume_fifo_across_two_separate_suspensions() {
    let release = Arc::new(tokio::sync::Notify::new());
    let (agent, store, _, server, id) =
        fixture_with_router(47_616, scripted_router(release.clone())).await;
    let running = {
        let agent = agent.clone();
        let id = id.clone();
        tokio::spawn(async move { agent.submit(&id, "first", "gated", None, None).await })
    };
    until(|| !store.provider_exchanges(&id).unwrap().is_empty()).await;
    for text in ["ask", "third", "fourth"] {
        assert!(matches!(
            agent.submit(&id, text, text, None, None).await.unwrap(),
            TurnResponse::Queued { .. }
        ));
    }
    let duplicate = agent
        .submit(&id, "ask", "different", None, None)
        .await
        .unwrap_err();
    assert_eq!(duplicate.code, "invalid_arguments");
    release.notify_one();
    let error = running.await.unwrap().unwrap_err();
    let approval = error.details["approval_id"].as_str().unwrap();
    agent
        .resolve_approval(approval, "allow_once")
        .await
        .unwrap();
    until(|| store.pending_question(&id).unwrap().is_some()).await;
    assert_eq!(agent.queued_messages(&id).unwrap().len(), 2);
    let pending = store.pending_question(&id).unwrap().unwrap();
    agent
        .resolve_question(pending["request_id"].as_str().unwrap(), vec![], true)
        .await
        .unwrap();
    until(|| {
        store
            .session_trace_turns(&id)
            .unwrap()
            .iter()
            .filter(|t| t.state == "completed")
            .count()
            == 4
    })
    .await;
    let users = store
        .messages(&id)
        .unwrap()
        .iter()
        .filter(|msg| msg.role == "user")
        .map(Message::text_content)
        .collect::<Vec<_>>();
    assert_eq!(users, ["gated", "ask", "third", "fourth"]);
    assert!(agent.queued_messages(&id).unwrap().is_empty());
    server.abort();
}

#[tokio::test]
async fn cancellation_and_revocation_during_a_command_protect_later_writes() {
    for scenario in ["stop", "revoke", "deadline"] {
        let (agent, store, root, server, id) =
            fixture_with_router(47_616, scripted_router(Default::default())).await;
        store
            .set_setting("session", &id, "full_control", &json!(true))
            .unwrap();
        let expected = match scenario {
            "stop" => "cancelled",
            "revoke" => "approval_required",
            _ => {
                store
                    .set_setting("session", &id, "turn_timeout_ms", &json!(1000))
                    .unwrap();
                "turn_timeout"
            }
        };
        let running = {
            let agent = agent.clone();
            let id = id.clone();
            tokio::spawn(async move { agent.submit(&id, "key", scenario, None, None).await })
        };
        if scenario != "deadline" {
            until(|| root.join("ready.txt").is_file()).await;
            if scenario == "stop" {
                let turn = agent.active_turns.lock().unwrap()[&id].clone();
                assert!(agent.cancel(&turn));
            } else {
                store
                    .set_setting("session", &id, "full_control", &json!(false))
                    .unwrap();
            }
            fs::write(root.join("release.txt"), "ready").unwrap();
        }
        let error = running.await.unwrap().unwrap_err();
        assert_eq!(error.code, expected);
        assert!(!root.join("marker.txt").exists());
        let turns = store.session_conversation_turns(&id).unwrap();
        let write = turns[0]
            .tool_uses
            .iter()
            .find(|tool| tool.name == "write")
            .unwrap();
        assert_eq!(
            write.state,
            if scenario == "revoke" {
                "awaiting_approval"
            } else {
                "failed"
            }
        );
        server.abort();
    }
}

#[tokio::test]
async fn allow_session_applies_to_siblings_after_a_previously_false_grant() {
    let (agent, store, root, server, id) =
        fixture_with_router(47_616, scripted_router(Default::default())).await;
    store
        .set_setting("session", &id, "full_control", &json!(false))
        .unwrap();
    let error = agent
        .submit(&id, "grant", "two writes", None, None)
        .await
        .unwrap_err();
    agent
        .resolve_approval(
            error.details["approval_id"].as_str().unwrap(),
            "allow_session",
        )
        .await
        .unwrap();
    until(|| !agent.active_turns.lock().unwrap().contains_key(&id)).await;
    assert!(store.pending_approval(&id).unwrap().is_none());
    assert_eq!(
        fs::read_to_string(root.join("second.txt")).unwrap(),
        "second"
    );
    assert_eq!(
        store.session_trace_turns(&id).unwrap()[0].state,
        "completed"
    );
    server.abort();
}

#[tokio::test]
async fn cancelling_an_approved_command_records_skipped_siblings() {
    let (agent, store, root, server, id) =
        fixture_with_router(47_616, scripted_router(Default::default())).await;
    let error = agent
        .submit(&id, "resume", "stop", None, None)
        .await
        .unwrap_err();
    agent
        .resolve_approval(
            error.details["approval_id"].as_str().unwrap(),
            "allow_session",
        )
        .await
        .unwrap();
    until(|| root.join("ready.txt").is_file()).await;
    assert!(agent.cancel(error.details["turn_id"].as_str().unwrap()));
    fs::write(root.join("release.txt"), "ready").unwrap();
    until(|| !agent.active_turns.lock().unwrap().contains_key(&id)).await;
    let turns = store.session_conversation_turns(&id).unwrap();
    assert_eq!(turns[0].state, "cancelled");
    let write = turns[0]
        .tool_uses
        .iter()
        .find(|tool| tool.name == "write")
        .unwrap();
    assert_eq!(write.error_code.as_deref(), Some("cancelled"));
    assert_eq!(write.ordinal, Some(1));
    assert!(!root.join("marker.txt").exists());
    assert_eq!(store.provider_exchanges(&id).unwrap().len(), 1);
    server.abort();
}

#[tokio::test]
async fn busy_child_rejects_public_input_before_queueing() {
    let (agent, store, _, server, id) = fixture().await;
    let project = store
        .session_by_id(&id)
        .unwrap()
        .unwrap()
        .project_id
        .unwrap();
    let specialist = suncode_agents::specialist_by_name("swe-agent").unwrap();
    let child = store
        .create_child_session(
            &project,
            &id,
            specialist.id,
            specialist.version,
            "test",
            "deepseek-v4-flash",
        )
        .unwrap();
    let session = &child.session_id;
    let _guard = agent.session_lock(session).await.lock_owned().await;
    agent
        .active_turns
        .lock()
        .unwrap()
        .insert(session.clone(), "busy".to_string());
    let error = agent
        .submit(session, "key", "steer", None, None)
        .await
        .unwrap_err();
    assert_eq!(error.code, "child_session_read_only");
    assert!(agent.queued_messages(session).unwrap().is_empty());
    server.abort();
}
