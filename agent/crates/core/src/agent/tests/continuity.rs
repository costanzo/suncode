use super::*;

#[tokio::test]
async fn denial_preserves_the_reason_and_the_next_turn_in_provider_history() {
    let (agent, store, _root, server, session) = fixture().await;
    let error = agent
        .submit(&session, "one", "write", None, None)
        .await
        .unwrap_err();
    let approval = error.details["approval_id"].as_str().unwrap();
    assert!(agent.resolve_approval(approval, "deny").await.unwrap());
    agent
        .submit(&session, "two", "follow up", None, None)
        .await
        .unwrap();
    let messages = store.context_messages(&session).unwrap();
    assert_eq!(messages[2].tool_call_id.as_deref(), Some("write-call"));
    assert!(messages[2].text_content().contains("user_denied"));
    assert_eq!(messages[3].text_content(), "follow up");
    assert_eq!(messages[4].text_content(), "queued done");
    server.abort();
}

#[tokio::test]
async fn duplicate_submissions_return_the_original_completion_without_a_second_request() {
    let (agent, store, _root, server, session) = fixture().await;
    let first = agent
        .submit(&session, "key", "follow up", None, None)
        .await
        .unwrap();
    let second = agent
        .submit(&session, "key", "follow up", None, None)
        .await
        .unwrap();
    assert_eq!(
        serde_json::to_value(first).unwrap(),
        serde_json::to_value(second).unwrap()
    );
    let error = agent
        .submit(&session, "key", "different", None, None)
        .await
        .unwrap_err();
    assert_eq!(error.code, "invalid_arguments");
    assert_eq!(store.provider_exchanges(&session).unwrap().len(), 1);
    server.abort();
}

async fn approved(agent: &AgentRuntime, store: &Store, session: &str, text: &str) -> Continuation {
    let error = agent
        .submit(session, "key", text, None, None)
        .await
        .unwrap_err();
    let approval = error.details["approval_id"].as_str().unwrap();
    // Stop after the durable decision, before starting the asynchronous worker.
    let suspended = store
        .resolve_approval(approval, "allow_once")
        .unwrap()
        .unwrap();
    serde_json::from_value(suspended.snapshot).unwrap()
}

async fn recover(agent: &AgentRuntime, turn: &Continuation) {
    agent.recover().await.unwrap();
    tokio::time::timeout(Duration::from_secs(5), async {
        while agent
            .active_turns
            .lock()
            .unwrap()
            .contains_key(&turn.session_id)
        {
            tokio::time::sleep(Duration::from_millis(10)).await;
        }
    })
    .await
    .unwrap();
    assert!(!agent
        .cancellations
        .lock()
        .unwrap()
        .contains_key(&turn.turn_id));
    assert!(agent.services.store.resuming_turns().unwrap().is_empty());
}

#[tokio::test]
async fn restart_after_approval_dispatches_an_untouched_call_once_and_keeps_the_response() {
    let (agent, store, root, server, session) = fixture().await;
    let turn = approved(&agent, &store, &session, "write").await;
    recover(&agent, &turn).await;
    assert_eq!(
        fs::read_to_string(root.join("README.md")).unwrap(),
        "updated"
    );
    assert!(matches!(
        agent
            .submit(&session, "key", "write", None, None)
            .await
            .unwrap(),
        TurnResponse::Completed { tool_calls: 1, .. }
    ));
    assert_eq!(store.provider_exchanges(&session).unwrap().len(), 2);
    server.abort();
}

#[tokio::test]
async fn resolved_question_recovers_its_answers_and_the_already_charged_suffix() {
    let router = Router::new().route(
        "/responses",
        post(|Json(body): Json<Value>| async move {
            let replied = body["input"].as_array().unwrap().iter().any(|item| {
                item["type"] == "function_call_output"
            });
            let delta = if replied {
                json!({"content":"done"})
            } else {
                let question = json!({"questions":[{
                    "header":"Mode","question":"Choose one","custom":false,
                    "options":[{"label":"Fast","description":"Quick"}]
                }]});
                json!({"tool_calls":[
                    {"index":0,"id":"ask","function":{"name":"question","arguments":question.to_string()}},
                    {"index":1,"id":"read","function":{"name":"read","arguments":json!({"path":"README.md"}).to_string()}}
                ]})
            };
            (
                [(header::CONTENT_TYPE, "text/event-stream")],
                responses_stream(vec![json!({"choices":[{"delta":delta}]})]),
            )
        }),
    );
    let (agent, store, _root, server, session) = fixture_with_router(47_616, router).await;
    let project = store
        .session_by_id(&session)
        .unwrap()
        .unwrap()
        .project_id
        .unwrap();
    store
        .set_setting("project", &project, "tool_call_limit", &json!(2))
        .unwrap();
    let error = agent
        .submit(&session, "key", "ask", None, None)
        .await
        .unwrap_err();
    assert_eq!(error.code, "question_required");
    let request = error.details["request_id"].as_str().unwrap();
    let snapshot = store
        .resolve_question(request, &[vec!["Fast".into()]], false)
        .unwrap()
        .unwrap();
    let turn: Continuation = serde_json::from_value(snapshot.snapshot).unwrap();
    recover(&agent, &turn).await;
    let trace = store.session_conversation_turns(&session).unwrap();
    assert_eq!(trace[0].state, "completed");
    let tools = &trace[0].tool_uses;
    assert_eq!(tools.len(), 2);
    assert_eq!(tools[0].ordinal, Some(0));
    assert_eq!(
        tools[0].result.as_ref().unwrap()["answers"],
        json!([["Fast"]])
    );
    assert_eq!(tools[1].ordinal, Some(1));
    assert_eq!(tools[1].state, "succeeded");
    server.abort();
}

#[tokio::test]
async fn restart_during_dispatch_records_unknown_completion_without_running_the_operation() {
    let (agent, store, root, server, session) = fixture().await;
    let turn = approved(&agent, &store, &session, "write").await;
    agent
        .services
        .tool_state(
            &turn,
            turn.pending_call.as_ref().unwrap(),
            ToolState::Executing,
            None,
        )
        .unwrap();
    recover(&agent, &turn).await;
    let trace = store.session_conversation_turns(&session).unwrap();
    assert_eq!(trace[0].state, "interrupted");
    assert_eq!(trace[0].tool_uses[0].state, "unknown_completion");
    assert_eq!(store.provider_exchanges(&session).unwrap().len(), 1);
    assert_eq!(fs::read_to_string(root.join("README.md")).unwrap(), "hello");
    assert!(store
        .context_messages(&session)
        .unwrap()
        .last()
        .unwrap()
        .text_content()
        .contains("unknown_completion"));
    server.abort();
}

#[tokio::test]
async fn restart_rejects_an_approval_when_persisted_arguments_do_not_match() {
    let (agent, store, root, server, session) = fixture().await;
    let turn = approved(&agent, &store, &session, "write").await;
    store
        .append_content(
            &session,
            "provider.exchange.completed",
            &json!({
                "turn_id":turn.turn_id,"exchange_id":turn.active_call_id,
                "tool_calls":[{"call_id":"write-call","name":"write","arguments":{"path":"different"}}]
            }),
        )
        .unwrap();
    recover(&agent, &turn).await;
    assert_eq!(
        store.session_trace_turns(&session).unwrap()[0].state,
        "interrupted"
    );
    assert_eq!(fs::read_to_string(root.join("README.md")).unwrap(), "hello");
    server.abort();
}

#[tokio::test]
async fn duplicate_tool_ids_fail_before_any_batch_member_can_run() {
    let router = Router::new().route(
        "/responses",
        post(|| async {
            let calls = (0..2).map(|index| json!({
                "index":index,"id":"duplicate","function":{
                    "name":"write","arguments":json!({"path":"marker.txt","content":index.to_string()}).to_string()
                }
            })).collect::<Vec<_>>();
            (
                [(header::CONTENT_TYPE, "text/event-stream")],
                responses_stream(vec![json!({"choices":[{"delta":{"tool_calls":calls}}]})]),
            )
        }),
    );
    let (agent, store, root, server, session) = fixture_with_router(47_616, router).await;
    store
        .set_setting("session", &session, "full_control", &json!(true))
        .unwrap();
    let error = agent
        .submit(&session, "duplicate", "write", None, None)
        .await
        .unwrap_err();
    assert_eq!(error.code, "provider_protocol");
    assert!(!root.join("marker.txt").exists());
    let exchanges = store.provider_exchanges(&session).unwrap();
    assert_eq!(exchanges.len(), 1);
    assert_eq!(exchanges[0].state, "failed");
    assert!(store.session_conversation_turns(&session).unwrap()[0]
        .tool_uses
        .is_empty());
    server.abort();
}

#[tokio::test]
async fn restart_reuses_an_approved_shell_result_only_before_the_next_exchange() {
    for next_exchange in [false, true] {
        let (agent, store, _root, server, session) = fixture().await;
        let turn = approved(&agent, &store, &session, "shell snapshot").await;
        let call = turn.pending_call.as_ref().unwrap();
        agent
            .services
            .tool_state(&turn, call, ToolState::Succeeded, None)
            .unwrap();
        let result = json!({"output":"already completed"});
        store
            .append_content(
                &session,
                "tool.result",
                &json!({
                    "turn_id":turn.turn_id,"tool_call_id":call.call_id,"result":result
                }),
            )
            .unwrap();
        if next_exchange {
            store
                .append_content(
                    &session,
                    "provider.exchange.started",
                    &json!({
                        "turn_id":turn.turn_id,"exchange_id":"subsequent","iteration":2,
                        "provider":"deepseek","model_id":turn.model,"wire_model":turn.model
                    }),
                )
                .unwrap();
        }
        recover(&agent, &turn).await;
        let trace = store.session_conversation_turns(&session).unwrap();
        assert_eq!(
            trace[0].state,
            if next_exchange {
                "interrupted"
            } else {
                "completed"
            }
        );
        assert_eq!(trace[0].tool_uses[0].result, Some(result));
        assert_eq!(store.provider_exchanges(&session).unwrap().len(), 2);
        if next_exchange {
            assert_eq!(
                store
                    .provider_exchange(&session, "subsequent")
                    .unwrap()
                    .unwrap()
                    .state,
                "failed"
            );
        }
        server.abort();
    }
}
