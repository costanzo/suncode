use super::*;
use futures_util::{stream::FusedStream, StreamExt};
use std::collections::BTreeMap;
use std::sync::OnceLock;
use suncode_core::{AgentEvent, EventPayload, TurnStatePayload};
use suncode_data::Message;

static ENVIRONMENT: OnceLock<tokio::sync::Mutex<()>> = OnceLock::new();

fn test_sdk(directory: &std::path::Path) -> AgentSdk {
    let state = test_state(directory);
    AgentSdk::from_async_for_test(AsyncAgentSdk {
        _lock: None,
        data_dir: directory.to_path_buf(),
        state,
        remote: None,
    })
}

fn test_state(directory: &std::path::Path) -> AgentState {
    let store = Store::open_memory().unwrap();
    let verify_https_certificates = Arc::new(AtomicBool::new(true));
    let proxy_configuration = Arc::new(RwLock::new(HttpProxyConfiguration::default()));
    let operations = Arc::new(
        suncode_tool::Operations::new_with_https_certificate_verification(
            directory.join("operations"),
            verify_https_certificates.clone(),
        )
        .unwrap(),
    );
    store
        .set_llm_provider_api_key("deepseek", "test-key")
        .unwrap();
    let events = SessionEventHub::new(16);
    let providers = Arc::new(
        registry_from_store(
            &store,
            Arc::new(ApiKeyResolver {
                store: store.clone(),
            }),
            verify_https_certificates.clone(),
            Arc::new(AtomicBool::new(true)),
            Arc::new(RwLock::new(None)),
            proxy_configuration.clone(),
        )
        .unwrap(),
    );
    let agent = AgentRuntime::new(
        store.clone(),
        providers.clone(),
        operations.clone(),
        events.clone(),
        false,
    );
    let attention_events = agent.attention_event_hub();
    AgentState {
        store,
        data_dir: directory.to_path_buf(),
        user_id: "default".into(),
        operations,
        active_project: Arc::new(Mutex::new(None)),
        events,
        attention_events,
        verify_https_certificates,
        use_system_certificates: Arc::new(AtomicBool::new(true)),
        certificate_path: Arc::new(RwLock::new(None)),
        proxy_configuration,
        agent,
        providers,
        host_capabilities: SdkHostCapabilities::default(),
        log_console_output: SdkLogConsoleOutput::None,
    }
}

#[test]
fn pending_approval_is_exposed_by_validated_session() {
    let directory = tempfile::tempdir().unwrap();
    let state = test_state(directory.path());
    let store = state.store.clone();
    let sdk = AsyncAgentSdk {
        _lock: None,
        data_dir: directory.path().to_path_buf(),
        state,
        remote: None,
    };
    let project = store
        .project_for_user(
            "default",
            directory.path().to_str().unwrap(),
            "Approval project",
        )
        .unwrap();
    let session = store
        .create_session(&project.project_id, Some("Approval session"), None)
        .unwrap();
    let turn = store
        .begin_turn(
            &session.session_id,
            "approval-turn",
            "write",
            "deepseek-v4-flash",
        )
        .unwrap();
    let approval = store
        .create_approval(suncode_data::ApprovalInput {
            project_id: Some(&project.project_id),
            session_id: &session.session_id,
            turn_id: &turn.turn_id,
            tool_call_id: "tool-1",
            operation: "write",
            arguments: &serde_json::json!({"path":"README.md"}),
            snapshot: &serde_json::json!({}),
        })
        .unwrap();

    let pending = sdk.pending_approval(&session.session_id).unwrap().unwrap();
    assert_eq!(pending.approval_id, approval.approval_id);
    assert_eq!(pending.operation, "write");
    assert!(sdk.pending_approval("missing-session").is_err());
}

#[test]
fn skill_catalog_is_exposed_through_the_typed_sdk() {
    let directory = tempfile::tempdir().unwrap();
    let skill_dir = directory.path().join(".suncode/skills/release");
    std::fs::create_dir_all(&skill_dir).unwrap();
    std::fs::write(
        skill_dir.join("SKILL.md"),
        "---\nname: release\ndescription: release workflow\n---\nRun the release checks.",
    )
    .unwrap();
    let sdk = test_sdk(directory.path());
    let project = sdk
        .state
        .store
        .project_for_user("default", directory.path().to_str().unwrap(), "Skills")
        .unwrap();
    let listed = sdk.list_skills(&project.project_id).unwrap();
    assert_eq!(listed.skills[0].name, "release");
    let loaded = sdk.load_skill(&project.project_id, "release").unwrap();
    assert_eq!(loaded.content, "Run the release checks.");
}

#[tokio::test(flavor = "current_thread")]
async fn async_sdk_opens_and_shuts_down_inside_an_existing_tokio_runtime() {
    let _guard = ENVIRONMENT
        .get_or_init(|| tokio::sync::Mutex::new(()))
        .lock()
        .await;
    let directory = tempfile::tempdir().unwrap();
    std::env::set_var("SUNCODE_DATA_DIRECTORY", directory.path().join("data"));
    std::env::remove_var("SUNCODE_DATABASE_PATH");
    std::env::set_var("SUNCODE_NON_INTERACTIVE", "false");

    let sdk = AsyncAgentSdk::open_default("async-test-user")
        .await
        .unwrap();

    assert!(sdk.health().unwrap().ok);
    assert!(!sdk.list_models().unwrap().models.is_empty());
    let browser = sdk.browser_runtime_info(None).await.unwrap();
    assert!(!browser.enabled);
    sdk.shutdown().await.unwrap();

    let reopened = AsyncAgentSdk::open_default("async-test-user")
        .await
        .unwrap();
    reopened.shutdown().await.unwrap();

    std::env::remove_var("SUNCODE_DATA_DIRECTORY");
    std::env::remove_var("SUNCODE_NON_INTERACTIVE");
}

#[tokio::test(flavor = "current_thread")]
async fn host_capability_ceiling_disables_browser_and_computer_without_mutating_settings() {
    let _guard = ENVIRONMENT
        .get_or_init(|| tokio::sync::Mutex::new(()))
        .lock()
        .await;
    let directory = tempfile::tempdir().unwrap();
    let data_directory = directory.path().join("data");
    std::env::set_var("SUNCODE_DATA_DIRECTORY", &data_directory);
    std::env::remove_var("SUNCODE_DATABASE_PATH");
    std::env::set_var("SUNCODE_NON_INTERACTIVE", "false");

    let config = Config::load().unwrap();
    let store = Store::open(&config.database_path).unwrap();
    store
        .set_setting(
            "global",
            "global",
            "browser_use_enabled",
            &Value::Bool(true),
        )
        .unwrap();
    store
        .set_setting(
            "global",
            "global",
            "computer_use_enabled",
            &Value::Bool(true),
        )
        .unwrap();
    drop(store);

    let sdk = AsyncAgentSdk::open_with_options(
        "capability-test-user",
        SdkOpenOptions {
            host_capabilities: SdkHostCapabilities {
                browser_use: false,
                computer_use: false,
                remote_control: true,
            },
            environment_source: suncode_config::EnvironmentSource::Process,
            log_console_output: SdkLogConsoleOutput::None,
        },
    )
    .await
    .unwrap();

    let browser = sdk.browser_runtime_info(None).await.unwrap();
    assert!(browser.enabled);
    assert_eq!(
        browser.installation_state,
        suncode_core::BrowserInstallationState::Unsupported
    );
    assert_eq!(
        browser.error.as_deref(),
        Some("Browser Use is unavailable in this host")
    );
    let computer = sdk.computer_runtime_info().unwrap();
    assert!(computer.enabled);
    assert!(!computer.backend_available);
    assert_eq!(computer.capture_permission, "unsupported");
    assert_eq!(computer.input_permission, "unsupported");
    assert_eq!(computer.control_owner, "user");
    assert!(!computer.accessibility_available);
    assert_eq!(computer.accessibility_permission, "unsupported");
    let json = serde_json::to_value(&computer).unwrap();
    assert_eq!(json["accessibilityAvailable"], false);
    assert_eq!(json["accessibilityPermission"], "unsupported");

    let browser_error = sdk.set_browser_use_enabled(false).await.unwrap_err();
    assert_eq!(browser_error.code, "browser_host_unavailable");
    let computer_error = sdk.set_computer_use_enabled(false).unwrap_err();
    assert_eq!(computer_error.code, "computer_host_unavailable");
    let settings = sdk.list_settings(None, None).unwrap().settings;
    assert_eq!(
        settings
            .iter()
            .find(|setting| setting.key == "browser_use_enabled")
            .map(|setting| &setting.value),
        Some(&Value::Bool(true))
    );
    assert_eq!(
        settings
            .iter()
            .find(|setting| setting.key == "computer_use_enabled")
            .map(|setting| &setting.value),
        Some(&Value::Bool(true))
    );

    sdk.shutdown().await.unwrap();
    std::env::remove_var("SUNCODE_DATA_DIRECTORY");
    std::env::remove_var("SUNCODE_NON_INTERACTIVE");
}

#[test]
fn proxy_configuration_is_atomic_live_and_redacted() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));

    let result = sdk
        .set_proxy_configuration(ProxyConfigurationRequest {
            mode: "custom".into(),
            url: "http://proxy.example.test:8080".into(),
            username: "developer".into(),
            password: Some("private-proxy-password".into()),
            clear_password: false,
            bypass: vec![".internal.example.test".into(), "10.0.0.0/8".into()],
        })
        .unwrap();
    assert_eq!(result.mode, "custom");
    assert!(result.password_configured);
    assert_eq!(
        sdk.state.proxy_configuration.read().unwrap().password,
        "private-proxy-password"
    );

    let settings = sdk.list_settings(None, None).unwrap().settings;
    assert!(settings
        .iter()
        .all(|setting| setting.key != "proxy_password"));
    assert_eq!(
        settings
            .iter()
            .find(|setting| setting.key == "proxy_password_configured")
            .map(|setting| setting.value.clone()),
        Some(json!(true))
    );
    assert_eq!(
        sdk.state
            .store
            .settings(None, None)
            .unwrap()
            .into_iter()
            .find(|setting| setting.key == "proxy_password")
            .unwrap()
            .value,
        json!("private-proxy-password")
    );

    let preserved = sdk
        .set_proxy_configuration(ProxyConfigurationRequest {
            mode: "system".into(),
            url: "http://proxy.example.test:8080".into(),
            username: "developer".into(),
            password: None,
            clear_password: false,
            bypass: Vec::new(),
        })
        .unwrap();
    assert!(preserved.password_configured);

    let cleared = sdk
        .set_proxy_configuration(ProxyConfigurationRequest {
            mode: "no_proxy".into(),
            url: String::new(),
            username: String::new(),
            password: None,
            clear_password: true,
            bypass: Vec::new(),
        })
        .unwrap();
    assert!(!cleared.password_configured);
}

#[test]
fn proxy_configuration_rejects_unsupported_or_unsafe_values() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    for request in [
        ProxyConfigurationRequest {
            mode: "custom".into(),
            url: "socks5://proxy.example.test:1080".into(),
            username: String::new(),
            password: None,
            clear_password: false,
            bypass: Vec::new(),
        },
        ProxyConfigurationRequest {
            mode: "custom".into(),
            url: "http://user:password@proxy.example.test:8080".into(),
            username: String::new(),
            password: None,
            clear_password: false,
            bypass: Vec::new(),
        },
        ProxyConfigurationRequest {
            mode: "custom".into(),
            url: "http://proxy.example.test:8080".into(),
            username: String::new(),
            password: None,
            clear_password: false,
            bypass: vec!["*.example.*".into()],
        },
    ] {
        assert!(sdk.set_proxy_configuration(request).is_err());
    }
}

#[test]
fn named_sdk_methods_serve_project_session_and_model_dtos() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    assert_eq!(AgentSdk::version().version, suncode_core::version());
    assert!(sdk.health().unwrap().ok);
    assert_eq!(sdk.list_credentials().unwrap().credentials.len(), 12);
    assert_eq!(sdk.list_models().unwrap().models.len(), 39);
    assert!(sdk.state.providers.route("grok-build-0.1").is_none());
    for id in ["grok-4.7", "grok-4.6", "grok-4.5", "grok-4.3"] {
        let route = sdk.state.providers.route(id).expect("seeded Grok route");
        assert_eq!(route.provider_id, "xai");
        assert_eq!(route.wire_model, id);
    }
    for (id, provider) in [
        ("qwen4-max", "qwen"),
        ("glm-5.3-flash", "zhipu"),
        ("gpt-6.2-astra", "openai"),
        ("gpt-6.2-sol", "openai"),
        ("gpt-6.1-terra", "openai"),
        ("gpt-6-luna", "openai"),
        ("kimi-k3.1-pro", "kimi"),
        ("kimi-k3.1-pro-highspeed", "kimi"),
        ("MiniMax-M4", "minimax"),
        ("MiniMax-M3.1-Flash", "minimax"),
        ("MiniMax-M3.1-Flash-Preview", "minimax"),
        ("MiniMax-M3", "minimax"),
        ("muse-wonder-1.0", "meta"),
        ("muse-spark-1.3", "meta"),
        ("muse-ember-1.0", "meta"),
        ("mimo-v2.6-pro", "mimo"),
        ("mimo-v2.6-flash", "mimo"),
        ("mimo-v2.6-pro-ultraspeed", "mimo"),
        ("hy4", "tencent"),
        ("hy4-flash", "tencent"),
        ("hy4-preview", "tencent"),
    ] {
        let route = sdk
            .state
            .providers
            .route(id)
            .expect("seeded provider route");
        assert_eq!(route.provider_id, provider);
        assert_eq!(route.wire_model, id);
    }
    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    let session = sdk
        .create_session(&project.project_id, Some("First"), Some("gpt-5.5"))
        .unwrap();
    assert_eq!(
        session.project_id.as_deref(),
        Some(project.project_id.as_str())
    );
    assert_eq!(session.model_id.as_deref(), Some("gpt-5.5"));
    let usage = sdk.session_usage(&session.session_id).unwrap();
    assert_eq!(usage.session_id, session.session_id);
    assert_eq!(usage.total_tokens, 0);
    sdk.state
        .store
        .append_content(
            &session.session_id,
            "turn.state",
            &json!({
                "turn_id":"turn-1",
                "state":"calling_model",
                "model_id":"gpt-5.5"
            }),
        )
        .unwrap();
    sdk.state
        .store
        .append_content(
            &session.session_id,
            "provider.exchange.started",
            &json!({
                "exchange_id":"exchange-1",
                "turn_id":"turn-1",
                "provider":"openai",
                "model_id":"gpt-5.5",
                "wire_model":"gpt-5.5",
                "iteration":1
            }),
        )
        .unwrap();
    let traces = sdk.list_provider_exchanges(&session.session_id).unwrap();
    assert_eq!(traces.exchanges.len(), 1);
    assert_eq!(traces.turns.len(), 1);
    assert_eq!(
        sdk.provider_exchange(&session.session_id, "exchange-1")
            .unwrap()
            .exchange
            .provider,
        "openai"
    );
    let details = sdk
        .provider_exchange(&session.session_id, "exchange-1")
        .unwrap();
    assert!(details.messages.is_empty());
    assert!(details.tool_uses.is_empty());
    assert_eq!(
        sdk.session_usage("missing-session").unwrap_err().code,
        "session_not_found"
    );
}

#[test]
fn built_in_agents_and_child_sessions_are_exposed_as_read_only_sdk_data() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let agents = sdk.list_agents().unwrap().agents;
    assert_eq!(agents.len(), 6);
    assert_eq!(agents[0].name, "architect-agent");
    assert_eq!(agents[5].name, "sre-agent");
    assert!(agents.iter().all(|agent| !agent.can_delegate));
    // Verify the desktop-facing DTO includes Office read tools for every specialist.
    let read = json!([
        "read",
        "glob",
        "grep",
        "document_inspect",
        "document_read",
        "document_search",
        "spreadsheet_read",
        "webfetch",
        "todowrite"
    ]);
    let implementation = json!([
        "read",
        "glob",
        "grep",
        "document_inspect",
        "document_read",
        "document_search",
        "spreadsheet_read",
        "write",
        "edit",
        "delete",
        "bash",
        "todowrite",
        "webfetch"
    ]);
    for agent in &agents {
        let value = serde_json::to_value(agent).unwrap();
        let (tools, limit) = match agent.name.as_str() {
            "architect-agent" | "ui-ux-agent" | "product-agent" => (&read, 32),
            _ => (&implementation, 64),
        };
        assert_eq!(value["allowedTools"], *tools, "{}", agent.name);
        assert_eq!(value["toolCallLimit"], limit, "{}", agent.name);
        assert_eq!(value["modelPolicy"], "Inherits parent session model");
        assert_eq!(value["mcpPolicy"], "Not allowed");
        assert_eq!(value["canDelegate"], false);
        assert_eq!(value["version"], 1);
    }

    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    let parent = sdk
        .create_session(&project.project_id, Some("Parent"), Some("gpt-5.5"))
        .unwrap();
    let child = sdk
        .state
        .store
        .create_child_session(
            &project.project_id,
            &parent.session_id,
            "builtin.qa.v1",
            1,
            "Verify the change",
            "gpt-5.5",
        )
        .unwrap();
    sdk.state
        .store
        .create_subagent_invocation(
            "sdk-invocation-1",
            &parent.session_id,
            "turn-1",
            "call-1",
            &child.session_id,
            "builtin.qa.v1",
            1,
            &json!({"text":"Verify the change"}),
            &json!(["read", "bash"]),
            "gpt-5.5",
        )
        .unwrap();

    let children = sdk.list_child_sessions(&parent.session_id).unwrap();
    assert_eq!(children.sessions.len(), 1);
    assert_eq!(children.sessions[0].session_id, child.session_id);
    assert_eq!(children.invocations.len(), 1);
    assert_eq!(children.invocations[0].agent_id, "builtin.qa.v1");
    assert!(sdk.rename_session(&child.session_id, "Renamed").is_err());
    assert!(sdk.archive_session(&child.session_id).is_err());
    assert!(sdk.set_session_pinned(&child.session_id, true).is_err());
}

#[test]
fn archive_restore_and_permanent_delete_enforce_session_lifecycle() {
    let directory = tempfile::tempdir().unwrap();
    let project_root = directory.path().join("archive-project");
    std::fs::create_dir_all(&project_root).unwrap();
    let sdk = test_sdk(directory.path());
    let project = sdk
        .open_project(project_root.to_str().unwrap(), None)
        .unwrap();
    let session = sdk
        .create_session(
            &project.project_id,
            Some("Archive me"),
            Some("deepseek-v4-flash"),
        )
        .unwrap();

    let _running = sdk
        .state
        .store
        .begin_turn(
            &session.session_id,
            "running-key",
            "run",
            "deepseek-v4-flash",
        )
        .unwrap();
    assert_eq!(
        sdk.archive_session(&session.session_id).unwrap_err().code,
        "conflict"
    );
    sdk.state
        .store
        .fail_turn(&session.session_id, "running-key", &json!({"code":"test"}))
        .unwrap();

    let child = sdk
        .state
        .store
        .create_child_session(
            &project.project_id,
            &session.session_id,
            "builtin.qa.v1",
            1,
            "Child",
            "deepseek-v4-flash",
        )
        .unwrap();
    let _child_turn = sdk
        .state
        .store
        .begin_turn(&child.session_id, "child-key", "run", "deepseek-v4-flash")
        .unwrap();
    assert_eq!(
        sdk.archive_session(&session.session_id).unwrap_err().code,
        "conflict"
    );
    sdk.state
        .store
        .fail_turn(&child.session_id, "child-key", &json!({"code":"test"}))
        .unwrap();
    assert_eq!(
        sdk.state
            .store
            .session_ui_state(&session.session_id)
            .unwrap(),
        "failed"
    );
    assert_eq!(
        sdk.state.store.session_ui_state(&child.session_id).unwrap(),
        "failed"
    );

    let archived = sdk.archive_session(&session.session_id).unwrap();
    assert_eq!(archived.status, "archived");
    assert_eq!(
        sdk.rename_session(&session.session_id, "Renamed")
            .unwrap_err()
            .code,
        "archived_session_read_only"
    );
    assert_eq!(
        sdk.submit_turn(
            &session.session_id,
            "cannot edit",
            "archived-key",
            Some("deepseek-v4-flash"),
            None,
        )
        .unwrap_err()
        .code,
        "archived_session_read_only"
    );

    let restored = sdk.reopen_session(&session.session_id).unwrap();
    assert_eq!(restored.status, "active");
    assert_eq!(
        sdk.rename_session(&session.session_id, "Editable again")
            .unwrap()
            .title
            .as_deref(),
        Some("Editable again")
    );

    let source_path = project_root.join("source.png");
    std::fs::write(&source_path, b"source").unwrap();
    let image = sdk
        .add_session_image(
            &session.session_id,
            &json!({
                "displayName":"source.png",
                "sourceKind":"file",
                "originalPath":source_path.to_str().unwrap(),
                "extension":"png",
                "bytesBase64":STANDARD.encode(b"managed"),
                "thumbnailBase64":STANDARD.encode(b"thumb")
            }),
        )
        .unwrap();
    let managed_path = std::path::PathBuf::from(&image.storage_path);
    assert!(managed_path.is_file());

    sdk.archive_session(&session.session_id).unwrap();
    let deleted = sdk.delete_session(&session.session_id).unwrap();
    assert_eq!(deleted["deleted"], true);
    assert!(sdk
        .state
        .store
        .session_by_id(&session.session_id)
        .unwrap()
        .is_none());
    assert!(sdk
        .state
        .store
        .session_by_id(&child.session_id)
        .unwrap()
        .is_none());
    assert!(!managed_path.exists());
    assert!(source_path.exists());
}

#[test]
fn project_listing_and_selection_are_user_scoped() {
    let directory = tempfile::tempdir().unwrap();
    let mut sdk_a = AgentSdk::from_state_for_test(test_state(directory.path()));
    sdk_a.state.user_id = "user-a".into();
    let project = sdk_a
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    assert_eq!(project.user_id, "user-a");

    let mut state_b = test_state(directory.path());
    state_b.store = sdk_a.state.store.clone();
    state_b.user_id = "user-b".into();
    let sdk_b = AgentSdk::from_state_for_test(state_b);
    assert!(sdk_b.list_projects().unwrap().projects.is_empty());
    assert_eq!(
        sdk_b.select_project(&project.project_id).unwrap_err().code,
        "project_not_found"
    );
}

#[test]
fn mcp_sdk_redacts_secrets_and_enforces_idempotency_and_revisions() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let create = McpServerWriteRequest {
        display_name: "Local MCP".into(),
        transport: McpTransportRequest::Stdio {
            command: "mcp-test".into(),
            arguments: vec!["--stdio".into()],
            working_directory: suncode_data::McpWorkingDirectory::Project,
            environment: Some(McpSecretChanges {
                set: BTreeMap::from([
                    ("KEEP".into(), "preserved".into()),
                    ("TOKEN".into(), "private-value".into()),
                ]),
                remove: Vec::new(),
            }),
            startup_timeout_seconds: 15,
            request_timeout_seconds: 60,
        },
        enabled: false,
        sort_order: 0,
    };

    let created = sdk
        .create_mcp_server(None, "stable-create-key", create.clone())
        .unwrap();
    assert_eq!(
        created.runtime_status,
        suncode_core::agent::McpRuntimeState::Disabled
    );
    assert_eq!(created.environment_keys, ["KEEP", "TOKEN"]);
    let serialized = serde_json::to_string(&created).unwrap();
    assert!(!serialized.contains("private-value"));
    assert_eq!(
        sdk.create_mcp_server(None, "stable-create-key", create)
            .unwrap()
            .mcp_server_id,
        created.mcp_server_id
    );

    let update = McpServerWriteRequest {
        display_name: "Local MCP".into(),
        transport: McpTransportRequest::Stdio {
            command: "mcp-test".into(),
            arguments: vec!["--stdio".into()],
            working_directory: suncode_data::McpWorkingDirectory::Project,
            environment: Some(McpSecretChanges {
                set: BTreeMap::from([("NEW".into(), "replacement".into())]),
                remove: vec!["TOKEN".into()],
            }),
            startup_timeout_seconds: 15,
            request_timeout_seconds: 60,
        },
        enabled: false,
        sort_order: 0,
    };
    let updated = sdk
        .update_mcp_server(
            None,
            &created.mcp_server_id,
            created.revision,
            "stable-update-key",
            update.clone(),
        )
        .unwrap();
    assert_eq!(updated.environment_keys, ["KEEP", "NEW"]);
    let stored = sdk
        .state
        .store
        .mcp_server_by_id(&created.mcp_server_id)
        .unwrap()
        .unwrap();
    let suncode_data::McpTransportConfig::Stdio { environment, .. } = stored.transport else {
        panic!("expected stdio transport");
    };
    assert_eq!(
        environment.get("KEEP").map(String::as_str),
        Some("preserved")
    );
    assert_eq!(
        environment.get("NEW").map(String::as_str),
        Some("replacement")
    );
    assert!(!environment.contains_key("TOKEN"));
    assert_eq!(
        sdk.update_mcp_server(
            None,
            &created.mcp_server_id,
            created.revision,
            "replayed-update-key",
            update.clone(),
        )
        .unwrap()
        .revision,
        updated.revision
    );
    let mut stale_update = update;
    stale_update.display_name = "Conflicting change".into();
    assert_eq!(
        sdk.update_mcp_server(
            None,
            &created.mcp_server_id,
            created.revision,
            "stale-update-key",
            stale_update,
        )
        .unwrap_err()
        .code,
        "mcp_server_revision_conflict"
    );

    let enabled = sdk
        .set_mcp_server_enabled(
            None,
            &created.mcp_server_id,
            updated.revision,
            "enable-key",
            true,
        )
        .unwrap();
    assert_eq!(
        enabled.runtime_status,
        suncode_core::agent::McpRuntimeState::NotStarted
    );
}

#[test]
fn project_jdtls_sdk_redacts_environment_and_enforces_revisions() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let catalog = sdk.list_language_servers(None).unwrap();
    assert_eq!(catalog.servers.len(), 5);
    assert_eq!(catalog.servers[0].kind, "jdtls");
    assert_eq!(catalog.servers[1].kind, "vtsls");
    assert_eq!(catalog.servers[2].kind, "basedpyright");
    assert_eq!(catalog.servers[3].kind, "rust-analyzer");
    assert_eq!(catalog.servers[4].kind, "roslyn-language-server");
    assert!(!catalog.servers[0].project_configurable);
    assert_eq!(
        catalog.servers[0].runtime_status,
        suncode_core::LanguageServerRuntimeState::NotStarted
    );
    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    let create = JdtlsLanguageServerWriteRequest {
        executable: "jdtls".into(),
        java_home: Some("/test/jdk".into()),
        data_path_mode: "managed".into(),
        data_path: None,
        root_markers: vec!["pom.xml".into()],
        environment: Some(LanguageServerEnvironmentChanges {
            set: BTreeMap::from([
                ("KEEP".into(), "preserved".into()),
                ("TOKEN".into(), "private-value".into()),
            ]),
            remove: Vec::new(),
        }),
        startup_timeout_seconds: 30,
        request_timeout_seconds: 30,
        enabled: false,
    };
    let created = sdk
        .configure_jdtls_language_server(&project.project_id, 0, "lsp-create", create)
        .unwrap();
    assert_eq!(
        created.runtime_status,
        suncode_core::LanguageServerRuntimeState::Disabled
    );
    assert_eq!(created.environment_keys, ["JAVA_HOME", "KEEP", "TOKEN"]);
    assert!(!serde_json::to_string(&created)
        .unwrap()
        .contains("private-value"));
    assert_eq!(created.language_server_id, "jdtls");
    assert_eq!(created.kind, "jdtls");
    assert!(created.data_path.contains(&project.project_id));
    let second_root = directory.path().join("second-project");
    std::fs::create_dir_all(&second_root).unwrap();
    let second_project = sdk
        .open_project(second_root.to_str().unwrap(), None)
        .unwrap();
    let second = sdk
        .list_language_servers(Some(&second_project.project_id))
        .unwrap()
        .servers
        .into_iter()
        .next()
        .unwrap();
    assert_eq!(second.revision, 0);
    assert!(!second.enabled);
    assert_ne!(created.data_path, second.data_path);

    let update = JdtlsLanguageServerWriteRequest {
        executable: "jdtls".into(),
        java_home: Some("/test/jdk".into()),
        data_path_mode: "managed".into(),
        data_path: None,
        root_markers: vec!["pom.xml".into()],
        environment: Some(LanguageServerEnvironmentChanges {
            set: BTreeMap::from([("NEW".into(), "replacement".into())]),
            remove: vec!["TOKEN".into()],
        }),
        startup_timeout_seconds: 45,
        request_timeout_seconds: 40,
        enabled: false,
    };
    let updated = sdk
        .configure_jdtls_language_server(
            &project.project_id,
            created.revision,
            "lsp-update",
            update,
        )
        .unwrap();
    assert_eq!(updated.environment_keys, ["JAVA_HOME", "KEEP", "NEW"]);
    let stored = sdk
        .state
        .store
        .language_server_for_project(&project.project_id, "jdtls")
        .unwrap()
        .unwrap();
    assert_eq!(stored.config.environment["KEEP"], "preserved");
    assert_eq!(stored.config.environment["NEW"], "replacement");
    assert!(!stored.config.environment.contains_key("TOKEN"));
    assert_eq!(
        sdk.set_language_server_enabled(
            Some(&project.project_id),
            "jdtls",
            created.revision,
            "stale-enable",
            true,
        )
        .unwrap_err()
        .code,
        "language_server_revision_conflict"
    );
}

#[cfg(unix)]
#[test]
fn project_vtsls_sdk_maps_settings_redacts_environment_and_isolates_projects() {
    use std::os::unix::fs::PermissionsExt;

    let directory = tempfile::tempdir().unwrap();
    let node = directory.path().join("node");
    std::fs::write(
        &node,
        "#!/bin/sh\nif [ \"$1\" = \"--version\" ]; then echo v20.11.0; exit 0; fi\nexit 1\n",
    )
    .unwrap();
    let mut permissions = std::fs::metadata(&node).unwrap().permissions();
    permissions.set_mode(0o755);
    std::fs::set_permissions(&node, permissions).unwrap();
    let sdk_path = directory.path().join("typescript/lib");
    std::fs::create_dir_all(&sdk_path).unwrap();
    std::fs::write(sdk_path.join("tsserverlibrary.js"), "").unwrap();

    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    let created = sdk
        .configure_vtsls_language_server(
            &project.project_id,
            0,
            "vtsls-create",
            VtslsLanguageServerWriteRequest {
                executable: "missing-vtsls".into(),
                node_path: node.to_string_lossy().into_owned(),
                typescript_sdk_mode: "custom".into(),
                typescript_sdk_path: Some(sdk_path.to_string_lossy().into_owned()),
                root_markers: vec!["package.json".into()],
                max_ts_server_memory: 4096,
                environment: Some(LanguageServerEnvironmentChanges {
                    set: BTreeMap::from([("TOKEN".into(), "private-value".into())]),
                    remove: Vec::new(),
                }),
                startup_timeout_seconds: 30,
                request_timeout_seconds: 30,
                enabled: false,
            },
        )
        .unwrap();

    assert_eq!(created.kind, "vtsls");
    assert_eq!(created.environment_keys, ["TOKEN"]);
    assert!(!serde_json::to_string(&created)
        .unwrap()
        .contains("private-value"));
    let vtsls = created.vtsls.as_ref().unwrap();
    assert_eq!(vtsls.typescript_sdk_mode, "custom");
    assert_eq!(vtsls.max_ts_server_memory, 4096);
    let stored = sdk
        .state
        .store
        .language_server_for_project(&project.project_id, "vtsls")
        .unwrap()
        .unwrap();
    assert_eq!(stored.config.command, node.to_string_lossy());
    assert_eq!(stored.config.arguments[1], "--stdio");
    assert_eq!(
        stored.config.configuration["vtsls"]["typescript"]["globalTsdk"],
        sdk_path.to_string_lossy().as_ref()
    );
    assert_eq!(
        stored.config.configuration["typescript"]["tsserver"]["maxTsServerMemory"],
        4096
    );

    let second_root = directory.path().join("second-project");
    std::fs::create_dir_all(&second_root).unwrap();
    let second_project = sdk
        .open_project(second_root.to_str().unwrap(), None)
        .unwrap();
    let second = sdk
        .list_language_servers(Some(&second_project.project_id))
        .unwrap()
        .servers
        .into_iter()
        .find(|server| server.kind == "vtsls")
        .unwrap();
    assert_eq!(second.revision, 0);
    assert!(!second.enabled);
}

#[test]
fn project_basedpyright_sdk_maps_settings_redacts_environment_and_isolates_projects() {
    let directory = tempfile::tempdir().unwrap();
    let python = directory.path().join(".venv/bin/python");
    let config = directory.path().join("backend/pyproject.toml");
    std::fs::create_dir_all(python.parent().unwrap()).unwrap();
    std::fs::create_dir_all(config.parent().unwrap()).unwrap();
    std::fs::write(&python, "").unwrap();
    std::fs::write(&config, "").unwrap();

    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    let created = sdk
        .configure_basedpyright_language_server(
            &project.project_id,
            0,
            "basedpyright-create",
            BasedpyrightLanguageServerWriteRequest {
                executable: "missing-basedpyright-langserver".into(),
                python_path: Some(python.to_string_lossy().into_owned()),
                root_markers: vec!["pyproject.toml".into()],
                diagnostic_mode: "workspace".into(),
                type_checking_mode: "strict".into(),
                config_path_mode: "custom".into(),
                config_path: Some(config.to_string_lossy().into_owned()),
                environment: Some(LanguageServerEnvironmentChanges {
                    set: BTreeMap::from([("TOKEN".into(), "private-value".into())]),
                    remove: Vec::new(),
                }),
                startup_timeout_seconds: 60,
                request_timeout_seconds: 30,
                enabled: false,
            },
        )
        .unwrap();

    assert_eq!(created.kind, "basedpyright");
    assert_eq!(created.environment_keys, ["TOKEN"]);
    assert!(!serde_json::to_string(&created)
        .unwrap()
        .contains("private-value"));
    let basedpyright = created.basedpyright.as_ref().unwrap();
    assert_eq!(basedpyright.diagnostic_mode, "workspace");
    assert_eq!(basedpyright.type_checking_mode, "strict");
    assert_eq!(basedpyright.config_path_mode, "custom");
    let stored = sdk
        .state
        .store
        .language_server_for_project(&project.project_id, "basedpyright")
        .unwrap()
        .unwrap();
    assert_eq!(stored.config.arguments, ["--stdio"]);
    assert_eq!(
        stored.config.configuration["python"]["pythonPath"],
        python.to_string_lossy().as_ref()
    );
    assert_eq!(
        stored.config.configuration["basedpyright"]["analysis"]["diagnosticMode"],
        "workspace"
    );
    assert_eq!(
        stored.config.configuration["basedpyright"]["analysis"]["typeCheckingMode"],
        "strict"
    );
    assert_eq!(
        stored.config.configuration["basedpyright"]["analysis"]["configFilePath"],
        config.to_string_lossy().as_ref()
    );

    let second_root = directory.path().join("second-project");
    std::fs::create_dir_all(&second_root).unwrap();
    let second_project = sdk
        .open_project(second_root.to_str().unwrap(), None)
        .unwrap();
    let second = sdk
        .list_language_servers(Some(&second_project.project_id))
        .unwrap()
        .servers
        .into_iter()
        .find(|server| server.kind == "basedpyright")
        .unwrap();
    assert_eq!(second.revision, 0);
    assert!(!second.enabled);
}

#[test]
fn project_rust_analyzer_sdk_maps_settings_redacts_environment_and_isolates_projects() {
    let directory = tempfile::tempdir().unwrap();
    std::fs::write(directory.path().join("Cargo.toml"), "[workspace]\n").unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    let created = sdk
        .configure_rust_analyzer_language_server(
            &project.project_id,
            0,
            "rust-analyzer-create",
            RustAnalyzerLanguageServerWriteRequest {
                executable: "missing-rust-analyzer".into(),
                root_markers: vec!["Cargo.toml".into()],
                feature_mode: "custom".into(),
                features: vec!["serde".into(), "tokio".into()],
                all_targets: false,
                build_scripts: true,
                proc_macros: true,
                check_on_save: true,
                check_command: "clippy".into(),
                target_mode: "custom".into(),
                target: Some("wasm32-unknown-unknown".into()),
                environment: Some(LanguageServerEnvironmentChanges {
                    set: BTreeMap::from([("RUST_LOG".into(), "private-value".into())]),
                    remove: Vec::new(),
                }),
                startup_timeout_seconds: 120,
                request_timeout_seconds: 30,
                enabled: false,
            },
        )
        .unwrap();

    assert_eq!(created.kind, "rust-analyzer");
    assert_eq!(created.environment_keys, ["RUST_LOG"]);
    assert!(!serde_json::to_string(&created)
        .unwrap()
        .contains("private-value"));
    let rust_analyzer = created.rust_analyzer.as_ref().unwrap();
    assert_eq!(rust_analyzer.feature_mode, "custom");
    assert_eq!(rust_analyzer.features, ["serde", "tokio"]);
    assert!(!rust_analyzer.all_targets);
    assert_eq!(rust_analyzer.check_command, "clippy");
    assert_eq!(
        rust_analyzer.target.as_deref(),
        Some("wasm32-unknown-unknown")
    );
    let stored = sdk
        .state
        .store
        .language_server_for_project(&project.project_id, "rust-analyzer")
        .unwrap()
        .unwrap();
    assert_eq!(stored.config.version, 5);
    assert!(stored.config.arguments.is_empty());
    assert_eq!(stored.config.language_ids, ["rust"]);
    assert_eq!(
        stored.config.configuration["rust-analyzer"]["cargo"]["features"],
        json!(["serde", "tokio"])
    );
    assert_eq!(
        stored.config.configuration["rust-analyzer"]["cargo"]["allTargets"],
        false
    );
    assert_eq!(
        stored.config.configuration["rust-analyzer"]["check"]["command"],
        "clippy"
    );
    assert_eq!(
        stored.config.configuration["rust-analyzer"]["cargo"]["target"],
        "wasm32-unknown-unknown"
    );

    let second_root = directory.path().join("second-project");
    std::fs::create_dir_all(&second_root).unwrap();
    let second_project = sdk
        .open_project(second_root.to_str().unwrap(), None)
        .unwrap();
    let second = sdk
        .list_language_servers(Some(&second_project.project_id))
        .unwrap()
        .servers
        .into_iter()
        .find(|server| server.kind == "rust-analyzer")
        .unwrap();
    assert_eq!(second.revision, 0);
    assert!(!second.enabled);
}

#[test]
fn project_roslyn_sdk_maps_settings_redacts_environment_and_isolates_projects() {
    let directory = tempfile::tempdir().unwrap();
    std::fs::create_dir_all(directory.path().join("src/App")).unwrap();
    std::fs::write(directory.path().join("src/App/App.csproj"), "<Project />").unwrap();
    std::fs::write(directory.path().join("src/SunCode.slnx"), "<Solution />").unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    let created = sdk
        .configure_roslyn_language_server(
            &project.project_id,
            0,
            "roslyn-create",
            RoslynLanguageServerWriteRequest {
                executable: "missing-roslyn-language-server".into(),
                root_markers: vec!["*.csproj".into(), "*.slnx".into()],
                project_load_mode: "custom".into(),
                max_projects: 750,
                solution_mode: "custom".into(),
                solution_path: Some("src/SunCode.slnx".into()),
                automatic_restore: false,
                source_generator_mode: "automatic".into(),
                compiler_diagnostic_scope: "fullSolution".into(),
                analyzer_diagnostic_scope: "none".into(),
                environment: Some(LanguageServerEnvironmentChanges {
                    set: BTreeMap::from([("NUGET_TOKEN".into(), "private-value".into())]),
                    remove: Vec::new(),
                }),
                startup_timeout_seconds: 120,
                request_timeout_seconds: 45,
                enabled: false,
            },
        )
        .unwrap();

    assert_eq!(created.kind, "roslyn-language-server");
    assert_eq!(
        created.matched_root_marker.as_deref(),
        Some("src/App/App.csproj")
    );
    assert_eq!(created.environment_keys, ["NUGET_TOKEN"]);
    assert!(!serde_json::to_string(&created)
        .unwrap()
        .contains("private-value"));
    let roslyn = created.roslyn.as_ref().unwrap();
    assert_eq!(roslyn.project_load_mode, "custom");
    assert_eq!(roslyn.max_projects, 750);
    assert_eq!(roslyn.solution_path.as_deref(), Some("src/SunCode.slnx"));
    assert!(!roslyn.automatic_restore);
    assert_eq!(roslyn.source_generator_mode, "automatic");
    assert_eq!(roslyn.compiler_diagnostic_scope, "fullSolution");
    assert_eq!(roslyn.analyzer_diagnostic_scope, "none");

    let stored = sdk
        .state
        .store
        .language_server_for_project(&project.project_id, "roslyn-language-server")
        .unwrap()
        .unwrap();
    assert_eq!(stored.config.version, 6);
    assert_eq!(stored.config.language_ids, ["csharp"]);
    assert_eq!(stored.config.arguments[0], "--stdio");
    assert!(stored
        .config
        .arguments
        .windows(2)
        .any(|values| values == ["--telemetryLevel", "off"]));
    assert!(stored
        .config
        .arguments
        .windows(2)
        .any(|values| values == ["--autoLoadProjects", "750"]));
    assert!(stored
        .config
        .arguments
        .windows(2)
        .any(|values| values == ["--sourceGeneratorExecutionPreference", "Automatic"]));
    assert_eq!(
        stored.config.configuration["dotnet"]["defaultSolution"],
        "src/SunCode.slnx"
    );
    assert_eq!(
        stored.config.configuration["dotnet"]["projects"]["enableAutomaticRestore"],
        false
    );
    assert_eq!(
        stored.config.configuration["dotnet"]["backgroundAnalysis"]["compilerDiagnosticsScope"],
        "fullSolution"
    );

    let second_root = directory.path().join("second-project");
    std::fs::create_dir_all(&second_root).unwrap();
    let second_project = sdk
        .open_project(second_root.to_str().unwrap(), None)
        .unwrap();
    let second = sdk
        .list_language_servers(Some(&second_project.project_id))
        .unwrap()
        .servers
        .into_iter()
        .find(|server| server.kind == "roslyn-language-server")
        .unwrap();
    assert_eq!(second.revision, 0);
    assert!(!second.enabled);
}

#[test]
fn project_roslyn_sdk_rejects_solution_outside_project() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    let error = sdk
        .configure_roslyn_language_server(
            &project.project_id,
            0,
            "roslyn-invalid-solution",
            RoslynLanguageServerWriteRequest {
                executable: "roslyn-language-server".into(),
                root_markers: vec!["*.csproj".into()],
                project_load_mode: "recommended".into(),
                max_projects: 500,
                solution_mode: "custom".into(),
                solution_path: Some("../outside.sln".into()),
                automatic_restore: true,
                source_generator_mode: "balanced".into(),
                compiler_diagnostic_scope: "openFiles".into(),
                analyzer_diagnostic_scope: "openFiles".into(),
                environment: None,
                startup_timeout_seconds: 120,
                request_timeout_seconds: 30,
                enabled: false,
            },
        )
        .unwrap_err();

    assert_eq!(error.code, "invalid_arguments");
}

#[test]
fn language_server_save_succeeds_when_project_runtime_fails_to_start() {
    let directory = tempfile::tempdir().unwrap();
    std::fs::write(directory.path().join("pom.xml"), "").unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    sdk.start_language_server_project(&project.project_id)
        .unwrap();

    let created = sdk
        .configure_jdtls_language_server(
            &project.project_id,
            0,
            "lsp-missing-executable",
            JdtlsLanguageServerWriteRequest {
                executable: "definitely-missing-suncode-language-server".into(),
                java_home: None,
                data_path_mode: "managed".into(),
                data_path: None,
                root_markers: Vec::new(),
                environment: None,
                startup_timeout_seconds: 1,
                request_timeout_seconds: 1,
                enabled: true,
            },
        )
        .unwrap();

    assert_eq!(
        created.runtime_status,
        suncode_core::LanguageServerRuntimeState::Failed
    );
    assert!(created.error.is_some());
    assert!(sdk
        .state
        .store
        .language_server_for_project(&project.project_id, "jdtls")
        .unwrap()
        .is_some());
}

#[test]
fn mcp_project_start_reports_initial_progress_without_waiting_for_connections() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    let create = McpServerWriteRequest {
        display_name: "Slow MCP".into(),
        transport: McpTransportRequest::Stdio {
            command: "missing-mcp-command".into(),
            arguments: Vec::new(),
            working_directory: suncode_data::McpWorkingDirectory::Project,
            environment: None,
            startup_timeout_seconds: 1,
            request_timeout_seconds: 1,
        },
        enabled: true,
        sort_order: 0,
    };
    sdk.create_mcp_server(None, "progress-create-enabled", create)
        .unwrap();
    let started = std::time::Instant::now();
    let progress = sdk.start_mcp_project(&project.project_id).unwrap();
    assert!(started.elapsed() < std::time::Duration::from_millis(500));
    assert_eq!(progress.total, 1);
    assert!(progress.loading || progress.failed == 1);
}

#[test]
fn mcp_write_requests_accept_csharp_camel_case_transport_fields() {
    let stdio: McpServerWriteRequest = serde_json::from_value(json!({
        "displayName": "Local MCP",
        "transport": {
            "kind": "stdio",
            "command": "uvx",
            "arguments": ["mcp-server"],
            "workingDirectory": "project",
            "environment": {
                "set": {"TOKEN": "secret"},
                "remove": []
            },
            "startupTimeoutSeconds": 30,
            "requestTimeoutSeconds": 60
        },
        "enabled": true,
        "sortOrder": 0
    }))
    .unwrap();
    let McpTransportRequest::Stdio {
        working_directory,
        startup_timeout_seconds,
        request_timeout_seconds,
        ..
    } = stdio.transport
    else {
        panic!("expected stdio transport");
    };
    assert_eq!(
        working_directory,
        suncode_data::McpWorkingDirectory::Project
    );
    assert_eq!(startup_timeout_seconds, 30);
    assert_eq!(request_timeout_seconds, 60);

    let http: McpServerWriteRequest = serde_json::from_value(json!({
        "displayName": "Remote MCP",
        "transport": {
            "kind": "streamable_http",
            "url": "https://mcp.example.com/v1",
            "headers": {
                "set": {"Authorization": "Bearer secret"},
                "remove": []
            },
            "startupTimeoutSeconds": 15,
            "requestTimeoutSeconds": 90
        }
    }))
    .unwrap();
    let McpTransportRequest::StreamableHttp {
        startup_timeout_seconds,
        request_timeout_seconds,
        ..
    } = http.transport
    else {
        panic!("expected Streamable HTTP transport");
    };
    assert_eq!(startup_timeout_seconds, 15);
    assert_eq!(request_timeout_seconds, 90);
}

#[test]
fn project_default_model_is_used_when_session_model_is_omitted() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let project = sdk
        .open_project(directory.path().to_str().unwrap(), None)
        .unwrap();
    sdk.set_setting(
        "project",
        Some(&project.project_id),
        None,
        "default_model",
        &json!("gpt-5.5"),
    )
    .unwrap();

    let session = sdk.create_session(&project.project_id, None, None).unwrap();
    assert_eq!(session.model_id.as_deref(), Some("gpt-5.5"));
    sdk.set_setting(
        "session",
        None,
        Some(&session.session_id),
        "full_control",
        &json!(true),
    )
    .unwrap();
    let setting = sdk
        .list_settings(Some(&project.project_id), Some(&session.session_id))
        .unwrap()
        .settings
        .into_iter()
        .find(|setting| setting.key == "full_control")
        .unwrap();
    assert_eq!(setting.value, json!(true));
    assert_eq!(setting.scope, "session");
}

#[test]
fn project_dependencies_are_registered_and_browsed_on_demand() {
    let directory = tempfile::tempdir().unwrap();
    let project_root = directory.path().join("project");
    let dependency_root = directory.path().join("dependency");
    std::fs::create_dir_all(project_root.join("src")).unwrap();
    std::fs::create_dir_all(dependency_root.join("lib")).unwrap();
    std::fs::create_dir_all(dependency_root.join("nested")).unwrap();
    std::fs::write(project_root.join("src/main.rs"), "fn main() {}\n").unwrap();
    std::fs::write(dependency_root.join("lib/code.rs"), "pub fn shared() {}\n").unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let project = sdk
        .open_project(project_root.to_str().unwrap(), None)
        .unwrap();
    let dependency = sdk
        .add_project_dependency(&project.project_id, dependency_root.to_str().unwrap())
        .unwrap();
    assert_eq!(
        sdk.list_project_dependencies(&project.project_id)
            .unwrap()
            .dependencies
            .len(),
        1
    );
    let root = sdk
        .list_project_directory(&project.project_id, Some(&dependency.dependency_id), ".")
        .unwrap();
    assert_eq!(root["entries"][0]["name"], "lib");
    let nested = sdk
        .list_project_directory(&project.project_id, Some(&dependency.dependency_id), "lib")
        .unwrap();
    assert_eq!(nested["entries"][0]["name"], "code.rs");
    let project_file = sdk
        .read_project_file(&project.project_id, None, "src/main.rs")
        .unwrap();
    assert_eq!(project_file.content, "fn main() {}\n");
    assert_eq!(project_file.path, "src/main.rs");
    assert_eq!(project_file.dependency_id, None);
    let dependency_file = sdk
        .read_project_file(
            &project.project_id,
            Some(&dependency.dependency_id),
            "lib/code.rs",
        )
        .unwrap();
    assert_eq!(dependency_file.content, "pub fn shared() {}\n");
    assert_eq!(
        dependency_file.dependency_id.as_deref(),
        Some(dependency.dependency_id.as_str())
    );
    assert!(sdk
        .read_project_file(&project.project_id, None, "../dependency/lib/code.rs")
        .is_err());
    assert!(sdk
        .add_project_dependency(&project.project_id, project_root.to_str().unwrap())
        .is_err());
    assert!(sdk
        .add_project_dependency(
            &project.project_id,
            dependency_root.join("nested").to_str().unwrap()
        )
        .is_err());
    assert!(sdk
        .add_project_dependency(&project.project_id, directory.path().to_str().unwrap())
        .is_err());
    assert!(
        sdk.remove_project_dependency(&project.project_id, &dependency.dependency_id)
            .unwrap()
            .removed
    );
}

#[test]
fn logging_settings_are_global_and_typed() {
    assert!(validate_setting("global", "log_level", &json!("TRACE")).is_ok());
    assert!(validate_setting("global", "log_directory", &json!("")).is_ok());
    assert!(validate_setting("global", "log_max_bytes", &json!(1024)).is_ok());
    assert!(validate_setting("global", "log_retention", &json!(0)).is_ok());
    assert!(validate_setting("global", "verify_https_certificates", &json!(true)).is_ok());
    assert!(validate_setting("global", "image_directory", &json!("")).is_ok());
    assert!(validate_setting("global", "browser_use_enabled", &json!(false)).is_ok());

    assert!(validate_setting("project", "log_level", &json!("INFO")).is_err());
    assert!(validate_setting("global", "log_level", &json!("VERBOSE")).is_err());
    assert!(validate_setting("global", "log_directory", &json!(7)).is_err());
    assert!(validate_setting("global", "log_max_bytes", &json!(1023)).is_err());
    assert!(validate_setting("global", "log_retention", &json!(101)).is_err());
    assert!(validate_setting("project", "image_directory", &json!("/tmp/images")).is_err());
    assert!(validate_setting("global", "image_directory", &json!(9)).is_err());
    assert!(validate_setting("project", "browser_use_enabled", &json!(true)).is_err());
    assert!(validate_setting("global", "browser_use_enabled", &json!("yes")).is_err());
    assert!(validate_setting("session", "full_control", &json!(true)).is_ok());
    assert!(validate_setting("global", "full_control", &json!(true)).is_err());
    assert!(validate_setting("session", "full_control", &json!("yes")).is_err());
    assert!(validate_setting("project", "tool_call_limit", &json!(1)).is_ok());
    assert!(validate_setting("project", "tool_call_limit", &json!(256)).is_ok());
    assert!(validate_setting("global", "tool_call_limit", &json!(64)).is_err());
    assert!(validate_setting("session", "tool_call_limit", &json!(64)).is_err());
    assert!(validate_setting("project", "tool_call_limit", &json!(0)).is_err());
    assert!(validate_setting("project", "tool_call_limit", &json!(257)).is_err());
    assert!(validate_setting("project", "tool_call_limit", &json!(64.0)).is_err());
    assert!(validate_setting("project", "verify_https_certificates", &json!(true)).is_err());
    assert!(validate_setting("global", "verify_https_certificates", &json!("yes")).is_err());
}

#[test]
fn browser_use_enablement_is_global_and_reports_packaged_runtime_identity() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = test_sdk(directory.path());
    let disabled = sdk.browser_runtime_info(None).unwrap();
    assert!(!disabled.enabled);
    assert_eq!(disabled.chromium_version, "CEF");

    let enabled = sdk.set_browser_use_enabled(true).unwrap();
    assert!(enabled.enabled);
    assert_eq!(
        sdk.state
            .store
            .settings(None, None)
            .unwrap()
            .into_iter()
            .find(|setting| setting.key == "browser_use_enabled")
            .unwrap()
            .value,
        json!(true)
    );
}

#[test]
fn https_certificate_verification_setting_updates_live_state() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));

    assert!(sdk.state.verify_https_certificates.load(Ordering::SeqCst));
    sdk.set_setting(
        "global",
        None,
        None,
        "verify_https_certificates",
        &json!(false),
    )
    .unwrap();

    assert!(!sdk.state.verify_https_certificates.load(Ordering::SeqCst));
    assert!(
        !sdk.state
            .store
            .global_settings()
            .unwrap()
            .tls
            .verify_https_certificates
    );
}

#[test]
fn session_image_methods_persist_and_remove_files() {
    let directory = tempfile::tempdir().unwrap();
    let project_root = directory.path().join("project");
    std::fs::create_dir_all(&project_root).unwrap();
    let sdk = test_sdk(directory.path());
    let project = sdk
        .open_project(project_root.to_str().unwrap(), None)
        .unwrap();
    let session = sdk
        .create_session(&project.project_id, Some("Images"), Some("deepseek-v4-pro"))
        .unwrap();

    let payload = json!({
        "displayName": "diagram.png",
        "sourceKind": "file",
        "originalPath": project_root.join("diagram.png").to_str().unwrap(),
        "extension": "png",
        "bytesBase64": STANDARD.encode(b"png-bytes"),
        "thumbnailBase64": STANDARD.encode(b"thumb")
    });
    let image = sdk
        .add_session_image(&session.session_id, &payload)
        .unwrap();
    assert_eq!(image.source_kind, "file");
    assert!(std::path::Path::new(&image.storage_path).is_file());
    assert_eq!(
        sdk.list_session_images(&session.session_id)
            .unwrap()
            .images
            .len(),
        1
    );
    assert_eq!(
        sdk.submit_turn_with_attachments(
            &session.session_id,
            "inspect",
            "image-unsupported",
            Some("deepseek-v4-pro"),
            None,
            std::slice::from_ref(&image.image_id),
        )
        .unwrap_err()
        .code,
        "unsupported_capability"
    );
    assert_eq!(
        sdk.submit_turn_with_attachments(
            &session.session_id,
            "inspect",
            "image-count",
            Some("deepseek-v4-pro"),
            None,
            &["1".into(), "2".into(), "3".into(), "4".into()],
        )
        .unwrap_err()
        .code,
        "invalid_arguments"
    );
    assert!(
        sdk.remove_session_image(&session.session_id, &image.image_id)
            .unwrap()
            .removed
    );
    assert_eq!(
        sdk.list_session_images(&session.session_id)
            .unwrap()
            .images
            .len(),
        0
    );
}

#[test]
fn session_snapshot_associates_images_with_messages_and_protects_them() {
    let directory = tempfile::tempdir().unwrap();
    let project_root = directory.path().join("project-with-image");
    std::fs::create_dir_all(&project_root).unwrap();
    let sdk = test_sdk(directory.path());
    let project = sdk
        .open_project(project_root.to_str().unwrap(), None)
        .unwrap();
    let session = sdk
        .create_session(&project.project_id, Some("Attached"), Some("gpt-5.5"))
        .unwrap();
    let image = sdk
        .add_session_image(
            &session.session_id,
            &json!({
                "displayName": "diagram.png",
                "sourceKind": "file",
                "originalPath": project_root.join("diagram.png").to_str().unwrap(),
                "extension": "png",
                "bytesBase64": STANDARD.encode(b"png-bytes"),
                "thumbnailBase64": STANDARD.encode(b"thumb")
            }),
        )
        .unwrap();
    let turn = sdk
        .state
        .store
        .begin_turn_with_images(
            &session.session_id,
            "image-turn",
            "inspect",
            "gpt-5.5",
            Some("high"),
            std::slice::from_ref(&image.image_id),
        )
        .unwrap();
    sdk.state.store.append_content(&session.session_id, "message.user", &json!({
            "message_id":"message-image",
            "turn_id":turn.turn_id,
            "message":Message {
                role:"user".into(),
                content:vec![
                    suncode_data::ContentPart { kind:"text".into(), text:"inspect".into() },
                    suncode_data::ContentPart { kind:"image_ref".into(), text:image.image_id.clone() }
                ],
                tool_calls:vec![],
                tool_call_id:None
            }
        })).unwrap();

    let snapshot = sdk.session_snapshot(&session.session_id, 0).unwrap();
    assert_eq!(snapshot.images.len(), 1);
    assert_eq!(snapshot.messages[0].content[1].kind, "image_ref");
    assert_eq!(snapshot.messages[0].content[1].text, image.image_id);
    assert!(sdk
        .list_session_images(&session.session_id)
        .unwrap()
        .images
        .is_empty());
    assert_eq!(
        sdk.remove_session_image(&session.session_id, &image.image_id)
            .unwrap_err()
            .code,
        "conflict"
    );
}

#[test]
fn session_image_upload_enforces_payload_bounds() {
    let directory = tempfile::tempdir().unwrap();
    let project_root = directory.path().join("project-image-bounds");
    std::fs::create_dir_all(&project_root).unwrap();
    let sdk = test_sdk(directory.path());
    let project = sdk
        .open_project(project_root.to_str().unwrap(), None)
        .unwrap();
    let session = sdk.create_session(&project.project_id, None, None).unwrap();
    let payload = json!({
        "displayName":"large.png",
        "sourceKind":"file",
        "originalPath":project_root.join("large.png").to_str().unwrap(),
        "extension":"png",
        "bytesBase64":STANDARD.encode(vec![0_u8; 20 * 1024 * 1024 + 1]),
        "thumbnailBase64":STANDARD.encode(b"thumb")
    });
    assert_eq!(
        sdk.add_session_image(&session.session_id, &payload)
            .unwrap_err()
            .code,
        "invalid_arguments"
    );
}

#[test]
fn credential_compatibility_api_only_accepts_system_storage() {
    assert!(CredentialStorageMode::parse("plaintext").is_err());
    assert!(serde_json::from_str::<CredentialStorageMode>(r#""plaintext""#).is_err());
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let result = sdk
        .save_credential(
            "openai",
            Some("test-system-key"),
            CredentialStorageMode::Keychain,
        )
        .unwrap();
    assert_eq!(result.mode, CredentialStorageMode::Keychain);
    assert!(result.configured);
    let result = sdk
        .save_credential("openai", None, CredentialStorageMode::Keychain)
        .unwrap();
    assert!(result.configured);
    let serialized = serde_json::to_string(&sdk.list_credentials().unwrap()).unwrap();
    assert!(!serialized.contains("test-system-key"));
    sdk.remove_credential("openai").unwrap();
    assert!(!sdk.check_credential("openai").unwrap().configured);
}

#[test]
fn named_credential_methods_update_model_availability() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    sdk.set_credential("claude", "claude-key").unwrap();
    assert!(sdk
        .list_models()
        .unwrap()
        .models
        .iter()
        .any(|model| model.provider == "claude" && model.availability == "configured"));
    sdk.remove_credential("claude").unwrap();
    assert_eq!(
        sdk.set_credential("unsupported", "unused")
            .unwrap_err()
            .code,
        "invalid_arguments"
    );
}

#[test]
fn provider_endpoint_updates_are_validated_persisted_and_live() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = AgentSdk::from_state_for_test(test_state(directory.path()));
    let update = sdk
        .set_provider_endpoint("openai", " https://gateway.example.test/v1/ ")
        .unwrap();
    assert_eq!(update.provider_id, "openai");
    assert_eq!(update.endpoint, "https://gateway.example.test/v1");
    assert!(sdk.list_models().unwrap().models.iter().any(|model| {
        model.provider == "openai" && model.api_base == "https://gateway.example.test/v1"
    }));
    let stored = sdk
        .state
        .store
        .llm_model_providers(false)
        .unwrap()
        .into_iter()
        .find(|provider| provider.provider_id == "openai")
        .unwrap();
    assert_eq!(stored.endpoint, "https://gateway.example.test/v1");
    assert_eq!(
        sdk.set_provider_endpoint("openai", "file:///tmp/provider")
            .unwrap_err()
            .code,
        "invalid_arguments"
    );
    assert_eq!(
        sdk.set_provider_endpoint("openai", "https://user:secret@example.test/v1")
            .unwrap_err()
            .code,
        "invalid_arguments"
    );
    assert_eq!(
        sdk.set_provider_endpoint("missing", "https://example.test/v1")
            .unwrap_err()
            .code,
        "provider_not_found"
    );
}

#[test]
fn session_snapshot_serializes_normalized_conversation_turns() {
    let directory = tempfile::tempdir().unwrap();
    let state = test_state(directory.path());
    let project = state
        .store
        .project(directory.path().to_str().unwrap(), "Test")
        .unwrap();
    let session = state
        .store
        .create_session(
            &project.project_id,
            Some("First"),
            Some("deepseek-v4-flash"),
        )
        .unwrap();
    state
        .store
        .append_content(
            &session.session_id,
            "turn.state",
            &json!({"turn_id":"turn-1","state":"completed"}),
        )
        .unwrap();
    state
            .store
            .append_content(
                &session.session_id,
                "message.user",
                &json!({"message_id":"user-1","turn_id":"turn-1","message":Message::text("user","inspect")}),
            )
            .unwrap();
    state
            .store
            .append_content(
                &session.session_id,
                "todo.updated",
                &json!({"turn_id":"turn-1","todos":[{"content":"Persisted progress","status":"in_progress","priority":"high"}]}),
            )
            .unwrap();
    state
        .store
        .append_content(
            &session.session_id,
            "checkpoint.captured",
            &json!({
                "turn_id": "turn-1",
                "tool_call_id": "call-1",
                "path": "src/lib.rs",
                "current_sha256": "a".repeat(64),
                "current_stored_on": chrono::Utc::now().format("%Y-%m-%d").to_string(),
                "binary": false,
                "additions": 2,
                "deletions": 0
            }),
        )
        .unwrap();
    let sdk = AgentSdk::from_state_for_test(state);

    let snapshot =
        serde_json::to_value(sdk.session_snapshot(&session.session_id, 0).unwrap()).unwrap();

    assert_eq!(snapshot["messages"][0]["role"], "user");
    assert_eq!(snapshot["conversationTurns"][0]["turnId"], "turn-1");
    assert_eq!(
        snapshot["conversationTurns"][0]["messages"][0]["messageId"],
        "user-1"
    );
    assert_eq!(
        snapshot["conversationTurns"][0]["todos"][0]["content"],
        "Persisted progress"
    );
    assert_eq!(
        snapshot["conversationTurns"][0]["changes"],
        json!([{
            "path": "src/lib.rs",
            "status": "added",
            "binary": false,
            "additions": 2,
            "deletions": 0
        }])
    );
}

#[test]
fn session_snapshot_limits_timeline_and_exposes_message_cursor() {
    let directory = tempfile::tempdir().unwrap();
    let state = test_state(directory.path());
    let project = state
        .store
        .project(directory.path().to_str().unwrap(), "Test")
        .unwrap();
    let session = state
        .store
        .create_session(
            &project.project_id,
            Some("Paged"),
            Some("deepseek-v4-flash"),
        )
        .unwrap();
    for index in 0..12 {
        state
            .store
            .append_content(
                &session.session_id,
                "message.user",
                &json!({"message_id": format!("message-{index:02}"), "turn_id": format!("turn-{index:02}"), "message": Message::text("user", format!("message {index}"))}),
            )
            .unwrap();
    }
    let sdk = AgentSdk::from_state_for_test(state);
    let full_snapshot = sdk.session_snapshot(&session.session_id, 0).unwrap();
    assert_eq!(full_snapshot.messages.len(), 12);
    let watch = sdk.watch_session(&session.session_id).unwrap();
    let snapshot = watch.snapshot;
    assert_eq!(snapshot.messages.len(), 10);
    assert!(snapshot.has_more_messages);
    let page = sdk
        .load_session_message_page(
            &session.session_id,
            10,
            snapshot.oldest_message_created_at.as_deref(),
            snapshot.oldest_message_id.as_deref(),
        )
        .unwrap();
    assert_eq!(page.messages.len(), 2);
    assert!(!page.has_more);
}

#[test]
fn subscription_delivers_live_events_without_replay() {
    let directory = tempfile::tempdir().unwrap();
    let state = test_state(directory.path());
    let project = state
        .store
        .project(directory.path().to_str().unwrap(), "Test")
        .unwrap();
    let session = state
        .store
        .create_session(
            &project.project_id,
            Some("First"),
            Some("deepseek-v4-flash"),
        )
        .unwrap();
    let sender_for_live = state.events.clone();
    let store_for_live = state.store.clone();
    let sdk = AgentSdk::from_state_for_test(state);
    let mut subscription = sdk.subscribe_session_events(&session.session_id).unwrap();
    let live = store_for_live
        .append_content(
            &session.session_id,
            "turn.state",
            &json!({"turn_id": "turn-1", "state": "calling_model"}),
        )
        .unwrap();
    sender_for_live.publish(AgentEvent {
        session_id: session.session_id,
        occurred_at: live.occurred_at,
        payload: EventPayload::TurnState(TurnStatePayload {
            turn_id: "turn-1".into(),
            state: "calling_model".into(),
            model_id: None,
            submission_idempotency_key: None,
            reason: None,
        }),
    });
    let received = subscription.blocking_recv().unwrap();
    assert_eq!(received.event_type().as_str(), "turn.state");
    assert!(matches!(received.payload, EventPayload::TurnState(_)));
    subscription.close();
}

#[tokio::test]
async fn subscription_implements_fused_standard_stream() {
    let directory = tempfile::tempdir().unwrap();
    let state = test_state(directory.path());
    let project = state
        .store
        .project(directory.path().to_str().unwrap(), "Test")
        .unwrap();
    let session = state
        .store
        .create_session(
            &project.project_id,
            Some("First"),
            Some("deepseek-v4-flash"),
        )
        .unwrap();
    let events = state.events.clone();
    let sdk = AsyncAgentSdk::from_state_for_test(state);
    let mut subscription = sdk.subscribe_session_events(&session.session_id).unwrap();

    events.publish(AgentEvent {
        session_id: session.session_id,
        occurred_at: "2026-09-19T00:00:00.000Z".into(),
        payload: EventPayload::TurnState(TurnStatePayload {
            turn_id: "turn-1".into(),
            state: "calling_model".into(),
            model_id: None,
            submission_idempotency_key: None,
            reason: None,
        }),
    });

    let event = subscription.next().await.unwrap().unwrap();
    assert_eq!(event.event_type().as_str(), "turn.state");
    assert!(!subscription.is_terminated());

    subscription.close();
    assert!(subscription.next().await.is_none());
    assert!(subscription.is_terminated());
    assert!(subscription.next().await.is_none());
}

#[tokio::test]
async fn close_control_wakes_a_pending_standard_stream() {
    let directory = tempfile::tempdir().unwrap();
    let state = test_state(directory.path());
    let project = state
        .store
        .project(directory.path().to_str().unwrap(), "Test")
        .unwrap();
    let session = state
        .store
        .create_session(
            &project.project_id,
            Some("First"),
            Some("deepseek-v4-flash"),
        )
        .unwrap();
    let sdk = AsyncAgentSdk::from_state_for_test(state);
    let mut subscription = sdk.subscribe_session_events(&session.session_id).unwrap();
    let control = subscription.control();
    let waiting = tokio::spawn(async move { subscription.next().await });

    tokio::task::yield_now().await;
    control.close();

    assert!(waiting.await.unwrap().is_none());
}

#[tokio::test]
async fn sdk_shutdown_closes_session_streams() {
    let directory = tempfile::tempdir().unwrap();
    let state = test_state(directory.path());
    let project = state
        .store
        .project(directory.path().to_str().unwrap(), "Test")
        .unwrap();
    let session = state
        .store
        .create_session(
            &project.project_id,
            Some("First"),
            Some("deepseek-v4-flash"),
        )
        .unwrap();
    let sdk = AsyncAgentSdk::from_state_for_test(state);
    let mut subscription = sdk.subscribe_session_events(&session.session_id).unwrap();

    sdk.shutdown().await.unwrap();

    assert!(subscription.next().await.is_none());
    assert!(subscription.is_terminated());
}

#[tokio::test]
async fn standard_stream_reports_lag_once_and_then_terminates() {
    let directory = tempfile::tempdir().unwrap();
    let state = test_state(directory.path());
    let project = state
        .store
        .project(directory.path().to_str().unwrap(), "Test")
        .unwrap();
    let session = state
        .store
        .create_session(
            &project.project_id,
            Some("First"),
            Some("deepseek-v4-flash"),
        )
        .unwrap();
    let events = state.events.clone();
    let sdk = AsyncAgentSdk::from_state_for_test(state);
    let mut subscription = sdk.subscribe_session_events(&session.session_id).unwrap();

    for index in 0..17 {
        events.publish(AgentEvent {
            session_id: session.session_id.clone(),
            occurred_at: "2026-09-19T00:00:00.000Z".into(),
            payload: EventPayload::TurnState(TurnStatePayload {
                turn_id: format!("turn-{index}"),
                state: "calling_model".into(),
                model_id: None,
                submission_idempotency_key: None,
                reason: None,
            }),
        });
    }

    assert!(matches!(
        subscription.next().await,
        Some(Err(SubscriptionError::Lagged { missed: 1 }))
    ));
    assert!(subscription.is_terminated());
    assert!(subscription.next().await.is_none());
}

#[test]
fn watch_session_returns_snapshot_and_atomic_typed_stream() {
    let directory = tempfile::tempdir().unwrap();
    let state = test_state(directory.path());
    let project = state
        .store
        .project(directory.path().to_str().unwrap(), "Test")
        .unwrap();
    let session = state
        .store
        .create_session(
            &project.project_id,
            Some("First"),
            Some("deepseek-v4-flash"),
        )
        .unwrap();
    state
        .events
        .publish_projected(
            &session.session_id,
            EventPayload::TurnState(TurnStatePayload {
                turn_id: "turn-before".into(),
                state: "completed".into(),
                model_id: Some("deepseek-v4-flash".into()),
                submission_idempotency_key: Some("submission-before".into()),
                reason: None,
            }),
            |payload| {
                let projected = state.store.append_content(
                    &session.session_id,
                    payload.event_type().as_str(),
                    &payload.clone().into_value(),
                )?;
                Ok::<_, BusinessError>(projected.occurred_at)
            },
        )
        .unwrap();
    let sdk = AgentSdk::from_state_for_test(state);

    let mut watch = sdk.watch_session(&session.session_id).unwrap();

    assert!(watch
        .snapshot
        .conversation_turns
        .iter()
        .any(|turn| turn.turn_id == "turn-before"));
    assert!(matches!(
        watch.events.try_recv(),
        Err(SubscriptionError::Empty)
    ));

    sdk.state
        .events
        .publish_projected(
            &session.session_id,
            EventPayload::TurnState(TurnStatePayload {
                turn_id: "turn-after".into(),
                state: "calling_model".into(),
                model_id: Some("deepseek-v4-flash".into()),
                submission_idempotency_key: Some("submission-after".into()),
                reason: None,
            }),
            |payload| {
                let projected = sdk.state.store.append_content(
                    &session.session_id,
                    payload.event_type().as_str(),
                    &payload.clone().into_value(),
                )?;
                Ok::<_, BusinessError>(projected.occurred_at)
            },
        )
        .unwrap();

    assert!(!watch
        .snapshot
        .conversation_turns
        .iter()
        .any(|turn| turn.turn_id == "turn-after"));
    let event = watch.events.blocking_recv().unwrap();
    assert!(matches!(event.payload, EventPayload::TurnState(_)));
}

#[test]
fn shell_preferences_are_persistence_only_and_atomic() {
    let root = tempfile::tempdir().unwrap();
    let sdk = test_sdk(root.path());
    // Nonexistent paths are accepted structurally. Saving must not launch a probe.
    let preference: ShellConfiguration = serde_json::from_value(json!({"mode":"custom", "path":root.path().join("missing/sh"), "resolved":{
        "path":root.path().join("missing/sh"), "family":"sh", "version":"host supplied", "interactiveArgs":[]
    }})).unwrap();
    sdk.save_shell_preferences(ShellPreferencesRequest {
        agent: Some(preference.clone()),
        terminal: None,
    })
    .unwrap();
    assert!(sdk
        .set_setting(
            "project",
            Some("missing"),
            None,
            "agent_shell",
            &json!({"mode":"system","path":""})
        )
        .is_err());
    for invalid in [
        json!({"mode":"system","path":"","resolved":{"path":"relative/sh","family":"sh","version":"test","interactiveArgs":[]}}),
        json!({"mode":"system","path":"","resolved":{"path":root.path().join("sh"),"family":"arbitrary","version":"test","interactiveArgs":[]}}),
        json!({"mode":"system","path":"","unexpected":true}),
    ] {
        assert!(sdk
            .set_setting("global", None, None, "agent_shell", &invalid)
            .is_err());
    }
    let current = sdk.state.store.global_settings().unwrap();
    assert_eq!(current.agent_shell, preference);
    assert_eq!(current.terminal_shell, ShellConfiguration::default());
    let invalid: ShellConfiguration =
        serde_json::from_value(json!({"mode":"system", "path":"unexpected"})).unwrap();
    assert!(sdk
        .save_shell_preferences(ShellPreferencesRequest {
            agent: Some(ShellConfiguration::default()),
            terminal: Some(invalid)
        })
        .is_err());
    assert_eq!(
        sdk.state.store.global_settings().unwrap().agent_shell,
        preference
    );
    sdk.save_shell_preferences(ShellPreferencesRequest {
        agent: Some(preference.clone()),
        terminal: Some(preference.clone()),
    })
    .unwrap();
    assert_eq!(
        sdk.state.store.global_settings().unwrap().terminal_shell,
        preference
    );
    let json = serde_json::to_value(sdk.list_settings(None, None).unwrap()).unwrap();
    assert!(json["settings"]
        .as_array()
        .unwrap()
        .iter()
        .all(|value| value["key"] != "proxy_password"));
}

#[test]
fn host_download_network_snapshot_keeps_general_settings_redacted() {
    let directory = tempfile::tempdir().unwrap();
    let sdk = test_sdk(directory.path());
    sdk.set_proxy_configuration(ProxyConfigurationRequest {
        mode: "custom".into(),
        url: "http://localhost:8080".into(),
        username: "user".into(),
        password: Some("test-secret".into()),
        clear_password: false,
        bypass: vec![".example.com".into()],
    })
    .unwrap();
    let network = serde_json::to_value(sdk.download_network_configuration().unwrap()).unwrap();
    assert_eq!(network["proxy"]["password"], "test-secret");
    assert_eq!(network["proxy"]["mode"], "custom");
    assert!(
        !serde_json::to_string(&sdk.list_settings(None, None).unwrap())
            .unwrap()
            .contains("test-secret")
    );
}
