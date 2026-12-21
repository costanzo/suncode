using System.Text.Json;
using System.Reflection;
using SunCode.Sdk;
using SunCode.Sdk.Models;

namespace SunCode.Desktop.Tests;

public sealed class SdkTypedModelTests
{
    private sealed class TrackingDisposable : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public async Task VersionComesFromTheRustAgentCore()
    {
        var version = await AgentSdk.GetVersionAsync();

        Assert.Equal("0.1.0", version.Version);
    }

    [Fact]
    public void SessionWatchStartsOnceAndDisposesItsDormantSubscription()
    {
        var snapshot = new SessionSnapshot(
            new SessionRecord(
                "session-1", "project-1", "Session", "gpt-5.5", "high", "primary",
                null, null, null, "active", "now", "now", "now", null, null),
            Array.Empty<AgentMessage>(),
            Array.Empty<SessionConversationTurn>(),
            Array.Empty<SessionImage>(),
            null);
        var starts = 0;
        var subscription = new TrackingDisposable();
        var constructor = typeof(SessionWatch)
            .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single();
        var watch = (SessionWatch)constructor.Invoke([
            snapshot,
            (Action)(() => starts++),
            subscription
        ]);

        Assert.Same(snapshot, watch.Snapshot);
        watch.Start();
        Assert.Equal(1, starts);
        Assert.Throws<InvalidOperationException>(watch.Start);

        watch.Dispose();
        Assert.True(subscription.Disposed);
        Assert.Throws<ObjectDisposedException>(watch.Start);
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
    };

    [Fact]
    public void Deserializes_snake_case_usage_and_turn_fields()
    {
        const string json = "{\"session_id\":\"session-1\",\"input_tokens\":12,\"output_tokens\":8,\"total_tokens\":20}";
        var usage = JsonSerializer.Deserialize<SessionUsageResult>(json, Options);

        Assert.NotNull(usage);
        Assert.Equal("session-1", usage.SessionId);
        Assert.Equal((ulong)20, usage.TotalTokens);
    }

    [Fact]
    public void Deserializes_camel_case_project_and_session_models()
    {
        const string json = "{\"projectId\":\"project-1\",\"canonicalRoot\":\"/tmp/project\",\"displayName\":\"Project\",\"createdAt\":\"now\",\"updatedAt\":\"now\",\"lastOpenedAt\":\"now\",\"archivedAt\":null}";
        var project = JsonSerializer.Deserialize<ProjectRecord>(json, Options);

        Assert.NotNull(project);
        Assert.Equal("project-1", project.ProjectId);
        Assert.Equal("Project", project.DisplayName);

        const string sessionJson = "{\"sessionId\":\"session-1\",\"projectId\":\"project-1\",\"title\":\"Chat\",\"modelId\":\"gpt-5.5\",\"reasoningEffort\":\"high\",\"kind\":\"primary\",\"parentSessionId\":null,\"agentId\":null,\"agentVersion\":null,\"status\":\"active\",\"createdAt\":\"now\",\"updatedAt\":\"now\",\"lastActivityAt\":\"now\",\"archivedAt\":null,\"pinAt\":null}";
        var session = JsonSerializer.Deserialize<SessionRecord>(sessionJson, Options);

        Assert.NotNull(session);
        Assert.Equal("gpt-5.5", session.ModelId);
        Assert.Equal("high", session.ReasoningEffort);
        Assert.Equal("primary", session.Kind);
    }

    [Fact]
    public void Deserializes_attention_event_and_resync_envelopes_without_null_pseudo_events()
    {
        const string eventJson = """
            {"type":"event","event":{"kind":"approval_requested","correlationId":"approval-1","projectId":"project-1","projectDisplayName":"Project","sessionId":"child-1","sessionTitle":"Review","sessionKind":"child","parentSessionId":"parent-1","turnId":"turn-1","occurredAt":"2026-09-23T00:00:00.000Z"},"missed":0}
            """;
        var message = JsonSerializer.Deserialize<AttentionStreamMessage>(eventJson, Options);

        Assert.NotNull(message);
        Assert.False(message.RequiresResync);
        Assert.Equal("approval-1", message.Event?.CorrelationId);
        Assert.Equal("parent-1", message.Event?.ParentSessionId);

        const string resyncJson = """{"type":"resync_required","event":null,"missed":3}""";
        var resync = JsonSerializer.Deserialize<AttentionStreamMessage>(resyncJson, Options);

        Assert.NotNull(resync);
        Assert.True(resync.RequiresResync);
        Assert.Null(resync.Event);
        Assert.Equal((ulong)3, resync.Missed);
    }

    [Fact]
    public void Deserializes_built_in_agent_and_child_session_contracts()
    {
        const string agentsJson = """
            {"agents":[{"id":"builtin.swe.v1","name":"swe-agent","displayName":"Software Engineering Agent","description":"Implements software changes.","version":1,"allowedTools":["read","write"],"modelPolicy":"Inherits parent session model","mcpPolicy":"Not allowed","canDelegate":false,"toolCallLimit":64}]}
            """;
        var agents = JsonSerializer.Deserialize<AgentsResult>(agentsJson, Options);

        var agent = Assert.Single(Assert.IsType<AgentsResult>(agents).Agents);
        Assert.Equal("swe-agent", agent.Name);
        Assert.False(agent.CanDelegate);
        Assert.Equal((uint)64, agent.ToolCallLimit);

        const string childrenJson = """
            {"parentSessionId":"parent-1","sessions":[{"sessionId":"child-1","projectId":"project-1","title":"Implement","modelId":"gpt-5.5","reasoningEffort":"high","kind":"child","parentSessionId":"parent-1","agentId":"builtin.swe.v1","agentVersion":1,"status":"active","createdAt":"created","updatedAt":"updated","lastActivityAt":"updated","archivedAt":null,"pinAt":null}],"sessionStates":{"child-1":"approval"},"invocations":[{"invocationId":"invocation-1","parentSessionId":"parent-1","parentTurnId":"turn-1","parentToolCallId":"call-1","childSessionId":"child-1","agentId":"builtin.swe.v1","agentVersion":1,"task":{"text":"Implement"},"allowedTools":["read","write"],"modelId":"gpt-5.5","state":"awaiting_approval","result":{"approvalId":"approval-1"},"errorCode":null,"createdAt":"created","startedAt":"started","completedAt":null}]}
            """;
        var children = JsonSerializer.Deserialize<ChildSessionsResult>(childrenJson, Options);

        Assert.NotNull(children);
        Assert.Equal("child", Assert.Single(children.Sessions).Kind);
        Assert.Equal("awaiting_approval", Assert.Single(children.Invocations).State);
        Assert.Equal("approval", children.SessionStates["child-1"]);
    }

    [Fact]
    public void Deserializes_bounded_project_file_result()
    {
        const string json = "{\"projectId\":\"project-1\",\"dependencyId\":null,\"path\":\"src/main.rs\",\"content\":\"fn main() {}\\n\",\"bytes\":13}";
        var file = JsonSerializer.Deserialize<ProjectFileResult>(json, Options);

        Assert.NotNull(file);
        Assert.Equal("project-1", file.ProjectId);
        Assert.Equal("src/main.rs", file.Path);
        Assert.Equal("fn main() {}\n", file.Content);
        Assert.Equal((ulong)13, file.Bytes);
    }

    [Fact]
    public void Deserializes_browser_runtime_contract()
    {
        const string json = """
            {"enabled":true,"installationState":"ready","runtimeState":"background","target":"darwin-arm64","chromiumPath":"CEF (embedded)","chromiumVersion":"CEF","workerProtocolVersion":1,"integrityState":"verified","controlOwner":"agent","profilePath":"/data/browser/profiles/abc","profileSizeBytes":1024,"activePageCount":2,"visibilityCapability":"full","error":null}
            """;
        var runtime = JsonSerializer.Deserialize<BrowserRuntimeInfo>(json, Options);

        Assert.NotNull(runtime);
        Assert.Equal("background", runtime.RuntimeState);
        Assert.Equal(2, runtime.ActivePageCount);
    }

    [Fact]
    public void Serializes_mcp_transport_with_rust_discriminator_and_camel_case_fields()
    {
        var request = new McpServerWriteRequest(
            "Local MCP",
            new McpStdioTransportRequest(
                "uvx",
                ["mcp-server"],
                "project",
                new McpSecretChanges(
                    new Dictionary<string, string> { ["TOKEN"] = "secret" },
                    Array.Empty<string>())));

        var json = JsonSerializer.Serialize(request, Options);
        using var document = JsonDocument.Parse(json);
        var transport = document.RootElement.GetProperty("transport");

        Assert.Equal("stdio", transport.GetProperty("kind").GetString());
        Assert.Equal("uvx", transport.GetProperty("command").GetString());
        Assert.Equal("project", transport.GetProperty("workingDirectory").GetString());
        Assert.Equal(15UL, transport.GetProperty("startupTimeoutSeconds").GetUInt64());
    }

    [Fact]
    public void Serializes_project_jdtls_request_with_write_only_environment_patch()
    {
        var request = new JdtlsLanguageServerWriteRequest(
            "/opt/homebrew/bin/jdtls",
            "/Library/Java/JavaVirtualMachines/jdk-21.jdk/Contents/Home",
            "managed",
            null,
            ["pom.xml", "build.gradle"],
            new LanguageServerEnvironmentChanges(
                new Dictionary<string, string> { ["JDTLS_LOG"] = "warn" },
                Array.Empty<string>()),
            120,
            30,
            true);

        var json = JsonSerializer.Serialize(request, Options);
        using var document = JsonDocument.Parse(json);

        Assert.Equal("/opt/homebrew/bin/jdtls", document.RootElement.GetProperty("executable").GetString());
        Assert.Equal("managed", document.RootElement.GetProperty("dataPathMode").GetString());
        Assert.Equal("pom.xml", document.RootElement.GetProperty("rootMarkers")[0].GetString());
        Assert.Equal("warn", document.RootElement.GetProperty("environment").GetProperty("set").GetProperty("JDTLS_LOG").GetString());
        Assert.Equal(120UL, document.RootElement.GetProperty("startupTimeoutSeconds").GetUInt64());
    }

    [Fact]
    public void Serializes_project_vtsls_request_with_typed_sdk_configuration()
    {
        var request = new VtslsLanguageServerWriteRequest(
            "/opt/homebrew/bin/vtsls",
            "/opt/homebrew/bin/node",
            "custom",
            "/project/node_modules/typescript/lib",
            ["package.json", "tsconfig.json"],
            4096,
            new LanguageServerEnvironmentChanges(
                new Dictionary<string, string> { ["NODE_OPTIONS"] = "--no-warnings" },
                Array.Empty<string>()),
            120,
            30,
            true);

        var json = JsonSerializer.Serialize(request, Options);
        using var document = JsonDocument.Parse(json);

        Assert.Equal("/opt/homebrew/bin/vtsls", document.RootElement.GetProperty("executable").GetString());
        Assert.Equal("/opt/homebrew/bin/node", document.RootElement.GetProperty("nodePath").GetString());
        Assert.Equal("custom", document.RootElement.GetProperty("typescriptSdkMode").GetString());
        Assert.Equal(4096UL, document.RootElement.GetProperty("maxTsServerMemory").GetUInt64());
        Assert.Equal("tsconfig.json", document.RootElement.GetProperty("rootMarkers")[1].GetString());
    }

    [Fact]
    public void Serializes_project_basedpyright_request_with_typed_analysis_configuration()
    {
        var request = new BasedpyrightLanguageServerWriteRequest(
            "/opt/homebrew/bin/basedpyright-langserver",
            "/project/.venv/bin/python",
            ["pyproject.toml", "pyrightconfig.json"],
            "workspace",
            "strict",
            "custom",
            "/project/backend/pyproject.toml",
            new LanguageServerEnvironmentChanges(
                new Dictionary<string, string> { ["PYTHONWARNINGS"] = "default" },
                Array.Empty<string>()),
            60,
            30,
            true);

        var json = JsonSerializer.Serialize(request, Options);
        using var document = JsonDocument.Parse(json);

        Assert.Equal("/opt/homebrew/bin/basedpyright-langserver", document.RootElement.GetProperty("executable").GetString());
        Assert.Equal("/project/.venv/bin/python", document.RootElement.GetProperty("pythonPath").GetString());
        Assert.Equal("workspace", document.RootElement.GetProperty("diagnosticMode").GetString());
        Assert.Equal("strict", document.RootElement.GetProperty("typeCheckingMode").GetString());
        Assert.Equal("custom", document.RootElement.GetProperty("configPathMode").GetString());
    }

    [Fact]
    public void Serializes_project_rust_analyzer_request_with_typed_cargo_configuration()
    {
        var request = new RustAnalyzerLanguageServerWriteRequest(
            "/opt/homebrew/bin/rust-analyzer",
            ["Cargo.toml", "rust-project.json"],
            ["serde", "tokio"],
            "custom",
            false,
            true,
            true,
            true,
            "clippy",
            "custom",
            "wasm32-unknown-unknown",
            new LanguageServerEnvironmentChanges(
                new Dictionary<string, string> { ["RUST_LOG"] = "warn" },
                Array.Empty<string>()),
            120,
            30,
            true);

        var json = JsonSerializer.Serialize(request, Options);
        using var document = JsonDocument.Parse(json);

        Assert.Equal("/opt/homebrew/bin/rust-analyzer", document.RootElement.GetProperty("executable").GetString());
        Assert.Equal("custom", document.RootElement.GetProperty("featureMode").GetString());
        Assert.Equal("serde", document.RootElement.GetProperty("features")[0].GetString());
        Assert.False(document.RootElement.GetProperty("allTargets").GetBoolean());
        Assert.Equal("clippy", document.RootElement.GetProperty("checkCommand").GetString());
        Assert.Equal("wasm32-unknown-unknown", document.RootElement.GetProperty("target").GetString());
    }

    [Fact]
    public void Serializes_project_roslyn_request_with_typed_analysis_configuration()
    {
        var request = new RoslynLanguageServerWriteRequest(
            "/home/test/.dotnet/tools/roslyn-language-server",
            ["*.sln", "*.slnx", "*.csproj", "global.json"],
            "custom",
            750,
            "custom",
            "src/App.slnx",
            false,
            "automatic",
            "fullSolution",
            "none",
            new LanguageServerEnvironmentChanges(
                new Dictionary<string, string> { ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1" },
                Array.Empty<string>()),
            120,
            45,
            true);

        var json = JsonSerializer.Serialize(request, Options);
        using var document = JsonDocument.Parse(json);

        Assert.Equal("custom", document.RootElement.GetProperty("projectLoadMode").GetString());
        Assert.Equal(750UL, document.RootElement.GetProperty("maxProjects").GetUInt64());
        Assert.Equal("src/App.slnx", document.RootElement.GetProperty("solutionPath").GetString());
        Assert.False(document.RootElement.GetProperty("automaticRestore").GetBoolean());
        Assert.Equal("automatic", document.RootElement.GetProperty("sourceGeneratorMode").GetString());
        Assert.Equal("fullSolution", document.RootElement.GetProperty("compilerDiagnosticScope").GetString());
        Assert.Equal("none", document.RootElement.GetProperty("analyzerDiagnosticScope").GetString());
    }

    [Fact]
    public void Serializes_proxy_configuration_with_write_only_password_patch()
    {
        var request = new ProxyConfigurationRequest(
            "custom",
            "http://proxy.example.test:8080",
            "developer",
            "secret",
            false,
            [".internal.example.test", "10.0.0.0/8"]);

        var json = JsonSerializer.Serialize(request, Options);
        using var document = JsonDocument.Parse(json);

        Assert.Equal("custom", document.RootElement.GetProperty("mode").GetString());
        Assert.Equal("secret", document.RootElement.GetProperty("password").GetString());
        Assert.False(document.RootElement.GetProperty("clearPassword").GetBoolean());

        const string responseJson = """
            {"mode":"custom","url":"http://proxy.example.test:8080","username":"developer","passwordConfigured":true,"bypass":[".internal.example.test"]}
            """;
        var result = JsonSerializer.Deserialize<ProxyConfigurationResult>(responseJson, Options);

        Assert.NotNull(result);
        Assert.True(result.PasswordConfigured);
        Assert.Equal("developer", result.Username);
    }

    [Fact]
    public void Deserializes_conversation_turn_changes_and_tolerates_older_snapshots()
    {
        const string currentJson = """
            {"turnId":"turn-1","state":"completed","createdAt":"created","startedAt":null,"completedAt":null,"messages":[],"toolUses":[],"todos":[],"changes":[
              {"path":"src/main.rs","status":"modified","additions":3,"deletions":1,"binary":false},
              {"path":"logo.png","status":"added","additions":0,"deletions":0,"binary":true}
            ]}
            """;
        const string olderJson = """
            {"turnId":"turn-1","state":"completed","createdAt":"created","startedAt":null,"completedAt":null,"messages":[],"toolUses":[],"todos":[]}
            """;

        var current = JsonSerializer.Deserialize<SessionConversationTurn>(currentJson, Options);
        var older = JsonSerializer.Deserialize<SessionConversationTurn>(olderJson, Options);

        Assert.NotNull(current);
        Assert.NotNull(current.Changes);
        Assert.Collection(current.Changes,
            change => Assert.Equal(new TurnFileChange("src/main.rs", "modified", 3, 1, false), change),
            change => Assert.Equal(new TurnFileChange("logo.png", "added", 0, 0, true), change));
        Assert.NotNull(older);
        Assert.Null(older.Changes);
    }

    [Fact]
    public void Deserializes_turn_diff_files_hunks_and_line_numbers()
    {
        const string json = """
            {"sessionId":"session-1","turnId":"turn-1","files":[
              {"path":"src/main.rs","status":"modified","additions":1,"deletions":1,"binary":false,"hunks":[
                {"oldStart":4,"oldLines":1,"newStart":4,"newLines":1,"lines":[
                  {"kind":"deletion","text":"old","oldLine":4,"newLine":null},
                  {"kind":"addition","text":"new","oldLine":null,"newLine":4}
                ]}
              ]}
            ]}
            """;
        var diff = JsonSerializer.Deserialize<TurnDiff>(json, Options);

        Assert.NotNull(diff);
        Assert.Equal("session-1", diff.SessionId);
        Assert.Equal("turn-1", diff.TurnId);
        var file = Assert.Single(diff.Files);
        Assert.Equal("src/main.rs", file.Path);
        Assert.Equal("modified", file.Status);
        Assert.Equal(1UL, file.Additions);
        Assert.Equal(1UL, file.Deletions);
        var hunk = Assert.Single(file.Hunks);
        Assert.Equal((4, 1, 4, 1), (hunk.OldStart, hunk.OldLines, hunk.NewStart, hunk.NewLines));
        Assert.Collection(hunk.Lines,
            line => Assert.Equal(new TurnDiffLine("deletion", "old", 4, null), line),
            line => Assert.Equal(new TurnDiffLine("addition", "new", null, 4), line));
    }

    [Fact]
    public void Deserializes_rust_camel_case_dependency_and_approval_fields()
    {
        const string dependenciesJson = """
            {"projectId":"project-1","dependencies":[{"dependencyId":"dependency-1","projectId":"project-1","displayName":"Library","createdAt":"created"}]}
            """;
        var dependencies = JsonSerializer.Deserialize<ProjectDependenciesResult>(dependenciesJson, Options);

        Assert.NotNull(dependencies);
        Assert.Equal("project-1", dependencies.ProjectId);
        Assert.Equal("dependency-1", Assert.Single(dependencies.Dependencies).DependencyId);

        const string approvalJson = """
            {"approvalId":"approval-1","projectId":"project-1","sessionId":"session-1","turnId":"turn-1","toolCallId":"tool-1","operation":"write","arguments":{},"status":"pending","decision":null,"decisionSource":null,"createdAt":"created","updatedAt":"updated"}
            """;
        var approval = JsonSerializer.Deserialize<ApprovalRecord>(approvalJson, Options);

        Assert.NotNull(approval);
        Assert.Equal("approval-1", approval.ApprovalId);
        Assert.Equal("tool-1", approval.ToolCallId);
    }

    [Fact]
    public void Deserializes_rust_provider_result_and_event_payload_fields()
    {
        const string exchangesJson = """
            {"session_id":"session-1","turns":[],"exchanges":[]}
            """;
        var exchanges = JsonSerializer.Deserialize<ProviderExchangesResult>(exchangesJson, Options);

        Assert.NotNull(exchanges);
        Assert.Equal("session-1", exchanges.SessionId);

        const string eventJson = """
            {"session_id":"session-1","occurred_at":"now","event_type":"context.compacted","payload":{"turn_id":"turn-1","iteration":2,"tool_calls":3,"original_characters":100,"retained_characters":40,"original_tokens":25,"retained_tokens":10,"dropped_messages":4}}
            """;
        var agentEvent = JsonSerializer.Deserialize<AgentEvent>(eventJson, Options);

        Assert.NotNull(agentEvent);
        Assert.Equal((uint)2, agentEvent.Payload.Iteration);
        Assert.Equal(3, agentEvent.Payload.ToolCalls?.GetInt32());
        Assert.Equal(100, agentEvent.Payload.OriginalCharacters);
        Assert.Equal(4, agentEvent.Payload.DroppedMessages);

        const string transferJson = """
            {"session_id":"session-1","occurred_at":"now","event_type":"provider.exchange.progress","payload":{"turn_id":"turn-1","exchange_id":"exchange-1","provider":"openai","model_id":"gpt-test","uploaded_bytes":1234,"downloaded_bytes":5678}}
            """;
        var transferEvent = JsonSerializer.Deserialize<AgentEvent>(transferJson, Options);

        Assert.NotNull(transferEvent);
        Assert.Equal("provider.exchange.progress", transferEvent.EventType);
        Assert.Equal("exchange-1", transferEvent.Payload.ExchangeId);
        Assert.Equal((ulong)1234, transferEvent.Payload.UploadedBytes);
        Assert.Equal((ulong)5678, transferEvent.Payload.DownloadedBytes);
    }
}
