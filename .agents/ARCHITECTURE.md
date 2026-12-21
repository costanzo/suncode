# SunCode Architecture

**Status:** Approved

**Date:** 2026-08-08

**Scope:** Embedded agent process topology, approved native clients, ownership boundaries, authority, persistence, protocols, and repository layout

## 1. Purpose

SunCode is a general-purpose coding agent. Phase 1 embeds one Rust agent SDK inside the .NET 10 Avalonia desktop process. The native Rust CLI implements administration and one-shot turns by embedding the async SDK facade directly; interactive chat remains deferred. Rust owns the complete agent: provider integration, agent behavior, policy, durable state, the SDK API, and machine-affecting operations.

The architecture favors explicit ownership, reviewable authority, and one authoritative agent. It does not claim that a process running as the user is an OS sandbox.

## 2. Process Topology

```text
.NET 10 Avalonia desktop
    | ProjectReference to the managed C# SDK
`sdks/csharp` typed managed binding
    | P/Invoke over C ABI
`sdks/c` native binding
    |
`sdks/rust` async-first typed facade plus explicit blocking host adapter
    |
Rust SunCode agent core
    |- agent loop using the suncode-llm provider layer
    |- context, policy, approvals, and scheduling
    |- SQLite, settings, events, and credentials
    |- filesystem, search, process, and artifacts
    |- project-scoped language-server protocol clients
    |- project-scoped Browser Use lifecycle and audited CEF CDP browser tools
    |- first-party Computer Use lifecycle and audited desktop input/capture
    `- stored file versions and turn diffs

CEF Chromium instance (owned by the Avalonia client)
    |- remote debugging endpoint on localhost
    |- Rust `chromiumoxide` CDP client
    `- project-isolated persistent profile

Future TypeScript N-API and Python PyO3 bindings embed the same SDK.

Approved Rust CLI (administration and one-shot new/resumed turns implemented)
`apps/cli`
    | direct async Rust calls
`sdks/rust::AsyncAgentSdk`
    `- same Rust SunCode agent core and ownership boundaries
```

There is no agent-to-core process boundary and the desktop does not expose a client-facing agent service. Operations are Rust modules called in-process after policy authorization. The separate Remote Server relays paired remote-control traffic and is not an agent or authority owner. The old TypeScript runtime, core client, runtime server, JSON-RPC stdio core, and loopback HTTP/SSE adapter are not production architecture. Provider adapters still make outbound HTTPS requests to configured model providers. Computer Use remains in-process and Rust-owned through a pinned Enigo backend. Browser Use stays inside the CEF process owned by the Avalonia client. Rust uses `chromiumoxide` to connect to the localhost CDP WebSocket endpoint; it does not launch a browser process or a JavaScript worker.

## 3. Ownership Boundaries

### 3.1 Product clients

Desktop component update coordination is implemented and focused-tested in Avalonia C# under `apps/desktop-avalonia/Infrastructure/Updates/`, following `contracts/updates/`. It verifies a public signed catalog, computes one compatible plan for independent Desktop/native SDK packages, and stages immutable payloads before a durable paired activation pointer and pre-database identity handshake. The original installation remains a launcher, and checking/SDK repair also work when the SDK cannot load. This is distribution maintenance, not an Agent SDK or Remote Server API; it adds no Rust update authority or C# SQLite access. Exact tested version pairs and C ABI identity both constrain plans. Settings → Updates is the design review surface. Catalog checking is enabled against the canonical `https://www.suncode.ai` origin; real packages, initial-installer integration, actual platform-signed releases, and installed OS conformance are not yet verified. The Next.js website serves public catalog files at `/updates/v1/stable/{target}/latest.json`, and an offline publisher signs metadata from real component archives without placing private keys in website deployment. Its six target catalogs serve signed 0.1.0 metadata with user-requested sample archive values; real component archives remain absent. Origin/public trust are configured; both apex and www archive origins are allowed to support the website's HTTP 308 redirects. Committed activation never implies that an older SDK can safely reopen migrated data.

Windows baseline distribution uses Inno Setup for one offline current-user installer and standard uninstall. The packaging entry point publishes the existing Avalonia project, validates native architecture, and bundles .NET plus the Rust SDK and matching app-local Visual C++ CRT. Inno owns shortcuts/activation and uninstall registration, rejects installer downgrades/architecture replacement, and preserves application data. Real x64 packaging and isolated install/uninstall checks pass. The baseline does not provision a trusted component receipt or alter managed update pointers; signing, enrollment, ARM64 and clean-machine/visual conformance remain release work. See `apps/desktop-avalonia/packaging/windows/README.md`.

Native macOS and GNU Linux baseline packaging source is implemented under `scripts/package-macos.sh` and `scripts/package-linux.sh`. macOS produces an app/DMG with synchronized project/bundle versions and optional Developer ID/hardened-runtime signing plus keychain-profile notarization. Linux produces Debian/portable archives; dpkg owns the absolute launcher, desktop/protocol/icon integration and removal. Both preserve user data and managed update state, include .NET/Rust and the built-in managed CEF binding, exclude native Chromium and the CLI, require matching native hosts and create no trusted update receipt. The manual native packaging workflow defines ARM64/x64 jobs for both OSes without publishing releases. Only static Windows checks have run; native build/signing/install/runtime conformance remains unverified. See `apps/desktop-avalonia/packaging/README.md` and `.agents/features/unix-desktop-packaging/README.md`.

Avalonia XAML and C# view models own presentation, navigation, and transient interaction state. They consume agent DTOs and live events through the SDK facade. They never open SQLite, contact model providers, or invoke operation modules. Project file browsing remains SDK-owned. Desktop Source Control invokes installed system Git for bounded read-only repository status/diffs. The local Terminal drawer is also client-owned and launches interactive PTY/ConPTY sessions through RoyalTerminal. Settings configures independent global Agent and Terminal shells through the Rust SDK. Desktop owns shell discovery, selection, bounded executable probes, and explicit on-demand PowerShell 7 installation. It supplies resolved launch facts through the SDK configuration path; Rust validates their structure and persists them in SQLite. The agent snapshots the host-supplied facts and only executes shell tool calls; it never selects, probes, downloads, or installs an interpreter. The client retains ownership of interactive terminal processes. These shells use normal user authority, remain independent from Agent sessions and approvals, and have no checkpoint or undo relationship. Git availability and UI state are client-owned; missing Git hides Source Control. The agent and SDK expose no dedicated Git inspection or interactive Terminal session methods, and stored file versions and turn diffs remain Rust-owned.

The CLI is a line-oriented native Rust client under `apps/cli`. It owns administrative, session-administration, and one-shot-turn argument parsing, text/JSONL adaptation, typed event rendering, credential terminal input, interrupt handling, exit status, and explicit SDK lifecycle. `run` opens a project and creates a primary session; `session resume` reopens an existing primary session and adds one turn using durable history. Both establish atomic watch before submission, consume the typed event stream, drain queued terminal events, and request SDK cancellation on interrupt. Resume queries typed pending approval/question state and fails closed rather than bypassing it. Session list/archive call the typed SDK facade and do not interpret or mutate persistence directly. The CLI supplies shell launch facts as a host when a preference has no Desktop-validated descriptor; it does not install or probe shells. The CLI calls `AsyncAgentSdk` with a typed host capability ceiling that disables Browser and Computer Use without changing shared settings. It never calls the C ABI, opens SQLite, contacts providers, invokes operation modules, or implements policy. Interactive chat and interactive approval/question prompts remain unimplemented. Its normative design is `contracts/cli.md`.

The Avalonia desktop remains the implemented Phase 1 reference client. Remote control is implemented: the `suncode-remote` crate under `agent/crates/remote` keeps an outbound-only Desktop connection to the Java Spring Boot relay under `apps/remote-server`. The SDK supplies an agent-backed host adapter for scoped dispatch and projections, and a paired Kotlin Multiplatform mobile client drives sessions through that relay under `contracts/remote-control/`. The relay is not an agent, policy, provider, or SQLite authority; every remote operation still goes through the Rust agent authority path. TUI, Web, and IDE clients remain deferred.

### 3.2 Rust agent

The Rust agent packages own:

- built-in model provider integrations and canonical provider messages
- context construction, turn scheduling, budgets, cancellation, and the agent loop
- tool registration, policy evaluation, and durable approvals
- harness services used by the typed SDK facade
- SQLite initialization, transactions, projections, settings, and local event streams through the database package
- provider credentials and model catalog through SQLite-owned LLM provider/model records
- global, project, and session configuration through the unified `configuration` table
- project boundary checks and machine-affecting operations
- Rust-owned language-server catalog definitions plus project-scoped configuration, lifecycle, document synchronization, and bounded semantic queries
- project-scoped Browser Use CDP sessions, control handoff, policy enforcement, and artifact promotion
- first-party Computer Use enablement, display-frame lifetime, approval, emergency stop, and transient screenshot handling
- stored file versions, turn diffs, managed artifacts, and operation reconciliation

Provider and orchestration modules cannot perform project operations directly. They construct typed operation requests which pass through policy and the agent operation dispatcher.

### 3.3 LLM providers

Shared conversation data (`Message`, `ContentPart`, `ToolCall`, `Usage`, `ToolDefinition`) is defined once in `suncode-types`, which depends only on serde; a type belongs there only when it is pure data used by at least two crates. `suncode-llm` and `suncode-data` re-export these types. The `suncode-llm` package owns tool schemas, completion results, provider errors, model metadata, model routing, and OpenAI-compatible HTTP/SSE behavior. It has no database, agent-core, SDK, desktop, or machine-operation dependency. The Rust SDK facade loads the seeded or custom database catalog, converts its rows into LLM descriptors, and supplies credentials through a private Rust-owned resolver at the agent composition boundary. `suncode-secrets` owns platform credential-store access; there is no application-wide key or file fallback.

The registry accepts trusted in-process Rust implementations of `LlmProvider` with owned provider and model identifiers. Enterprise OpenAI-compatible gateways can use the built-in adapter with a custom endpoint; other trusted integrations can implement the trait. Rust hosts can extend the built-in registry during `AgentSdk` construction. This is library composition inside the host process, not dynamic plugin loading or an isolation boundary.

### 3.4 Tools

Tools are narrow Rust modules in the `suncode-tool` package inside the agent. The package owns the built-in model-facing tool catalog and canonical path validation, bounded reads/searches, mutations, process execution, checkpoint payloads, artifacts, and operation journal records. It does not own provider semantics, conversation state, UI DTOs, or policy grants. Agent core converts the package's neutral tool definitions to provider request DTOs and remains responsible for policy, approval, orchestration, and conversation-only tool handling.

This internal boundary is for auditability and testing. It is not a child-process security boundary.

### 3.5 Browser Use CDP client

The Browser Use boundary is a CEF Chromium instance initialized by the Avalonia client with a fixed localhost remote debugging port. Rust uses `chromiumoxide` for CDP transport and owns target discovery, request timeouts, policy, approvals, and audited tool calls. The client owns CEF startup, windows, resources, and profiles. Page content remains untrusted and cannot authorize operations.

Rust owns CDP attachment, per-project call serialization, cancellation, and tool errors; Avalonia owns CEF and its Chromium process lifetime. All desktop browser code lives under `apps/desktop-avalonia/`. Its managed CEF binding is compiled into the desktop application, and compatible Chromium is installed explicitly through Settings using pinned NuGet package SHA-256 values. Default builds and baseline installers exclude the Chromium runtime. Each Browser Use call uses the existing Browser Host request before reusing its CDP session. Avalonia owns component inspection, installation, SHA-256 verification, native CEF startup and installation guidance. Rust consumes only the host request result and CDP operations. External macOS Framework loading remains unsupported by the current binding. This is an auditable ownership boundary, not an OS sandbox; see `features/browser-use/README.md`.

## 4. Agent Lifecycle

One agent instance exists per data directory. Its host process acquires a single-instance lock, opens and initializes the current SQLite schema, reconciles interrupted local work, and retains the SDK handle until shutdown. Explicit shutdown consumes the Rust facade, rejects new turn and continuation admission, cancels active turns, clears queued input, releases Computer Use input, drains Browser workers, MCP connections, and language-server clients, waits a bounded five seconds for active turns, closes event subscribers, and finally releases SQLite ownership and the data-directory lock. The blocking adapter keeps its executor alive while awaiting the same cleanup; native close invokes that adapter. Ordinary Rust drop remains a non-graceful fallback. The agent does not bind a client-facing socket, create an agent credential, or publish an endpoint discovery record.

The Rust core contains one immutable catalog of six built-in specialist definitions. A primary session may invoke the core-owned `delegate_agent` conversation tool, which creates one linked child session and a durable invocation correlation. Child sessions inherit project, model, and reasoning effort, intersect their role allowlist with the parent and host tool ceilings, revalidate every tool call, cannot use MCP or `question`, and cannot delegate again. They are inspection and authority surfaces for SDK clients, not independent user conversations. Parent cancellation propagates to an active child; pending child approvals resume through the ordinary durable approval path.

The Avalonia client embeds and opens the agent through the explicit runtime-owning blocking adapter, atomically obtains a session snapshot plus dormant stream, applies the snapshot and auxiliary presentation state, then explicitly starts callback delivery. Native Rust hosts instead use the runtime-free `AsyncAgentSdk` on their own Tokio executor. Core routes non-exhaustive typed events through bounded session-scoped streams; the Rust SDK implements the standard `Stream` and `FusedStream` contracts in addition to direct receive methods, while the C binding owns dormant handle activation, callback-thread, and JSON-envelope adaptation for Avalonia. Normal Rust stream closure returns `None`; lag returns one typed error and terminates so the host can establish a fresh atomic watch. Rust `watch_session` registers a stream and reads its snapshot under the same per-session in-memory gate used by event projection and publication, so a notification cannot fall between the two views; clients still apply events idempotently because some normalized lifecycle writes precede notification projection. Stale or failed desktop loads dispose their dormant handle before callback activation. A lagged subscription or reconnect repeats the atomic watch flow and never treats client cache as authoritative. A second process cannot attach to an active agent. `ADR-20260923-desktop-notification-activation-ipc` adds a separate desktop-only local activation channel for notification clicks and secondary-process handoff. It uses a current-user Named Pipe on Windows or a user-only Unix Domain Socket on macOS/Linux, carries bounded navigation intent only, and never proxies the SDK.

## 5. SDK Contract

Phase 1 keeps the embedded SDK contract in `contracts/agent-sdk/`. C# calls named methods through the stable C ABI using P/Invoke. The approved CLI calls the async Rust facade directly and adapts typed DTOs/events to the terminal contract in `contracts/cli.md`. Future TypeScript and Python packages wrap the same Rust facade through native bindings. DTOs are hand-implemented in Rust and each host language and verified by focused contract tests. Contract generation is prohibited.

Mutating calls carry idempotency keys where replay could duplicate work. Session snapshots read normalized tables directly. Subscriptions deliver live in-memory events only; if a subscriber lags, it receives `resync.required` and reloads a snapshot.

## 6. Provider Boundary

The seeded providers are DeepSeek, Qwen, Zhipu GLM, OpenAI, Kimi, Claude, Gemini, xAI, MiniMax, Meta, Xiaomi MiMo, and Tencent Hunyuan. The [seeded database catalog](features/providers-and-models/README.md) records exact model IDs and limits. Tencent uses the official `https://api.hunyuan.cloud.tencent.com/v1` endpoint and the built-in Chat Completions SSE adapter for the Hy4 family. Custom persisted provider/model rows and trusted in-process Rust registrations are supported composition paths; current clients expose no catalog creation/removal API. One trusted adapter serves each provider, while each model route supplies its own vendor wire model. Computer Use uses stable provider-neutral `computer_*` function tools and requires function calling, vision, and multimodal function-result support; Claude's native client toolset is an optional optimization. Providers using the OpenAI-compatible adapter use the Responses wire contract (`/responses`, typed items, and semantic SSE events), while Tencent Hunyuan uses `/chat/completions` and Chat Completions SSE. Vendor request and streaming response shapes remain inside `suncode-llm`. Clients receive canonical messages, tool activity, usage, and redacted errors only.

Provider API keys use system credential storage exclusively through macOS Keychain, Windows Credential Manager, or Linux Secret Service. SQLite stores the fixed `keychain` mode, UUID reference, and mask. The existing nullable `llm_model_provider.api_key` column is reserved and receives only NULL. Partial updates roll back. Keychain failures are surfaced as missing, locked, denied, or unavailable and never silently downgrade. Provider endpoints and required `adapter_type` values are read from `llm_model_provider`; model request codes, context lengths, auto-compaction thresholds, output limits, capability flags, and enabled/order state are read from `llm_model`. Seeded adapters are `openai`, `chat_completions`, and `anthropic`; custom providers select an adapter implemented by `suncode-llm`. Credential values never enter protocol responses, events, or logs. Desktop, CLI, and persisted provider resolution ignore API-key environment variables. Global `verify_https_certificates` defaults to `true` and controls server certificate-chain and hostname verification for built-in provider and WebFetch HTTPS requests. Disabling it is an explicit insecure mode equivalent to `curl -k`; it does not weaken other authority or URL controls.

Global proxy configuration is stored in the unified `configuration` table and applies to every SunCode-owned HTTP client: built-in and persisted OpenAI-compatible providers, WebFetch, and remote Streamable HTTP MCP connections. Modes are no proxy, supported system proxy discovery, and custom HTTP/HTTPS proxy with Basic credentials and bypass rules. PAC, SOCKS, local MCP child-process traffic, and trusted third-party provider internals are outside this guarantee. `proxy_password` follows the current plaintext SQLite policy but is removed from settings read projections, which expose only `proxy_password_configured`.

Browser Use is outside this guarantee: CEF is host-owned and uses its default network configuration, not SunCode proxy settings. Chromium retains its normal certificate verification and never inherits `verify_https_certificates=false`; SunCode does not bypass browser HTTPS interstitials. Custom trust-file support for Chromium is outside the first Browser Use delivery.

## 7. Persistence

Rust is the only database owner. Avalonia, providers, and future extensions never open the database.

SQLite keeps separate durable concerns:

- normalized authority and operation outcomes in the owning session/tool rows
- normalized rows in `project`, `session`, turn, model-call, tool-use, message, approval, and turn-change tables
- durable `session_subagent_invocation` rows correlating parent turn/tool calls with child sessions and their terminal or approval-suspended outcome
- ephemeral live streaming deltas that are broadcast to connected clients but not retained
- durable turn admission and approval continuation
- scoped settings and provider-key references

The Phase 1 database has one current 17-table schema at `SCHEMA_VERSION = 1`, recorded in `PRAGMA user_version` (ADR-20261107-current-sqlite-storage). Startup accepts the exact version or version `0` with zero application tables. Other versions return `database_schema_incompatible`. The `suncode-database` package owns schema/data manifests and file setup, while `suncode-data` owns Diesel connections, ORM declarations, persistence DTOs, and operations. Initialization checks version admission, executes schema scripts, validates the exact application table-name manifest, applies seeds, and writes the version in one transaction. Schema changes require a version bump. Current-version seed updates retain their own idempotent data-update rules. `project` is the project identity table, `project_dependency` stores registered additional working roots, and `language_server` stores project-scoped desired local-stdio definitions while project runtime state remains memory-only. `session` is the conversation root; `session_subagent_invocation` correlates primary turns with delegated child sessions; `session_turn` is the single turn/submission/recovery record; `session_turn_todo` is the authoritative current todo projection keyed by turn and ordinal; `session_call` stores each LLM request plus independently nullable provider HTTP request and response-object identifiers; `session_tool_use` exclusively stores tool requests/results and state; and `session_message` stores user, assistant, and thinking messages. Provider context derives transient tool-role messages from succeeded tool-use rows. `configuration` owns global/project/session key-value overlays, including global logging policy. Human-readable messages are ordered by timestamp. Agent event payloads are not duplicated in SQLite; SDK snapshots read normalized rows and live subscribers resync after lag.

## 8. Authority Model

Every tool call is validated, assigned a declared risk, evaluated by policy, and audited before execution. Read-only project inspection is allowed by the interactive default. Writes, process execution, network use outside the configured provider, secret access, destructive operations, and external paths require an explicit grant or user approval. Non-interactive execution fails closed without a matching profile grant.

Built-in agent tool lists are capability ceilings, not authority grants. Child calls still pass the same validation, project scope, policy, approval, audit, checkpoint, and operation dispatcher as primary calls. Unknown or disallowed tools fail before policy evaluation.

Approval precedes execution. Approval requests and suspended continuations are durable and single-use. A continuation keeps the original charged batch, next ordinal and remaining active time. Session Full Control is checked at each effect unless explicitly overridden by the host. A restart verifies the exact pending call and subsequent progress before resuming. In-flight effects without a reliable result require reconciliation.

Browser capability enablement is not browser authority. In the initial implementation, every Browser Use tool call requires interactive approval and is not bypassed by general Full Control; non-interactive calls fail closed. Page content is untrusted and cannot authorize an operation. Fine-grained origin/action classification and preflight descriptors remain delivery work before lower-risk observations can use narrower policy. Browser changes to external systems and browser profiles are not covered by filesystem undo.

Computer capability enablement is not desktop authority. Observation-only Computer Use actions may follow the interactive default, while any input-producing batch requires one interactive approval and is not bypassed by general Full Control. Non-interactive Computer Use fails closed. On-screen content is untrusted and cannot authorize an operation. Emergency stop disables the capability, cooperatively cancels active work, releases held input, and requires explicit re-enablement. Screenshots are stored as Rust-generated PNG artifacts under the application data directory and are also transient provider context; model input never selects the artifact path, and external application changes are not covered by filesystem undo.

## 9. Reversibility and Recovery

`write`, `edit`, and `delete` capture content-addressed file versions and project their first-touch baseline and latest version into `session_turn_change`. Per-turn net changes and computed hunks are exposed through session snapshots and `turn_diff`, with 30-day retention. The current SDK exposes file-change review through these projections. Process operations report the isolation actually enforced on the current platform; filtered environment or project-scoped working directory must never be described as network or OS sandboxing.

Delegated child mutations produce change rows scoped to the child session and turn. Each child turn has its own diff projection.

Process execution has two explicit semantics: structured program-plus-argv execution never invokes a shell implicitly, while shell-script execution selects the documented host dialect (Windows PowerShell on Windows and POSIX `sh` on macOS/Linux). Both pass through the same policy and audited dispatcher. Shell syntax is platform-specific and is never translated between dialects.

Registered project dependencies are additional working directories governed by the same session policy as the main project. Rust canonicalizes their roots, advertises real paths to the model, and resolves absolute paths or legacy `dependency:<id>/...` aliases for built-in file operations and process working directories. Main-project-relative paths and omitted process working directories retain the main root as their default. Dependency mutations retain their own content-addressed versions and dependency-qualified turn-change keys. Shell command text uses real filesystem paths and is passed intact to the host shell. Source Control and language-server lifecycle remain scoped to the main project. The current SDK exposes version/diff review; a public file undo operation is not implemented.

Startup marks non-recoverable in-memory turn execution interrupted, discovers admitted submissions and suspended approvals, and reconciles operation journal entries. Unknown completion remains visible and requires safe reconciliation.

## 10. Repository Layout

```text
apps/desktop-avalonia/    .NET 10 Avalonia desktop client
apps/cli/                 native Rust CLI administration and one-shot turn client
contracts/                hand-written protocols and contract documentation
agent/crates/core/      `suncode-core` harness: `AgentRuntime` (sessions, submission, lifecycle, shared runtimes) and the per-turn `TurnLoop` (model requests, tool routing, compaction, resumption), which sees only `TurnServices` and a `ChildTurns` delegation handle, plus policy, approval, event emission, and prompt assembly
agent/crates/events/    `suncode-events` session event payloads, per-session event hub, and attention hub
agent/crates/agents/    `suncode-agents` definitions for the primary and specialist agents: identity, shared workflow and role prompts, compaction instructions, tool scope, and capabilities
agent/crates/config/    Rust-owned bootstrap configuration, runtime policy resolution, and the persisted settings schema with typed global, project, and session views
agent/crates/types/     `suncode-types` serde-only shared data: messages, tool calls, usage, and tool definitions
agent/crates/common/    shared Rust business errors and cross-crate contracts, including the std-only `tool` provider contract
agent/crates/http/      shared TLS trust and proxy settings for every outbound reqwest client (LLM providers, Remote, MCP, webfetch)
agent/crates/database/  backend-specific SQL resources and database setup
agent/crates/data/      Diesel ORM, persistence DTOs, and data operations
agent/crates/llm/       provider-neutral LLM contracts, catalog, registry, and adapters
agent/crates/tools/      `suncode-tool` package for built-in definitions and audited in-process machine operations
agent/crates/mcp/        bounded MCP client transports and the per-project MCP runtime: reconciliation, discovery, the `ToolProvider`, and result normalization
agent/crates/lsp/        bounded local-stdio LSP framing and the per-project language-server runtime: lifecycle, document sync, semantic requests, and the `ToolProvider`
agent/crates/browser/    Browser Use CDP client, per-project runtime, tool provider, and target lifecycle
agent/crates/documents/  normalized read-only PDF/Office parsers, bounded queries, and parse cache
agent/crates/computer/   Computer Use actions, serialized desktop execution, and the runtime and `ToolProvider` for `computer_*` tools
agent/crates/remote/     outbound Desktop remote-control transport and encryption
agent/crates/secrets/    operating-system credential-store boundary
sdks/rust/                typed Rust SDK facade over the agent harness
    sdks/c/                   stable C ABI/native library
    sdks/csharp/              typed managed SDK and native integration for Avalonia
sdks/                     native language binding packaging surfaces
.agents/                  durable product and engineering knowledge
website/                  public product information site; not an agent client
benchmarks/harbor/        optional Harbor / Terminal-Bench CLI adapter
```

The old `typescript/` packages and retired `rust/` workspace were migration sources and are removed from the production tree. Language SDK directories may contain placeholder documentation before implementation starts, but they must not pretend to ship a working package until one exists.

## 11. Dependency Rules

- Avalonia depends only on .NET/Avalonia and the native SDK contract.
- The CLI depends on `sdks/rust` plus terminal/argument/serialization libraries; it does not depend on C, C#, SQLite/data, provider, or operation crates.
- Native binding functions call typed agent services, never SQLite or provider wire types directly.
- Agent and provider modules call operations through the authorized dispatcher.
- The database crate does not depend on the agent core, Avalonia, native bindings, operations, or provider wire types.
- Cross-crate business failures use `suncode-common::BusinessError`; lower-level Diesel, HTTP, and OS errors are converted before crossing their owning crate boundary.
- The agent core depends on the database crate for durable state and persistence DTOs.
- The LLM crate does not depend on the database, agent core, SDK, desktop, or tools crates.
- The Rust SDK composition supplies credentials to the LLM crate through its provider-neutral resolver interface; the agent core supplies tool schemas through provider-neutral request DTOs.
- Tools do not depend on agent, provider, persistence projections, or client DTOs.
- No production TypeScript, Node.js, or Playwright path remains in Phase 1. Browser Use uses the CEF CDP endpoint owned by the desktop client.

## 12. Deferred Scope

The CLI still defers interactive `chat`, interactive approval/question continuation, TUI, CLI PTY, daemon/attach, Browser Use, Computer Use, shell-parent mutation, auto-update, and hosted modes as specified in `contracts/cli.md`. The broader product still defers TypeScript and Python package implementation, TUI/Web/IDE clients, general client-facing cross-process IPC and live-agent attach, executable or dynamically loaded provider plugins, MCP prompts/resources/OAuth, client creation/removal of custom provider and model catalog entries, hosted execution, collaboration, telemetry, filesystem indexing/watchers, Git mutations and remote operations, other VCS-aware semantic operations, arbitrary browser script execution, external browser profiles, non-Chromium browsers, and cross-platform OS sandbox profiles. The narrow desktop-only notification activation IPC is implemented as described in `specs/desktop-notifications.md`; it carries navigation intent and never proxies the agent SDK. Installed notification display and click conformance remains release verification on macOS, Windows, GNOME, and KDE. Settings may manage tools-only MCP servers over local stdio and remote Streamable HTTP through the Rust-owned SDK. Local MCP, LSP, Browser Use worker, and Chromium processes are lifecycle-contained and policy-mediated but are not OS-sandboxed; the client and approval surfaces state their authority and undo limitations explicitly. Desktop Terminal is a separate local client capability and does not change Agent or CLI process contracts.
