# Decision Index

Newest first. Historical context is retained only when it still explains a current constraint.

## ADR-20261221-turn-continuity

**Accepted on 2026-12-21**

The harness charges a model batch once and budgets active work across suspensions. Human waiting time is excluded. Each effect rechecks live session policy unless the host has explicitly overridden it. Delegated work inherits tool restrictions and keeps independent approval grants.

A durable approval records permission for the identified operation. Recovery verifies that the original exchange and pending call still match. It may dispatch an untouched call or reuse a recorded outcome when no later work has begun. If later work has begun, the stale snapshot is retired. An operation interrupted during execution is marked `unknown_completion`. This can require manual reconciliation after a crash and protects against repeated shell, browser and external effects.

## ADR-20261114-no-manual-turn-retry-ui

- Date: 2026-11-14
- Status: Accepted
- Context: Desktop, Web, and the design system exposed a Retry turn action on failed turns, and Desktop also had a Retry Last Turn menu item. Core already retries temporary provider failures automatically, and sending a new message continues the session from the same persisted context, so the extra action duplicated the composer.
- Decision: Clients do not expose a manual turn-retry action. A failed turn shows its failure summary and request details; the user continues by sending a new message. The SDK `retry_last_turn` method, its C/C# bindings, and the remote-control `retry` operation remain as programmatic APIs.
- Consequences: Failed-turn UI is simpler and has no separate retry state. Removing the SDK and protocol surface would be a separate contract change.
- Details: `DESIGN.md` Review failure navigation, `contracts/agent-sdk/README.md`

## ADR-20261113-editable-project-dependencies

- Date: 2026-11-13
- Status: Accepted
- Context: Related repositories need coordinated edits and builds in one session. Opaque dependency aliases cannot be consumed by ordinary shell commands and build tools.
- Decision: Treat registered dependencies as additional working directories under the main project's existing session policy. Expose canonical roots to the model and real paths in dependency tool results. Accept legacy aliases in structured file paths and process workdirs. Resolve the selected root before the existing audited dispatcher and pass command text intact to the host shell. Retain registration IDs and qualify dependency checkpoint/change keys with those IDs.
- Consequences: Existing registrations gain the same approval-gated editing and process behavior as the main root, including session Full Control. Default cwd and relative paths remain main-root based. Root and nested repository instructions carry their own directory scope. No schema or ABI change is required. Git inspection and language-server lifecycle remain main-project scoped. Processes retain their actual OS authority; the feature adds no OS isolation. Existing file version/diff review covers dependency mutations, while a public file undo operation remains unimplemented.
- Supersedes: ADR-20260822-read-only-project-dependencies.
- Details: `features/editable-dependencies/README.md`, `contracts/agent-sdk/README.md`, `contracts/persistence.md`.

## ADR-20261111-edit-reliability

- Date: 2026-11-11
- Status: Accepted
- Context: Exact edits needed clearer malformed-call handling, preservation of mixed line endings, reliable publication, actionable results, observation hints, and bounded support for larger and UTF-16LE files.
- Decision: Keep original-file exact matching and mutually exclusive single/batch calls. Normalize newline matching while preserving untouched bytes and corresponding replacement endings. Stage and sync writes, serialize built-in mutations, recheck the baseline before atomic publication, and preserve access permissions. Windows uses handle-based POSIX rename semantics for existing files. Keep the 1 MiB write output limit and allow 16 MiB edit sources/results. Derive advisory read-state notices from the current conversation's successful built-in results, without making historical reads mandatory.
- Consequences: Conflicts and successful edits have bounded structured feedback. UTF-16LE reads/diffs decode text while content digests remain raw-byte hashes. No database or ABI changes are required. Atomic publication prevents partial file visibility; it does not eliminate races with external programs, preserve all filesystem metadata, or guarantee power-loss durability. Native Unix conformance remains unverified.
- Details: `specs/rust-core-phase-1.md`, `features/rust-core-phase-1/README.md`, `agent/crates/tools/src/edit.rs`, `agent/crates/tools/src/write.rs`, `agent/crates/core/src/agent/support/file_observations.rs`.

## ADR-20261109-browser-component

- Date: 2026-11-09
- Status: Accepted
- Context: The CEF build flag excluded the browser binding and UI from baseline builds, preventing installation-time enablement.
- Decision: Compile the managed CEF binding directly into `apps/desktop-avalonia/`, with browser host, views and installation code owned by that project. Desktop explicitly installs compatible Chromium from NuGet.org or Huawei Cloud, verifies the same application-pinned SHA-256, stages immutable payloads, and switches an atomic activation pointer. Every browser call reuses the existing Browser Host request to prepare its page, including cached CDP sessions. Avalonia owns component checks and CEF management; Rust owns CDP connections and operations.
- Consequences: Builds need no local CefGlue checkout or Chromium payload. Loaded native versions require application restart before replacement. SDK/tool execution never installs components. Existing approvals, project profiles, and CDP ownership remain Rust-owned. The current binding cannot activate external macOS Framework resources and reports unsupported. Windows x64 has isolated native-host checks; Linux and ARM64 require native conformance.
- Amendment (2026-11-10): The user requested direct Desktop integration. The initially separated adapter/abstraction projects and dynamic assembly loading were removed. Managed binding dependencies ship as ordinary Desktop dependencies. The subsequent ownership correction removes the added component-availability callback and installation-state propagation from Rust and all bindings, retaining ABI 28 and the existing Browser Host interface.
- Details: `contracts/browser-cdp.md`, `apps/desktop-avalonia/Infrastructure/Browser/`, `apps/desktop-avalonia/Infrastructure/CefPreviewRuntime.cs`.

## ADR-20261108-file-tool-preconditions

- Date: 2026-11-08
- Status: Accepted
- Context: Model-facing file mutations required the complete previous file as Base64. This added file-sized arguments to targeted edits and conflicted with bounded reads.
- Decision: Match `edit` against current exact text, requiring unique matches unless `replaceAll` is explicit. Use `expected_sha256` for full-file overwrites and deletions. Return full-file `sha256` from complete-source reads and successful writes or edits. Keep the shared Rust mutation path and content-addressed version capture.
- Consequences: Local edits can follow partial reads and preserve changes outside their matching text. Overwrites and deletions retain whole-file conflict checks with fixed-size arguments. Tool JSON uses the current contract directly without legacy argument conversion or database schema changes.
- Details: `specs/rust-core-phase-1.md`, `agent/crates/tools/`, `agent/crates/agents/src/prompt.rs`

## ADR-20261107-current-sqlite-storage

- Date: 2026-11-07
- Status: Implemented. Focused checks pass, with five legacy data-layer test expectations still requiring alignment.
- Supersedes: The migration-runner and legacy conversion behavior in ADR-20261013-sqlite-user-version-migrations, plus earlier checkpoint-table and undo-manifest storage descriptions.
- Context: Current initialization uses exact schema-version admission, and turn-level diff storage has replaced the former checkpoint tables. The contracts still described ordered migrations, 18 tables, and checkpoint restore methods.
- Decision: Keep `SCHEMA_VERSION = 1` for the current 17-table schema. Accept the exact stored `PRAGMA user_version`, or version `0` with zero application tables. Reject every other version as `database_schema_incompatible`. Apply schema scripts, validate the table-name manifest, seed data, and record the version in one transaction. Bump the version for schema changes. Rust owns relationship validation and cleanup with SQLite foreign-key enforcement disabled. Store per-turn net file changes in `session_turn_change`, with content-addressed gzip versions outside SQLite and 30-day retention. Expose snapshot `changes` and SDK `turn_diff` for review.
- Consequences: An incompatible database requires an explicit reset or a new data directory. Same-version reopening applies idempotent schema/seed scripts and preserves existing table definitions. Compatibility validation covers version and table names. Parent and child changes remain separately scoped. Legacy migration tests and their earlier error wording are recorded as verification gaps.
- Details: `contracts/sqlite-schema.md`, `contracts/persistence.md`, `features/persistence-phase-1/`, `agent/crates/data/src/store.rs`, `agent/crates/data/src/operations/session_turn_change.rs`, `sdks/rust/src/facade/turn_diff.rs`

## ADR-20261103-markdown-mermaid-svg

- Date: 2026-11-03
- Status: Accepted
- Context: LiveMarkdown 2.5.1's native Mermaid presenter depends on Mermaider 0.8 internals and implements a limited set of graph types. It rejects valid Gantt headers. Upgrading Mermaider alone breaks those private API calls, including the removed `StrictModeOptions` type.
- Decision: Keep LiveMarkdown's Markdown parsing and pan/zoom control, use Mermaider 0.15.1's public sanitized SVG API for all diagrams, and display the result through the desktop's existing Skia SVG control. Materialize the generated theme expressions for that renderer and preserve copyable source, streaming behavior and unscaled error diagnostics.
- Consequences: Diagram coverage follows the pinned public renderer instead of a second hand-maintained native implementation. No browser/JavaScript runtime or new agent authority is introduced. Existing graph types, Gantt syntax, theme expressions, resource disposal and source access require focused regression coverage; complete Mermaid.js parity is not claimed.
- Details: `.agents/features/markdown-rendering/README.md`, `DESIGN.md`

## ADR-20261103-unix-desktop-packaging

- Date: 2026-11-03
- Status: Accepted; packaging source and static checks complete, native execution unverified
- Context: Desktop has macOS app-bundle and Linux directory publishing, but lacks distributable DMG/Debian/portable entry points, synchronized bundle versions and a package-owned Linux launcher/integration path.
- Decision: Add native Bash entry points for macOS app/DMG and GNU Linux Debian/tar.gz, with project-owned version metadata, matching native Rust/.NET architecture checks and version-scoped artifacts. Finder and the Debian package manager own installation/removal. Offer Developer ID/hardened-runtime signing and keychain-profile notarization, retaining ad hoc local macOS builds. Derive Debian ABI dependencies from ELF files and declare dynamic prerequisites explicitly. Provide manual native build CI for both architectures.
- Consequences: No application-owned installer UI, cross-compilation, universal/musl package, RPM/AppImage, CLI/CEF bundling or automatic public release is added. User data and managed component pointers remain outside package ownership, and trusted initial updater enrollment remains separate work. Static Windows checks do not establish native build, signing, OS compatibility or installed conformance.
- Details: `apps/desktop-avalonia/packaging/README.md`, `.agents/features/unix-desktop-packaging/README.md`, `DESIGN.md`

## ADR-20261103-windows-inno-installer

- Date: 2026-11-03
- Status: Accepted; x64 packaging and isolated lifecycle verified; signed distribution and managed enrollment pending
- Context: Windows publishing produces a self-contained directory but no Desktop installer. Rust also imports the Visual C++ CRT, which is not supplied by self-contained .NET publishing.
- Decision: Package that directory and the matching app-local redistributable CRT into one offline Inno Setup executable. Inno owns current-user installation, shortcuts/protocol registration and uninstall, with stable identity, downgrade/architecture checks and user-data preservation. Keep native binaries separate after installation. Use Inno's standard platform-owned wizard rather than a custom Avalonia/React installation UI.
- Consequences: The existing native build must match the .NET RID; ARM64 remains unverified. CEF and CLI stay outside this installer. Inno does not replace the component updater, inspect SQLite, infer trusted receipts or reset active managed payloads. Authenticode, trusted initial receipts, clean-machine and visual OS conformance remain release work.
- Details: `apps/desktop-avalonia/packaging/windows/README.md`, `.agents/features/windows-installer/README.md`

## ADR-20261101-desktop-component-update-catalog

- Date: 2026-11-01
- Status: Accepted; client and website publication tooling implemented, catalog checks enabled; real-package installation conformance pending
- Context: Desktop and the native Agent SDK should release independently so a change to one does not require downloading the other. Updates must remain available when the SDK cannot load, and the current C# binding requires an exact C ABI.
- Decision: Define a public, static-hostable HTTPS catalog in OpenAPI 3.2.1 under `contracts/updates/`. Avalonia C# owns checking, signature/freshness verification, local comparison, and one coordinated update plan for two independent full component packages. Installed versions and device identity are not sent. Signed metadata carries exact tested version pairs, ABI identity, immutable package hashes/sizes, and localized notes. Updates require an explicit download and restart; no Rust update endpoint or C# database access is added.
- Consequences: Catalog verification and SDK repair cannot depend on SDK startup. Same ABI alone does not establish compatibility. Cached catalogs retain signed expiry and monotonic publication checks. C# stages immutable version directories and commits one paired installation pointer only after pre-database identity checks; the original installation remains a launcher. Recovery before commit preserves the old pointer, while committed activation never promises database downgrade or data restoration. The website implements catalog hosting and offline signed publication from real archives. Client and publication tooling have focused tests; deployed signed releases, trusted initial-installer receipts, and installed OS conformance remain release work. Website deployment contains public catalogs and immutable archives only; the private key remains outside the repository and runtime. CLI auto-update remains deferred.
- Details: `contracts/updates/README.md`, `contracts/updates/updates.openapi.yaml`, `DESIGN.md` Updates specification, `.agents/features/desktop-component-updates/README.md`

## ADR-20261031-windows-conpty-standard-handles

- Date: 2026-10-31
- Status: Accepted and implemented; Windows 10 integration verified
- Context: RoyalTerminal 0.7.0 starts ConPTY children without explicit standard-handle initialization. On Windows 10, shells can retain the parent's handles, leaving the embedded terminal blank and unable to accept input. The same failure reproduces with PowerShell 7 and cmd, independently of shell discovery or profiles. No corrected official package is available.
- Decision: Override only the Windows PTY package with a client-local source project retaining the upstream 0.7.0 package/assembly identity and MIT license. Pin the original package's source commit and set `STARTF_USESTDHANDLES` with null handles before process creation. Keep the existing RoyalTerminal factory, Avalonia control, Unix backend, and interactive arguments.
- Consequences: The two upstream source files and license are maintained under Desktop ThirdParty until an official release passes the Windows regression tests. Do not patch the NuGet cache, change process-global handles, enable broad handle inheritance, or require PowerShell reinstallation. Windows 10 integration covers both shell versions and the production terminal control; Windows 11/ARM64 and release packaging remain unverified.
- Amendment 2026-11-07. The dependency upgrade rebases the source backend and package/assembly identity to RoyalTerminal 0.7.2. That upstream release includes the standard-handle correction and safe pseudoconsole lifetime management. The source integration remains pending Windows verification against the official package.
- Details: `apps/desktop-avalonia/ThirdParty/RoyalTerminal.Pty.Windows/README.md`, `specs/shell-settings.md`

## ADR-20261031-independent-shell-configuration

- Date: 2026-10-31
- Status: Accepted and implemented; Windows conformance pending
- Context: Bundled PowerShell enlarges Windows publishing and fixes the Agent to one interpreter, while the new desktop Terminal has an independent interactive process lifecycle. Users need separate choices and optional PowerShell 7 setup.
- Decision: Persist global Agent and Terminal shell preferences through the Rust SDK. Default Windows to its system Windows PowerShell, remove the bundled runtime and Node packaging scripts, and offer explicit verified user-level PowerShell 7 installation. Desktop owns shell selection, bounded probes, installer lifecycle, architecture selection, and download/extraction. Rust only validates configuration structure, persists preferences and host-supplied launch facts in SQLite, and atomically updates both settings when requested. Avalonia/RoyalTerminal continues to own interactive PTY processes. This supersedes the initial Rust-owned setup implementation. Agent continuations capture interpreter identity and model-visible version for approval/recovery consistency.
- Consequences: ABI 27 replaces the initial ABI 26 check/install methods with persistence-only shell preferences and a trusted-host download-network settings accessor. No interactive Terminal session APIs or database tables are added. New turns and new/restarted tabs adopt changes; existing turns/tabs retain their interpreter. Invalid configured shells fail explicitly. The installer does not modify system PATH, and installation/interactive effects are outside project undo. Native Windows x64/ARM64 installation and ConPTY conformance remain release checks.
- Details: `features/shell-settings/`, `specs/shell-settings.md`, `contracts/agent-sdk/README.md`, `DESIGN.md`

## ADR-20261031-desktop-owned-terminal

- Date: 2026-10-31
- Status: Accepted and implemented
- Context: The Avalonia Workspace needs an interactive local terminal, while the Rust Agent process tool intentionally remains a bounded, approval-aware, non-interactive operation. Binding a user shell to Agent sessions would mix client presentation with Agent authority and undo semantics.
- Decision: Add a desktop-owned Terminal bottom drawer using RoyalTerminal 0.7.0 with managed VT and local PTY/ConPTY transports. Each tab owns one shell process rooted at the opened project. Tabs, input/output, resize, restart, selection, and cleanup remain in the Avalonia client. The drawer is mutually exclusive with existing bottom drawers; hiding it keeps sessions alive, tab/project close stops them. Terminal PTY input/output and process lifetime do not use the SDK, C ABI, SQLite, Agent policy, approvals, checkpoints, or undo. Shell preferences and host-supplied launch facts are persisted by the SDK, while setup is Desktop-owned, as refined by ADR-20261031-independent-shell-configuration.
- Consequences: Avalonia depends on RoyalTerminal and Avalonia 12.1.3. Shells run with normal user authority and must be described as outside SunCode's Agent undo boundary. Terminal tab and shell smoke validation remains platform-specific across macOS, Windows, and Linux.
- Details: `apps/desktop-avalonia/Views/ProjectWorkspace/Terminal/`, `apps/desktop-avalonia/ViewModels/Workspace/TerminalViewModel.cs`, `DESIGN.md`

## ADR-20261023-computer-accessibility-tree

- Date: 2026-10-23
- Status: Accepted; Windows and Linux conformance pending
- Context: Computer Use was purely visual. Models inferred every control from pixels, even though each desktop platform already publishes semantic roles, names, values, states, and bounds.
- Decision: Add one read-only `computer_accessibility_tree` observation tool backed by a separate `AccessibilityBackend` trait in `suncode-computer`, with hand-written macOS AX, Windows UI Automation, and Linux AT-SPI2 collectors over crates already in the lockfile (`core-foundation`, `windows`, `dbus`). Boxes map into the latest screenshot's pixels so input stays on the existing coordinate tools; no semantic element actions or durable element handles. Collection copies the frame under a short lock, then runs without the executor lock so a hung target never blocks takeover or emergency stop; the result is discarded if the frame changes. The outline is transient provider context marked by a fixed first line, which core uses to redact it from compaction checkpoints, approval continuations, and older provider turns.
- Consequences: Models get a cheaper, more precise way to find targets and read text, but tree quality depends on each application, so screenshots remain primary. There is no new permission prompt: macOS shares the input control trust, and SunCode never toggles the Linux accessibility bus. The marker-based redaction is a convention between `suncode-computer` and core rather than a typed content kind.
- Details: `features/computer-use/`, `contracts/agent-sdk/README.md`, `agent/crates/computer/src/accessibility/`

## ADR-20261108-system-only-provider-secrets

- Date: 2026-11-08
- Status: Accepted, implemented and focused-tested
- Supersedes: the provider-level plaintext choice in `ADR-20261018-provider-secret-storage`.
- Context: The user confirms this fresh system has no plaintext API keys and authorizes removing the storage choice.
- Decision: Persist provider API keys exclusively through `suncode-secrets`. Remove plaintext data resolution and saving, CLI storage selection, and Avalonia/specimen storage controls. Keep the database layout and existing keychain references. The reserved `api_key` column receives only NULL. Retain C ABI mode-aware symbols and redacted mode fields, accepting only `keychain`. The managed request takes provider and API key, and explicit retry checks actual OS access. No plaintext migration is included.
- Consequences: Linux needs a usable Secret Service in the logged-in user session. Locked, denied, unavailable, and missing-entry failures remain visible and preserve metadata. Real installed-platform authorization remains release verification. Other secret-bearing settings retain their current contracts.
- Details: `contracts/persistence.md`, `contracts/agent-sdk/README.md`, `contracts/cli.md`, `DESIGN.md`.

## ADR-20261018-provider-secret-storage

- Date: 2026-10-18
- Status: Superseded in part by `ADR-20261108-system-only-provider-secrets`
- Supersedes: `ADR-20260812-plaintext-provider-secrets` and the SQLite-only credential conclusions in `ADR-20260827-sqlite-only-provider-credentials`.
- Context: Provider API keys stored directly in SQLite were unnecessarily exposed to database readers and backups. The new system has no migration requirement and needs a cross-platform provider-level choice.
- Decision: Add `suncode-secrets` as the only platform credential-store boundary. New and unspecified provider credentials use the OS store: macOS Keychain, Windows Credential Manager, or Linux Secret Service. A provider may explicitly select `plaintext`, in which case the complete value is stored in SQLite. Keychain mode stores only a UUID reference and mask in SQLite; the modes are mutually exclusive. Save, mode changes, and removal use rollback across the two stores. SDK and client DTOs expose only mode, mask, source, and status; complete values remain in Rust memory for the provider request and are zeroized where owned by the secrets crate. Old schemas lacking credential columns are rejected as incompatible; no migration or ECC/master key is added.
- Consequences: OS keychain availability, user-session permissions, and same-user processes remain environmental risks. Linux headless environments may have no Secret Service. Plaintext mode is an explicit user choice and is visible as such. Installed-platform smoke tests and signing/entitlement verification remain release work.
- Details: `agent/crates/secrets/`, `contracts/persistence.md`, `contracts/sqlite-schema.md`, `features/providers-and-models/`

## ADR-20261017-project-language-server-catalog

- Date: 2026-10-17
- Status: Accepted
- Supersedes: The global user-created definition model in ADR-20260919-rust-owned-language-server-support
- Context: The generic executable, arguments, language IDs, initialization JSON, root markers, environment, and timeout form required users to understand each server's raw launch contract. Global arguments also caused project-specific state such as the jdtls data directory to be shared incorrectly.
- Decision: Rust owns an immutable catalog of supported language-server kinds, beginning with `jdtls`. Enablement and effective configuration are persisted per project. Each kind owns typed validation and launch construction; jdtls exposes executable, Java runtime, managed or custom data path, root markers, environment, and timeouts while Rust fixes Java language identity, initialization behavior, and `-data` arguments. The default managed path is unique under application data by stable project id. Legacy global free-form records remain database-compatible but are ignored by catalog listing and runtime selection.
- Consequences: Users no longer create, rename, or delete arbitrary LSP definitions. Each project owns an independent process, index, configuration, and runtime state. Adding another language server requires a Rust catalog adapter, typed SDK contract, design-system specimen, and corresponding Avalonia page rather than a new generic row.
- Details: `.agents/features/language-servers/`, `contracts/agent-sdk/README.md`, `DESIGN.md`, `agent/crates/core/src/agent/lsp.rs`, `sdks/rust/src/facade/language_servers.rs`

## ADR-20261016-core-and-agent-definitions

- Date: 2026-10-16
- Status: Accepted
- Amends: ADR naming the Rust crate `suncode-agent`
- Context: The harness crate held both the turn loop and the specialist catalog, and "primary agent" was inferred from an empty tool allowlist or a missing agent id. Several catalog fields (model, MCP, delegation policy) were display text that nothing enforced.
- Decision: Rename the harness package to `suncode-core`. Add `suncode-agents` for agent definitions with typed capabilities and an explicit primary definition. The core reads capabilities from the definition instead of inferring them. The C ABI keeps the `suncode_agent` library name and `suncode_agent_sdk_*` symbols.
- Consequences: New built-in agents are added in `suncode-agents` only. User-defined agents can later be another definition source; they must only narrow capabilities and stay subject to core policy. Prompts, tool catalogs, and the SDK agent list were verified byte-identical across the change.
- Details: `specs/built-in-subagents.md`, `agent/crates/agents/src/lib.rs`, `agent/crates/core/src/agent/system_prompt.rs`

## ADR-20261013-provider-request-retries

- Date: 2026-10-13
- Status: Accepted
- Context: A temporary provider failure ended an otherwise valid turn. Retrying a whole turn could repeat completed tools, while independent adapter retries would hide attempts and multiply the retry budget.
- Decision: Core retries one immutable agent-loop provider request at most four times (raised from two on 2026-11-14 when the manual retry UI was removed), with bounded exponential backoff, jitter, and `Retry-After` minimums. A wait that cannot fit the turn budget fails with the provider's original error. LLM adapters classify temporary HTTP/transport failures and disable implicit HTTP-client retries. Only failures before text/tool output qualify. Cancellation and the original turn deadline apply across requests and waits. Each attempt has an independent durable exchange trace; a live-only event drives the Conversation wait status. Context overflow remains separate forced-compaction recovery, and summary generation retains its local fallback.
- Consequences: Recovery does not replay tools or consume another agent iteration. Partial output and permanent/configuration failures remain terminal; snapshot resync shows ordinary turn state rather than reconstructing a transient scheduled wait. The SDK event addition requires no ABI change.
- Details: `specs/agent-phase-1.md`, `contracts/agent-sdk/README.md`, `agent/crates/core/src/agent/run.rs`, `agent/crates/llm/src/errors.rs`

## ADR-20261013-sqlite-user-version-migrations

- Date: 2026-10-13
- Status: Superseded by ADR-20261107-current-sqlite-storage
- Supersedes: The "no version or migration metadata" portion of ADR-20260819-current-schema-bootstrap
- Context: Initialization detected older layouts by inspecting columns and table SQL, and re-ran a dated data patch on every open. Nothing stopped an older build from opening a database written by a newer one.
- Decision: Record the schema version in SQLite `PRAGMA user_version`. `suncode-data` keeps an ordered list of migration steps; step `n` upgrades version `n` to `n + 1`, and `SCHEMA_VERSION` equals the step count. Opening runs the table scripts (`IF NOT EXISTS`), the steps above the stored version, structural validation, and the idempotent seed scripts in one transaction, then writes the version. Version 1 holds the pre-versioning column additions; version 2 holds the Claude adapter patch. Existing steps are never edited. Foreign-key constraints are intentionally not used; referential cleanup stays in explicit cascades.
- Consequences: Schema changes become reviewable numbered steps. A database whose version is newer than the build is rejected without mutation. Unversioned databases run every step once; the steps stay guarded by layout checks, so already-upgraded databases are unaffected.
- Details: `agent/crates/data/src/store.rs`

## ADR-20261012-desktop-system-git

- Date: 2026-10-12
- Status: Accepted
- Context: Embedded libgit2 duplicates an installed developer tool and makes desktop-only repository review an agent/SDK concern. The user approved removing it and hiding Source Control without executable Git.
- Decision: Avalonia owns a narrow C# system Git service and desktop DTOs for bounded read-only status and structured diffs. Discovery validates executable candidates, never installs Git, and hides all opening controls/footer/drawer when unavailable. This explicitly supersedes the previous client Git prohibition. Preserve project boundaries, literal/NUL-safe paths, read limits, cancellation, and distinct repository failures. Disable optional index writes and repository-configured helper processes. Remove dedicated Git agent operations and SDK bindings; bump the native ABI to 18.
- Consequences: Git 2.11+ is an optional desktop dependency. Installed Git differences are covered by command-level integration tests. Generic agent bash retains its policy, and touched files/checkpoints/undo do not depend on Git. Clients still cannot access SQLite/providers or bypass Rust agent authority. There are no new Git mutation, remote, or credential features.
- Details: `features/avalonia-desktop-phase-1/`, `contracts/agent-sdk/README.md`, `apps/desktop-avalonia/Infrastructure/Git/`

## ADR-20261005-cef-cdp-browser

- Date: 2026-10-05
- Status: Accepted
- Supersedes: ADR-20260919-bundled-playwright-browser-runtime
- Decision: Remove the bundled Node.js, Playwright, worker, and Chromium packaging path. Avalonia-owned CefGlue initializes CEF with a localhost remote debugging port (9222); the Rust `suncode-browser` crate uses `chromiumoxide` to attach to a page target through CDP. Rust retains Browser Use policy, approvals, lifecycle, artifacts, cancellation, and audit ownership.
- Consequences: CEF resources and profile/window lifecycle remain desktop-owned. `chromiumoxide` owns CDP transport, target attachment, event handling, and command correlation; the agent applies request bounds and stable errors. The initial semantic action subset is intentionally smaller than Playwright and must grow through explicit CDP contracts.
- Details: `contracts/browser-cdp.md`, `agent/crates/browser/`, `apps/desktop-avalonia/Infrastructure/CefPreviewRuntime.cs`

## ADR-20260927-durable-context-compaction

- Date: 2026-09-27
- Status: Accepted and focused-tested
- Context: The earlier local heuristic compaction only changed an in-memory turn continuation. A later turn reloaded full normalized history, and request budgeting omitted system and tool context. A new compaction table would require another current-schema compatibility path.
- Decision: Store internal context checkpoints in the existing `session_call` projection with `finish_reason=context_compacted`, retained provider messages, structured summary, and message/tool rowid boundaries. Keep transcript and audit rows intact. Count the current system and advertised tool schemas, model output reserve, and image estimates when selecting context. Keep tool-call/result groups together. Ask the selected model for a bounded structured summary, use the local summary on failure, and allow one forced compact-and-retry after a typed provider context-overflow error. Project summary calls as ordinary provider exchanges with real usage; checkpoint rows have null usage. Exclude transient image bytes and raw retained messages from the public compaction event.
- Consequences: Long conversations reuse their latest checkpoint across turns without a schema or SDK protocol change. Summary generation adds a provider call when compaction drops history. Token estimates remain approximate and the one-time overflow retry bounds recovery. Existing transcript and undo behavior remain unchanged.
- Details: `features/context-compaction/`, `specs/agent-phase-1.md`, `contracts/persistence.md`, `contracts/sqlite-schema.md`

## ADR-20260923-desktop-notification-activation-ipc

- Date: 2026-09-23
- Status: Accepted; implementation complete, installed-platform smoke tests pending
- Context: Background agent work can complete, fail, or suspend for approval or a question while the Avalonia client is not foreground. The desktop watches only its selected primary session and has no process-activation channel. The embedded SDK decision excludes cross-process agent attach, but notification activation may launch a second desktop process that must hand navigation to the process already owning the agent data directory.
- Decision: Add a Rust-owned typed global attention stream and bounded normalized reconciliation query for primary completion/failure, primary or child approval requests, and primary questions. Avalonia suppresses notifications whenever any SunCode window is foreground, records delivered or foreground-suppressed correlation IDs in a bounded local presentation ledger, and owns native macOS, Windows, and Linux notification adapters. Add a versioned desktop-only activation IPC channel keyed by agent data directory: current-user Named Pipe on Windows and restricted Unix Domain Socket on macOS/Linux. A secondary activation process forwards one bounded `activate.session` request and exits before opening the SDK. The primary process revalidates IDs through the SDK and navigates to the relevant primary session or child approval surface. The IPC never proxies SDK calls, SQLite, provider traffic, operations, approvals, or question answers.
- Consequences: Notification monitoring no longer depends on the selected-session watch, and notification clicks can reuse the existing project window without creating a second agent owner. The C ABI gains attention subscription/query symbols, platform packaging gains notification activation metadata, and installed-application verification is required on all three desktop platforms. This decision narrows the prior IPC deferral only for desktop activation; general client-facing IPC, daemon attach, and shared live-agent access remain deferred. Foreground-suppressed events are not replayed later, child completion/failure do not notify, and cancelled/interrupted turns do not notify.
- Details: `features/session-attention-notifications/`, `specs/desktop-notifications.md`

## ADR-20260920-cli-one-shot-session-resume

- Date: 2026-09-20
- Status: Accepted and implemented
- Supersedes: the conclusion in `ADR-20260920-cli-session-administration` that resume must wait for interactive chat
- Context: Users need to continue durable session context from scripts and line-oriented commands, but do not require an interactive multi-turn chat client. A resumed command must not bypass an unresolved durable approval or structured question.
- Decision: Implement `session resume SESSION_ID (--prompt TEXT | --stdin)` as exactly one new turn in an existing primary session. Reopen archived sessions, establish atomic watch, and reuse the same typed event/cancellation/tail-drain driver as `run`. Add a narrow Rust SDK `pending_approval(session_id)` query; combine it with snapshot `pendingQuestion` and return exit status 4 before provider submission when suspended state exists. Emit `session.resume.result` on success. Keep interactive chat deferred.
- Consequences: CLI users can build on persisted conversation context without a TUI or prompt loop. Resume does not print history or resolve human interaction, child sessions remain read-only, and the CLI still has no persistence dependency. The Rust-only query adds no schema or C ABI change.
- Details: `features/cli-session-resume/`, `apps/cli/`, `sdks/rust/`, `contracts/cli.md`

## ADR-20260920-cli-session-administration

- Date: 2026-09-20
- Status: Accepted and implemented
- Context: One-shot `run` creates durable sessions, but the CLI had no way to discover or archive them. The complete command contract also names `session resume`, whose correct behavior is interactive conversation continuation rather than administrative snapshot output.
- Decision: Add `session list [PATH]` and `session archive SESSION_ID` as typed SDK adapters. List opens the canonical project and returns all primary sessions plus SDK-projected states; archive delegates ownership and lifecycle validation to `archive_session`. This delivery did not expose a placeholder resume command.
- Consequences: Users can inspect and archive CLI or desktop-created sessions without direct persistence access. The command grammar remains add-only, child-session lifecycle remains SDK-owned, and no schema, provider, policy, C ABI, or desktop change is introduced. The later resume shape is defined by `ADR-20260920-cli-one-shot-session-resume`.
- Details: `features/cli-session-administration/`, `apps/cli/`, `contracts/cli.md`

## ADR-20260920-cli-one-shot-run

- Date: 2026-09-20
- Status: Accepted and implemented
- Context: The administrative CLI foundation proved SDK startup, configuration, output, and shutdown, but it could not yet execute a coding turn. The async SDK already exposed project/session operations, atomic watch, a standard typed stream, cancellation, and terminal turn responses.
- Decision: Implement `suncode run [PATH] (--prompt TEXT | --stdin)` as one new-session turn. Establish `watch_session` before submission, consume typed events with deterministic signal/event priority, drain events queued before the submission future returns, and re-watch after lag. Emit progress on stderr plus final assistant text on stdout in text mode, or typed event envelopes followed by `run.result` in JSONL mode. The first interrupt requests `cancel_turn`; the second returns 130. Approval or question suspension returns 4 without reusing prompt stdin. Model and reasoning defaults use `SUNCODE_MODEL` and `SUNCODE_REASONING_EFFORT`, with explicit flags taking precedence.
- Consequences: The CLI is now a usable non-interactive one-shot coding client without duplicating provider, policy, persistence, or operation behavior. It still does not provide interactive continuation, session resume/list/archive, or a general CI authority profile. Browser and Computer capabilities remain unavailable in this host. `TurnResponse` is re-exported by the Rust SDK so the CLI does not depend on agent core directly.
- Details: `features/cli-run/`, `apps/cli/`, `contracts/cli.md`

## ADR-20260920-cli-foundation-commands

- Date: 2026-09-20
- Status: Accepted and implemented
- Context: The approved CLI architecture needed a real executable foundation before conversational event, approval, and signal behavior could be added safely. Administrative SDK methods already existed and provided a bounded first vertical slice.
- Decision: Create an independent `apps/cli` Rust package producing `suncode`. Implement doctor, models, auth list/set/remove, and config list; explicit-over-`SUNCODE_` configuration; text and JSONL reports; stable exit mapping; no-echo interactive credential input; CLI host capabilities; and consuming SDK shutdown before success output. Do not expose placeholder run/chat/session commands.
- Consequences: CLI can administer and diagnose the embedded agent. JSONL foundation output and exit codes follow `contracts/cli.md`. Credentials remain Rust-owned, with system keychain as the default and explicit plaintext mode available through `auth set --storage`. One-shot turn execution was added by `ADR-20260920-cli-one-shot-run`; interactive approval/question prompts and session workflows remain later work.
- Details: `features/cli-foundation/`, `apps/cli/`, `contracts/cli.md`

## ADR-20260920-sdk-host-capability-ceiling

- Date: 2026-09-20
- Status: Accepted
- Context: Persisted Browser and Computer enablement represented user preference but not whether a particular SDK host had packaging or interaction UX for those capabilities. The approved CLI must not initialize or advertise them, even when it shares settings previously enabled by the desktop.
- Decision: Add typed `SdkOpenOptions` and `SdkHostCapabilities` to async and blocking Rust startup. Defaults enable both capabilities for compatibility. Map options to immutable core `AgentHostCapabilities`; enforce them in Browser/Computer runtime information, catalogs, backend initialization, execution, permission/control calls, and SDK mutations. Reject unavailable mutations before persistence.
- Consequences: The future CLI can safely share a data directory without changing desktop preferences or exposing unsupported model tools. Capability ceilings remain distinct from policy and cannot grant authority. C ABI 13 and managed startup remain unchanged on default capabilities. Additional ceilings require a concrete host need.
- Details: `features/rust-sdk/`, `sdks/rust/src/types.rs`, `sdks/rust/src/facade/lifecycle.rs`, `agent/crates/browser/src/runtime/`, `agent/crates/core/src/agent/computer.rs`

## ADR-20260920-rust-cli-production-surface

- Date: 2026-09-20
- Status: Accepted; administrative foundation implemented, conversational client incomplete
- Supersedes: the CLI deferral portion of ADR-20260816-avalonia-desktop-client; Avalonia remains the sole desktop client and TUI/Web remain deferred
- Context: CLI was deferred while the Rust SDK had a hidden runtime, callback-shaped subscriptions, a snapshot/subscription race, and drop-only cleanup. The SDK now has a caller-owned async facade, typed fused event streams, atomic session watch, and consuming shutdown. Developers also need a line-oriented interactive client and a future script/CI surface without duplicating the agent or introducing IPC.
- Decision: Approve a native Rust CLI under `apps/cli` as the next production client. It embeds `AsyncAgentSdk` directly on Tokio and owns only arguments, terminal rendering, prompts, signals, JSONL output, and exit codes. Preserve the one-process-per-data-directory lock; do not add a daemon or desktop attach. Initial CLI startup uses the typed SDK host capability ceiling to exclude Browser and Computer Use; their focused packaging/UX remains later work. Interactive CLI may precede general CI support, but pre-authorized non-interactive execution requires Rust-owned named policy profiles. All SunCode CLI environment variables use the `SUNCODE_` prefix and provider credentials remain Rust-owned; `auth set` selects the default system keychain or explicit SQLite plaintext.
- Consequences: CLI is no longer deferred and now has buildable administrative commands with focused tests, but it must not be described as a conversational coding client until run/chat/session/event/approval behavior exists. The desktop remains the Phase 1 reference client. TUI, PTY, IPC, Browser/Computer terminal UX, and hosted modes remain deferred. The CLI contract is versioned independently of human terminal formatting and does not change agent authority.
- Details: `features/cli-foundation/`, `contracts/cli.md`, `PRODUCT.md`, `ARCHITECTURE.md`

## ADR-20260919-explicit-rust-sdk-shutdown

- Date: 2026-09-19
- Status: Accepted
- Context: The async-first facade owned no executor but also had no explicit asynchronous cleanup contract. Drop released ordinary values, while background continuations and Browser, MCP, LSP, Computer Use, and event resources could remain attached to a host runtime. The blocking adapter happened to abort remaining runtime tasks when its executor was dropped.
- Decision: Add consuming `AsyncAgentSdk::shutdown().await` and `blocking::AgentSdk::shutdown()` operations backed by one idempotent core shutdown. Shutdown rejects new turn/continuation admission, cancels active turns, clears queued input, performs Computer Use emergency stop, drains Browser/MCP/LSP resources, waits up to five seconds for active turns, closes event subscribers, and then releases the facade and data-directory lock. Native handle close invokes the blocking shutdown path and logs cleanup failures without changing its existing `void` ABI.
- Consequences: Async hosts get deterministic cleanup independent of runtime destruction, blocking/native hosts keep their runtime alive until cleanup finishes, late process startups cannot reinstall after closure, and session receivers wake before shutdown returns. Rust callers should prefer explicit shutdown; ordinary drop remains a non-graceful fallback. The current C ABI version and managed APIs do not change.
- Details: `features/rust-sdk/`, `agent/crates/core/src/agent/lifecycle.rs`, `sdks/rust/src/facade/lifecycle.rs`, `sdks/rust/src/facade/blocking.rs`, `sdks/c/src/lib.rs`

## ADR-20260919-first-party-computer-use

- Date: 2026-09-19
- Status: Accepted; implementation in progress
- Context: SunCode needs to observe and operate native desktop applications without treating Browser Use or MCP as the desktop-control boundary. Claude's native Computer Use protocol requires ordered member calls and image-bearing results, while real-desktop input needs stricter authority and privacy behavior than ordinary project tools.
- Decision: Implement Computer Use as a first-party Rust capability. Pin the maintained Enigo fork for primary-display capture, coordinate mapping, and mouse/keyboard input; keep provider-neutral execution in `suncode-computer`; expose stable `computer_*` function tools through every provider route that supports function calling, vision, and multimodal function results. Anthropic's native `computer_toolset_20260801` may remain an optimization but is not the capability contract. Observation actions may follow the interactive default, but every input batch requires approval, Full Control does not bypass it, and non-interactive use is denied. Screenshot bytes remain transient provider context. Settings exposes only built-in enablement and redacted runtime state, never an MCP server, external executable, or backend path.
- Consequences: Computer Use remains independent of Browser Use and cannot claim an OS sandbox or undo for external applications. Emergency stop disables the capability, cooperatively cancels work, and releases held input. macOS, Windows, X11, and Wayland need platform capture/permission conformance before each is described as stable; Wayland additionally needs a unified portal ScreenCast and RemoteDesktop session.
- Details: `features/computer-use/`, `DESIGN.md`, `contracts/agent-sdk/README.md`

## ADR-20260919-rust-sdk-standard-session-stream

- Date: 2026-09-19
- Status: Accepted
- Context: The typed Rust session subscription supported direct async, blocking, and nonblocking receives but did not implement the standard `Stream` trait. Async hosts therefore could not use `StreamExt`, generic stream consumers, or ordinary stream combinators without a custom adapter.
- Decision: Implement `futures_core::Stream<Item = Result<Arc<AgentEvent>, SubscriptionError>>` and `FusedStream` on `SessionEventStream`. Normal close is end-of-stream, lag is emitted once as a typed error and then terminates the stream, and existing direct receive methods remain available. Add only a minimal poll primitive to the core subscription; C continues using the blocking receive adapter.
- Consequences: Rust async hosts can consume atomic session watches with standard stream tooling and `select!` while retaining typed fail-closed lag recovery. C ABI 10, C#, Avalonia, persistence, queue bounds, and event envelopes do not change. `futures-core` becomes a small public SDK dependency, with `futures-util` used only in tests.
- Details: `features/rust-sdk/`, `agent/crates/core/src/agent/event_hub.rs`, `sdks/rust/src/facade/subscriptions.rs`, `sdks/rust/README.md`, `contracts/agent-sdk/README.md`

## ADR-20260919-async-first-rust-sdk

- Date: 2026-09-19
- Status: Accepted
- Context: The reusable Rust facade owned a hidden Tokio runtime and exposed core async work by calling `block_on`. That was convenient for C# but unsuitable for future Rust CLI/TUI and other async hosts, which need natural cancellation and `select!` without nested-runtime risk.
- Decision: Make `AsyncAgentSdk` the runtime-free semantic facade. Startup and runtime-dependent Browser, MCP, LSP, turn, approval, question, and network-reconciliation methods are native async operations on the caller's Tokio runtime; pure local persistence and DTO methods remain synchronous. Add `blocking::AgentSdk`, re-exported at the crate root as compatibility `AgentSdk`, which owns one Tokio runtime, dereferences to `AsyncAgentSdk` for synchronous methods, and adapts awaited methods only. C embeds the blocking adapter.
- Consequences: Rust async hosts gain a true async SDK with no hidden executor or facade-level `block_on`; existing C/C#/Avalonia behavior and ABI 10 remain unchanged. The two surfaces share one implementation rather than duplicating authority or persistence logic. Synchronous SQLite work remains explicit and may block an async executor thread; profiling may justify targeted `spawn_blocking` helpers later. Calling the blocking wrapper from an async runtime is unsupported.
- Details: `features/rust-sdk/`, `sdks/rust/src/facade/blocking.rs`, `sdks/rust/src/facade/lifecycle.rs`, `sdks/rust/README.md`, `contracts/agent-sdk/README.md`

## ADR-20260919-native-dormant-session-watch

- Date: 2026-09-19
- Status: Accepted
- Context: Rust `watch_session` atomically established a snapshot and stream, but immediately starting a native callback worker would allow events to reach C# before Avalonia had applied the matching snapshot. Keeping the old desktop order preserved a notification-loss window.
- Decision: Advance the C ABI to version 10 with `watch_session` and single-use `subscription_start`. Native watch returns snapshot JSON plus an opaque dormant subscription handle; events queue in its bounded typed stream without a worker. C# exposes `SessionWatch` with typed `Snapshot`, `Start`, and `Dispose`. Avalonia applies snapshot and auxiliary session state, revalidates the latest-selection load token, installs the watch as its current subscription, then starts callback delivery. Stale and failed loads dispose dormant handles. Keep the existing immediate subscription function as a compatibility path.
- Consequences: Primary desktop session load and `resync.required` recovery consume the Rust atomic watch guarantee without changing visuals or event envelopes. Callback delivery cannot begin against incomplete or stale presentation state. Dormant overflow still fails closed through the existing lag/resync behavior. Child-session read-only inspection remains snapshot-only. Native clients must rebuild for ABI 10.
- Details: `features/rust-sdk/`, `sdks/c/src/lib.rs`, `sdks/csharp/src/AgentSdk.cs`, `apps/desktop-avalonia/ViewModels/Desktop/DesktopViewModel.ProjectActions.cs`, `contracts/agent-sdk/README.md`

## ADR-20260919-atomic-rust-session-watch

- Date: 2026-09-19
- Status: Accepted
- Context: Separate snapshot and subscription calls leave a boundary race. Reading the snapshot first can miss an event published before subscriber registration, while subscribing first can deliver an event already represented by the later snapshot. The typed event stream intentionally has no durable replay cursor.
- Decision: Add one in-memory synchronization gate per session. Event producers hold the gate across event projection and typed publication; live-only publishers use the same gate. Rust `watch_session` holds the gate while registering a bounded subscriber and reading the normalized snapshot, returning both as `SessionWatch`. An earlier event projection completes before the snapshot; a later event projection publishes after registration. Snapshot failure drops the provisional subscriber. Keep standalone snapshot and subscribe operations for compatibility, without claiming that their combination is atomic.
- Consequences: Rust hosts can initialize or resynchronize without a notification falling into the snapshot/subscription gap and without adding a persistent event journal. Some normalized lifecycle writes intentionally precede notification projection, so stream application remains idempotent. Gates are session-scoped, so unrelated sessions do not block one another. The gate covers bounded local SQLite work only. C, C#, and Avalonia do not consume this helper until a later binding contract introduces dormant subscription creation and explicit callback activation after snapshot application.
- Details: `features/rust-sdk/`, `agent/crates/core/src/agent/event_hub.rs`, `sdks/rust/src/facade/sessions.rs`, `contracts/agent-sdk/README.md`

## ADR-20260919-rust-sdk-typed-session-events

- Date: 2026-09-19
- Status: Accepted
- Context: Core constructed typed event payloads but converted them to string-plus-JSON values before broadcasting them through one global channel. The Rust SDK then exposed a C callback and raw pointer, created one OS thread per subscription, and filtered unrelated session traffic after receipt. This weakened Rust type safety, placed FFI concerns in the reusable facade, and let activity from one session create lag pressure for another.
- Decision: Preserve non-exhaustive typed `AgentEvent` values through core and the Rust SDK. Route them through bounded session-scoped subscriber queues and expose a pull-based Rust `SessionEventStream` with async, blocking, and nonblocking receive methods plus explicit close control. Keep live events non-durable and require snapshot resync after lag. Move callback threads, C strings, raw pointers, legacy JSON envelope serialization, and `resync.required` compatibility translation into `sdks/c` without changing the C ABI version or Avalonia wire shape.
- Consequences: Rust hosts no longer parse JSON or depend on C-shaped callbacks, unrelated sessions cannot fill one another's queues, and each native binding owns adaptation to its host runtime. Slow subscribers fail closed with a typed lag outcome. Atomic snapshot-plus-stream establishment and the async-first SDK facade remain follow-up work; this decision does not introduce event replay or a persisted event journal.
- Details: `features/rust-sdk/`, `agent/crates/core/src/agent/events.rs`, `agent/crates/core/src/agent/event_hub.rs`, `sdks/rust/src/facade/subscriptions.rs`, `sdks/c/src/lib.rs`, `contracts/agent-sdk/README.md`

## ADR-20260919-bundled-playwright-browser-runtime

- Date: 2026-09-19
- Status: Superseded by ADR-20261005-cef-cdp-browser
- Supersedes: the blanket production Node.js prohibition in the current product and architecture records; the removal of the obsolete TypeScript agent/runtime path remains accepted
- Context: Static WebFetch cannot exercise JavaScript applications, authenticated browser state, semantic page controls, frontend flows, or visual outcomes. MCP would add an external configuration and trust boundary for a capability intended to be a first-party product primitive. A pure Rust CDP implementation would duplicate Playwright's locator, waiting, page, download, and recovery behavior and delay delivery.
- Decision: Bundle one exact Node.js runtime, one exact Playwright package, Playwright's matching regular Chromium build, and its required pinned FFmpeg helper for macOS arm64, Windows x64, and Linux x64. Rust remains the only agent implementation and owns enablement, runtime validation, project-scoped lifecycle, policy, approvals, audit, artifacts, cancellation, recovery, SDK contracts, and UI state. A fixed JavaScript worker owns only Playwright browser adaptation over a private bounded stdio protocol. Profiles are persistent and project-isolated; the browser runs outside the foreground by default and explicit user handoff pauses agent control. Runtime installation or update never occurs after packaging.
- Consequences: Release artifacts become substantially larger and require nested signing/notarization, Linux dependency validation, target-specific manifests, SBOM/license output, and offline smoke tests. Browser actions can affect external systems and are not covered by filesystem undo. Browser content is untrusted, sensitive/high-consequence actions require point-of-risk confirmation, and non-interactive Browser Use is denied initially. No other production Node.js path, arbitrary JavaScript execution, extension loading, provider access, SQLite access, or second agent loop is authorized by this exception.
- Details: `features/browser-use/`, `agent/crates/browser/`, `contracts/browser-cdp.md`

## ADR-20260919-rust-owned-language-server-support

- Date: 2026-09-19
- Status: Accepted
- Context: Text search and bounded reads cannot provide compiler-grade diagnostics, symbol identity, definitions, references, or hover information. Direct Avalonia ownership, an MCP bridge, repository-controlled commands, or a generic model-facing LSP request would weaken the embedded Rust authority boundary.
- Decision: Add a Rust-owned `suncode-lsp` local-stdio protocol adapter and a project-scoped core manager. Persist global definitions in `language_server`, expose named Rust/C/C# SDK management methods, and add exactly five bounded read-only semantic tools: diagnostics, definition, references, hover, and document symbols. Launch only explicit structured commands with a filtered environment; do not bundle language servers or Node/Bun. Reject server-requested edits and arbitrary commands.
- Consequences: Users configure external language-server executables explicitly. Runtime state and document versions are memory-only per project. Semantic tools reuse authorized project/dependency reads, normalize locations, and return recoverable `lsp_*` failures. The SQLite schema advances to 18 tables and the C ABI to version 8. Rename, code actions, formatting, completion UI, and editable-editor behavior remain out of scope.
- Details: `features/language-servers/`, `agent/crates/lsp/`, `agent/crates/core/src/agent/lsp.rs`, `contracts/agent-sdk/README.md`

## ADR-20260918-built-in-specialist-agents

- Date: 2026-09-18
- Status: Accepted
- Context: One general agent needed bounded specialist delegation without creating user-configurable agents, parallel peer conversations, a second authority model, or client-owned orchestration.
- Decision: Compile six immutable specialist definitions into Rust: Architect, UI/UX, Product, Software Engineering, QA, and SRE. Expose `delegate_agent` only to primary sessions. Every invocation creates a linked child session and durable invocation row, inherits the parent model/effort, applies a role allowlist and limit, excludes MCP/questions/nested delegation, and reuses normal policy, approvals, audit, checkpoints, recovery, and cancellation. SDK and Avalonia expose read-only catalog and child-session inspection; users may resolve child machine-operation approvals but cannot submit messages directly to a child.
- Consequences: Specialist behavior and capability remain reviewable and versioned in source rather than configuration. Child sessions do not pollute the primary session list and cannot be renamed, pinned, archived, reopened, retried, or directly submitted. Child checkpoint manifests are not grouped into the parent turn's undo unit, so the UI and contracts must not claim unified parent undo.
- Details: `features/built-in-subagents/`, `specs/built-in-subagents.md`, `contracts/agent-sdk/README.md`, `contracts/sqlite-schema.md`

## ADR-20260908-mcp-server-runtime

- Date: 2026-09-08
- Status: Accepted
- Supersedes: the MCP exclusion and mandatory precondition portion of `ADR-20260807-trusted-runtime-extension-isolation`; plugin and third-party provider-adapter exclusions remain accepted
- Context: Users need tools from local and remote MCP servers to become available to existing sessions immediately. Requiring a cross-platform OS sandbox first would prevent the feature, while describing an ordinary child process as isolated would be incorrect.
- Decision: Phase 1 supports MCP tools over structured local stdio processes and remote Streamable HTTP. Rust owns global desired configuration in SQLite and project-scoped live clients. Every exposed tool is namespaced, enters the existing external-tool policy and audit path, and requires interactive approval unless Full Control is active. Local processes use no shell and receive a bounded baseline environment plus configured values, but run with the user's OS authority. Settings and approvals explicitly state that MCP side effects may be outside SunCode's undo boundary. Prompts, resources, OAuth, executable plugins, and third-party provider adapters remain deferred.
- Consequences: Existing sessions receive a rebuilt MCP catalog before their next provider request; configuration mutations retire stale generations immediately. Connection state is not a trust signal. Secret values remain Rust-owned plaintext SQLite data and never enter read DTOs or logs. A future OS sandbox can strengthen local execution without changing the SDK ownership boundary.
- Details: `features/mcp-servers/`, `contracts/agent-sdk/README.md`, `contracts/persistence.md`

## ADR-20260827-global-https-certificate-verification

- Date: 2026-08-27
- Status: Accepted
- Context: Developers may connect SunCode to trusted development providers or WebFetch targets whose HTTPS certificates are self-signed, expired, or do not match the hostname. Rust HTTPS clients previously always enforced normal certificate verification.
- Decision: Add global SQLite boolean `verify_https_certificates`, seeded as `true`. Core shares its current value with the built-in OpenAI-compatible provider and WebFetch operation. A successful SDK update applies to subsequent requests without restart. `false` disables both certificate-chain and hostname verification, matching `curl -k`; custom provider implementations continue to own their transports.
- Consequences: Secure verification remains the default and malformed values fail safe. Users can explicitly operate against invalid development certificates, but disabling verification permits machine-in-the-middle attacks and can expose provider credentials or fetched content. The setting does not bypass network approval, URL/redirect validation, auditing, or redaction.
- Details: `ARCHITECTURE.md`, `features/agent-phase-1/`, `specs/agent-phase-1.md`, `contracts/persistence.md`, `contracts/agent-sdk/README.md`

## ADR-20260827-sqlite-only-provider-credentials

- Date: 2026-08-27
- Status: Superseded by ADR-20261018-provider-secret-storage
- Supersedes: the provider credential environment-variable conclusions in ADR-20260815-built-in-provider-expansion, ADR-20260815-multi-model-provider-catalog, ADR-20260812-plaintext-provider-secrets, and ADR-20260807-runtime-phase-1-defaults
- Context: Provider API keys already have one Rust-owned persistence location in `llm_model_provider.api_key`, but non-interactive startup could still take credentials from provider-specific environment variables. That made the effective credential depend on process state instead of the persisted catalog.
- Decision: `suncode-config` is the single typed configuration resolver. CLI hosts may select the process environment source so `SUNCODE_*` values override persisted SQLite settings for the current process; Avalonia and blocking/native default hosts select the disabled source. Provider API-key environment values use provider-specific `SUNCODE_*_API_KEY` names and remain an in-memory overlay, never persisted or exposed to child processes, logs, traces, or JSON output. Runtime policy and limit overrides are snapshotted at turn admission, intersect existing capability ceilings, cap rather than expand requested limits, and never bypass permanent hard-deny command rules.
- Consequences: Credential updates and removals through the SDK determine the sole provider credential source. Scripts and CI must provision the SQLite credential through the SDK rather than injecting a provider environment variable. Data-directory and database-path environment variables remain bootstrap inputs because SQLite cannot locate itself.
- Details: `ARCHITECTURE.md`, `features/agent-phase-1/`, `specs/agent-phase-1.md`, `agent/crates/core/src/credentials.rs`

## ADR-20260826-contract-fixture-cleanup

- Date: 2026-08-26
- Status: Accepted
- Supersedes: the shared test-vector requirement in ADR-20260807-hand-written-protocol-contracts
- Context: `contracts/vectors/` contained hand-written JSON examples, but no production code, test runner, or build step consumed them. The files duplicated contract prose without providing executable conformance coverage.
- Decision: Remove the unused vector directory. Keep current contracts as hand-written documentation and verify behavior through focused tests owned by each implementation package. Do not add fixture files unless a maintained test runner consumes them.
- Consequences: The repository has fewer duplicate contract artifacts. Cross-language conformance remains a responsibility of future binding test suites rather than an unexecuted repository fixture convention.
- Details: `contracts/`, `contracts/agent-sdk/README.md`, and focused implementation tests

## ADR-20260824-agent-naming

- Date: 2026-08-24
- Status: Accepted
- Context: The previous `harness` name was still an awkward product boundary and did not match the user's preferred vocabulary for the coding agent core.
- Decision: Name the Rust core, embedded SDK, current contracts, and desktop integration `agent`. Keep lower-level Tokio `runtime` terminology when it describes the async executor. The production workspace is `agent/`, the crate is `suncode-agent`, the native library is `suncode_agent`, and the C ABI uses `suncode_agent_sdk_*` symbols.
- Compatibility: Bump the C ABI to version 3 because the symbol family and DTO names changed. The new project has no database, credential, or native-host migration path; clients use the current `agent` ABI and `agent.sqlite3` database directly.
- Details: `features/agent-phase-1/`, `agent/crates/core/`, `contracts/agent-sdk/`

## ADR-20260824-harness-naming

- Date: 2026-08-24
- Status: Accepted
- Context: The agent core was consistently named `runtime`, which conflated agent orchestration with lower-level execution mechanisms such as Tokio and made the ownership boundary less clear.
- Decision: Name the Rust agent core and embedded SDK `harness`. Rename its workspace directory, core crate, native library, C ABI symbols, Avalonia binding namespace, current contracts, and current feature/specification records. Keep lower-level Tokio runtime terminology where it describes the async executor. Bump the C ABI version to 2 because the exported symbol family and health/error DTO names changed.
- Compatibility: New harness startup reads the existing `runtime.sqlite3` database path when `harness.sqlite3` is absent and keeps the old macOS Keychain service as a legacy import source. Existing compiled native clients must be rebuilt against the version 2 harness ABI.
- Details: `features/agent-phase-1/`, `agent/crates/core/`, `contracts/agent-sdk/`

## ADR-20260823-remove-unused-tools

- Date: 2026-08-23
- Status: Accepted
- Context: The model registry had seven current tools, but retired patch, process, shell, filesystem, capability, and recovery aliases remained executable in the agent and operations dispatcher without production callers.
- Decision: Accept only the seven canonical model names (`read`, `glob`, `grep`, `write`, `edit`, `bash`, `webfetch`) at the agent boundary. Remove the patch implementation, retired filesystem and capability wrappers, asynchronous process/recovery dispatcher entries, and desktop aliases. Keep the private synchronous process runner required by `bash`, including bounded output, cancellation, checkpoints for writes, and managed artifacts.
- Consequences: Unknown and retired operation names fail closed. Persisted historical rows remain inspectable as data but are not replayable. The typed SDK keeps Git and checkpoint restore methods.
- Details: `features/agent-phase-1/`, `agent/crates/core/src/agent.rs`, `agent/crates/tools/src/dispatch.rs`

## ADR-20260823-audited-webfetch-tool

- Date: 2026-08-23
- Status: Accepted
- Supersedes: the exact six-tool conclusion from the earlier model-tool design; removal of model-facing `apply_patch` and `process` remains accepted
- Context: SunCode could inspect local project sources and use an approved shell, but it had no narrow model tool for retrieving public reference pages without delegating the request to a general process. OpenCode exposes a bounded `webfetch` contract with text, Markdown, and HTML output.
- Decision: Advertise `webfetch(url, format?, timeout?)` and execute it only through the audited Rust operations dispatcher after network approval. Validate arguments before approval and again at execution. Limit redirects to the approved host/port or a standard HTTP-to-HTTPS upgrade, reject embedded credentials and non-text content, bound raw responses to 5 MiB, expose a 64 KiB model preview, and retain larger converted text in managed artifact storage. Use parser-backed HTML conversion and rustls-based HTTP.
- Consequences: The model-facing registry has seven built-in tools. Web retrieval has visible authority and bounded context impact; invalid calls can be repaired in the same turn without presenting approval. Images and other binary responses remain unsupported until the provider-neutral tool-result contract gains attachments. Full Control can pre-authorize this known network risk but does not bypass URL, redirect, response, audit, or cancellation checks.
- Details: `features/rust-core-phase-1/`, `agent/crates/tools/src/definitions/network.rs`, `agent/crates/tools/src/webfetch/mod.rs`

## ADR-20260822-read-only-project-dependencies

- Date: 2026-08-22
- Status: Superseded by ADR-20261113-editable-project-dependencies.
- Context: Developers often need the agent and desktop Explorer to inspect related local repositories without opening them as the active project or granting them the active project's mutation and process authority.
- Decision: Persist project-owned dependency folders in `project_dependency`, canonicalize them in Rust, and reject roots that equal, contain, are contained by, or overlap the active project or another dependency. Expose only opaque dependency IDs and display names to clients and the model. Add a lazy Avalonia Explorer for the project plus a `Dependencies` group. Route `dependency:<id>/...` only through bounded `read`, `glob`, and `grep`; preserve the alias in results and reject every other dependency operation. Add the missing table transactionally to an otherwise-current 13-table database as a narrow additive bootstrap extension, without introducing a general migration runner.
- Consequences: Related source becomes inspectable without extending write, process, Git, checkpoint, or undo authority. Absolute dependency roots do not cross the SDK/model boundary. The current schema has 15 tables; unknown and structurally incompatible databases remain rejected.
- Details: `features/agent-phase-1/`, `contracts/agent-sdk/README.md`, `contracts/sqlite-schema.md`

## ADR-20260822-persisted-logging-and-project-table

- Date: 2026-08-22
- Status: Accepted
- Supersedes: the `projects` naming conclusion in ADR-20260820-project-settings and the environment-owned logging configuration from the earlier diagnostic-logging delivery
- Context: Desktop and runtime loggers shared four process environment variables even though durable application configuration is Rust-owned in SQLite. The project identity table also retained a plural name while the rest of the current domain schema uses singular table names.
- Decision: Seed `log_level`, `log_directory`, `log_max_bytes`, and `log_retention` as validated global rows in `configuration`. Rust loads them after opening SQLite and reconfigures immediately after SDK writes; Avalonia reads them through the SDK and writes a separate file. Keep only data/database location as external bootstrap inputs because SQLite cannot locate itself. Rename the physical `projects` table and its index to singular `project` and update all foreign keys and queries.
- Consequences: Logging policy persists across launches without `SUNCODE_LOG_*` variables. The runtime writes `agent.log`, Avalonia writes `desktop.log`, and an empty directory selects `<data directory>/logs`. Because Phase 1 has no migration runner, a database containing `projects` is incompatible and is rejected without mutation; only fresh databases receive `project`.
- Details: `features/persistence-phase-1/`, `contracts/sqlite-schema.md`, `contracts/persistence.md`

## ADR-20260821-cross-platform-process-execution

- Date: 2026-08-21
- Status: Accepted
- Context: The model-facing `bash` tool converted every script to `/bin/sh -lc`, so approved process calls could not start on Windows. The same tool also obscured the important distinction between portable argv execution and platform-specific shell syntax.
- Decision: Advertise separate `process` and `shell` tools. `process` passes a program and explicit argv without implicit shell parsing. `shell` selects Windows PowerShell on Windows and POSIX `/bin/sh` on macOS/Linux. Inject ephemeral host OS, architecture, shell dialect, path style, and local date/time into provider requests. Keep `bash` only as a persisted-call compatibility alias and preserve stable process-start failures through the tool and turn projections.
- Consequences: Coding commands can use portable argv where possible, scripts use an explicit host dialect, and Windows no longer depends on `/bin/sh`, Git Bash, Cygwin, or WSL. Shell scripts are not portable unless authored for the reported dialect. Process execution remains approval-gated and does not gain OS or network isolation.
- Details: `features/rust-core-phase-1/`, `agent/crates/tools/src/definitions/process.rs`, `agent/crates/tools/src/process/mod.rs`

## ADR-20260820-configuration-and-provider-adapters

- Date: 2026-08-20
- Status: Accepted
- Supersedes: ADR-20260820-project-settings
- Context: Configuration was split between two tables and used a retired user scope, while custom provider rows did not state which `suncode-llm` implementation could speak their wire protocol. The conversation root also used the plural table name `sessions` while related tables were singular.
- Decision: Rename `sessions` to `session`. Replace `project_setting` and `setting_records` with one `configuration` table whose scopes are `global`, `project`, and `session`, with explicit owner foreign keys and global-to-project-to-session precedence. Add required `llm_model_provider.adapter_type`; accept only adapter identifiers implemented by `suncode-llm`, currently `openai` for OpenAI-compatible endpoints.
- Consequences: The current fresh schema contains 13 application tables. Custom provider identity remains independent from protocol compatibility, and unsupported adapters fail before registration. Configuration ownership and cascade cleanup are enforced relationally.
- Details: `contracts/sqlite-schema.md`, `contracts/persistence.md`, `features/persistence-phase-1/`

## ADR-20260820-normalized-session-source

- Date: 2026-08-20
- Status: Accepted
- Context: `session_content` duplicated normalized messages, calls, tool uses, and turn state while also retaining large provider payloads. This caused unbounded database growth and required a second replay cursor table.
- Decision: Remove `session_content` and `session_sequences`. Normalized session tables are the durable source of truth. Runtime events are in-memory notifications only; subscriptions do not replay from SQLite. A lagged subscriber receives `resync.required` and reloads a normalized session snapshot.
- Consequences: Durable event sequence fields and replay cursors are removed. Provider context, tool results, approvals, recovery, and session history remain queryable in their dedicated tables. The later configuration consolidation brings the current schema to 13 tables.
- Details: `features/persistence-phase-1/`, `contracts/agent-sdk/README.md`, `contracts/sqlite-schema.md`

## ADR-20260820-session-storage

- Date: 2026-08-20
- Status: Accepted
- Context: Session persistence had separate legacy tables for turns, submissions, provider exchanges, tool calls, suspended continuations, and messages. This duplicated lifecycle ownership and made call/tool/message correlation incomplete.
- Decision: Use `session_turn` as the single turn fact table, including submission idempotency, cumulative usage, and approval recovery. Use `session_call` for each LLM request, its provider-reported usage, and independently nullable provider HTTP request and response-object identifiers; keep the SunCode-generated call ID as the physical key. Use `session_tool_use` as the exclusive durable owner of each tool request/result/state, and `session_message` for user, assistant, and thinking messages without duplicate usage. Derive transient provider-role tool messages from succeeded tool-use rows when rebuilding model context. Link readable messages and tool uses to calls where available. Order `session_message` by `created_at` with a rowid tie-breaker. Runtime events are live-only notifications and are not persisted as a duplicate journal.
- Consequences: The legacy `turns`, `turn_submissions`, `provider_exchanges`, `tool_calls`, `suspended_turns`, and `session_messages` tables are removed from the fresh current schema. Existing provider-exchange DTO and SDK names remain compatibility aliases for the `session_call` projection.
- Details: `features/persistence-phase-1/`, `contracts/sqlite-schema.md`, `contracts/persistence.md`

## ADR-20260820-project-settings

- Date: 2026-08-20
- Status: Superseded by ADR-20260820-configuration-and-provider-adapters
- Context: Project-owned configuration was stored in the polymorphic `setting_records` table even though project settings have their own lifecycle and currently control the project's default model.
- Decision: Keep `projects` unchanged and add `project_setting(project_id, key, value_json, updated_at)` with a foreign key to `projects` and cascade cleanup. Restrict `setting_records` to user and session scopes. Preserve the existing settings SDK shape while routing project writes and effective reads through the dedicated table. Resolve `default_model` from the project when session or turn callers omit a model.
- Consequences: Project configuration has an explicit ownership boundary and can grow without adding nullable project columns. The project-settings delivery originally added `project_setting`; the later session-storage decision consolidates the current schema to 14 tables without changing this ownership boundary.
- Details: `features/persistence-phase-1/`, `contracts/sqlite-schema.md`

## ADR-20260819-llm-package-boundary

- Date: 2026-08-19
- Status: Accepted
- Supersedes: the custom-provider deferral in ADR-20260815-multi-model-provider-catalog and the blanket in-process provider-adapter exclusion in ADR-20260807-trusted-runtime-extension-isolation; dynamic and executable extension restrictions remain accepted
- Context: Provider traits, canonical completion types, model metadata, HTTP adapters, credential persistence, tool declarations, and agent state were coupled inside runtime core. Enterprises also need to integrate private model gateways without coupling provider code to SunCode's SQLite schema.
- Decision: Create the standalone `suncode-llm` package. It owns provider-neutral completion contracts, model metadata and routing, built-in models, OpenAI-compatible HTTP/SSE behavior, and public registration of trusted `LlmProvider` implementations. It has no database dependency. Core owns credential persistence and implements `ApiKeyResolver`, supplies tool schemas per request, converts persistence DTOs at the agent boundary, and lets Rust hosts extend the built-in registry during `AgentSdk` construction. Custom registration is trusted in-process Rust composition; persisted desktop configuration, C ABI registration, dynamic loading, and executable provider plugins remain deferred.
- Consequences: Built-in and enterprise providers share one reusable LLM layer, identifiers can be owned rather than static, and provider tests no longer require agent/database types. Custom implementations run with the host process's authority and are not sandboxed. The existing SDK ABI, schema, built-in IDs, and credential behavior remain unchanged.
- Details: `features/agent-phase-1/`, `agent/crates/llm/`

## ADR-20260819-persisted-llm-catalog

- Date: 2026-08-19
- Status: Accepted
- Context: Provider endpoints, API keys, model request codes, context limits, and auto-compaction settings must be durable and support custom enterprise providers, while `suncode-llm` must remain database-free.
- Decision: Add `llm_model_provider` and `llm_model` to the current schema. Provider rows store built-in/custom provider identity, endpoint, plaintext API key, enabled state, and ordering. Model rows store provider ownership, display/request identifiers, context and auto-compaction token limits, output limits, capabilities, enabled state, and ordering. Seed six providers and twelve models idempotently. Core reads these rows and assembles the `suncode-llm` registry; the old `secret_records` table and static runtime catalog are removed from the current schema/source. `suncode-llm` never opens SQLite.
- Consequences: Custom providers can be represented and routed through persisted endpoint/model rows, and model-aware compaction settings are durable. Existing development databases with the previous table set are rejected without migration. Provider/model CRUD beyond credential updates remains a future SDK contract.
- Details: `features/persistence-phase-1/`, `contracts/sqlite-schema.md`, `contracts/persistence.md`

## ADR-20260819-current-schema-bootstrap

- Date: 2026-08-19
- Status: Ownership boundaries retained. Versioning and compatibility follow ADR-20261107-current-sqlite-storage.
- Supersedes: ADR-20260819-sqlite-schema-v14 and the durable client-synchronization cursor portion of ADR-20260807-durable-stream-separation
- Context: SunCode is a new system, but its database implementation mixed current storage behavior with historical schema versions, upgrade functions, and a monolithic SQL file.
- Decision: Keep one current SQLite schema with no version or migration metadata. The `suncode-database` package at `agent/crates/database` owns backend resources and SQLite schema/data manifests; the `suncode-data` package at `agent/crates/data` owns Diesel connections, persistence DTOs, and store operations; the runtime core consumes the latter as a library dependency. An ordered schema manifest applies one table-named SQL file per table and a separate ordered data manifest in one transaction. File names do not encode execution order. Reopening the current schema is idempotent, while an unexpected application table causes open to fail without conversion. Live session subscriptions recover through normalized snapshots rather than a persisted cursor table.
- Consequences: Database ownership and table review are explicit, old compatibility code is removed, and incompatible development databases are never silently rewritten. Pending/resuming approvals remain recoverable, terminal continuation payloads are released, and focused recovery/retention indexes remain. Future released-schema evolution requires a new compatibility decision.
- Details: `features/persistence-phase-1/`, `../contracts/sqlite-schema.md`, `../contracts/persistence.md`

## ADR-20260819-sqlite-schema-v14

- Date: 2026-08-19
- Status: Superseded before adoption by ADR-20260819-current-schema-bootstrap
- Context: This proposal designed a version 14 upgrade from historical development databases.
- Decision: Retained only as decision history. Its table/index review and terminal snapshot cleanup informed the current schema, but its version tracking, legacy conversion, and compatibility path are not implemented.
- Details: `features/persistence-phase-1/` (historical schema analysis was consolidated)

## ADR-20260819-general-purpose-coding-agent

- Date: 2026-08-19
- Status: Accepted
- Supersedes: the product-positioning conclusion of ADR-20260807-desktop-runtime-scope
- Context: Product and interface copy defined SunCode by the deployment topology of its first desktop release. That wording incorrectly narrowed a coding agent intended for broad software-development work.
- Decision: Define SunCode as a general-purpose coding agent. Treat the embedded Avalonia and Rust deployment as the current Phase 1 architecture, not as the product category or a permanent limit on future surfaces.
- Consequences: Product, design, contributor, and interface copy lead with broad coding utility. Current desktop ownership, persistence, authority, and deferred hosted scope remain unchanged until separate requirements change them.
- Details: `PRODUCT.md`, `ARCHITECTURE.md`, `features/avalonia-desktop-phase-1/`

## ADR-20260816-avalonia-desktop-client

- Date: 2026-08-16
- Status: Accepted
- Supersedes: Qt desktop requirements in ADR-20260815-embedded-runtime-sdk, ADR-20260808-rust-unified-runtime, ADR-20260808-qt-client-state-boundary, and related Phase 1 client records; their Rust ownership and presentation-state conclusions remain accepted
- Context: Qt licensing concerns and its learning curve made the implemented Qt Quick/QML client unsuitable for continued development. The Rust SDK already provides a stable method-oriented C ABI, so the UI framework can change without moving runtime authority into the client.
- Decision: Replace the former desktop client with a .NET 10 Avalonia application. Keep presentation and transient interaction state in XAML/C#, call C ABI version 1 through a hand-written P/Invoke adapter, and emit the Rust runtime as a `cdylib` beside the managed executable. The alternate desktop source is removed; Avalonia is the sole desktop client.
- Consequences: Phase 1 production now depends on .NET 10 and Avalonia rather than Qt. Rust remains the only owner of providers, agent behavior, policy, SQLite, credentials, operations, approvals, recovery, and undo. Qt assets and font-selection behavior may be reused by Avalonia under their existing licenses. Native library packaging, signing, and notarization become desktop release concerns. CLI/TUI/Web remain deferred.
- Details: `features/avalonia-desktop-phase-1/`, `apps/desktop-avalonia/`

## ADR-20260815-session-token-usage

- Date: 2026-08-15
- Status: Accepted for usage projection; versioned backfill details superseded by ADR-20260819-current-schema-bootstrap
- Context: The desktop footer needs a durable cumulative token-consumption value for the selected session. Usage events are retained, but repeated events contain cumulative turn values and cannot be summed directly without double counting.
- Decision: Project the latest provider-reported input, output, and total usage onto each `turns` row. The Rust SDK exposes a named `session_usage` aggregate. The desktop displays only the compact session total and never opens SQLite or estimates missing provider usage.
- Consequences: Repeated usage updates replace one turn's counters; session totals sum across turns; providers that omit usage contribute zero. The footer remains a low-noise status surface rather than a cost or context dashboard.
- Details: `features/persistence-phase-1/`, `../contracts/agent-sdk/`, `../contracts/sqlite-schema.md`

## ADR-20260815-embedded-runtime-sdk

- Date: 2026-08-15
- Status: Accepted
- Supersedes: ADR-20260808-rust-sdk-client-facade and the client-facing transport portions of ADR-20260808-rust-unified-runtime, ADR-20260808-qt-client-state-boundary, and ADR-20260807-desktop-runtime-scope
- Context: Qt already embeds the Rust static library, but the facade reconstructs REST-like Axum requests and retains a standalone loopback HTTP/SSE server. Future TypeScript and Python packages need a reusable native runtime library, not a network service or duplicated runtime implementation.
- Decision: SunCode's runtime is an embedded Rust SDK only. Hosts call named Rust SDK methods through native bindings. Qt uses the stable C ABI, future TypeScript uses N-API, and future Python uses PyO3 or the stable C ABI. Remove the client-facing HTTP/SSE server, synthetic HTTP dispatch, authentication token, endpoint discovery, and standalone runtime binary. Provider adapters retain outbound HTTPS. One runtime data directory may be owned by one host process; cross-process attach and replacement IPC are out of scope.
- Consequences: SDK errors and outcomes are domain types rather than HTTP statuses; events use direct subscriptions rather than SSE; Qt no longer constructs paths; language SDKs embed the same Rust runtime and never open SQLite or implement runtime behavior. Separate processes cannot share one live runtime unless a future decision introduces an explicit IPC design.
- Details: `features/agent-phase-1/`, `../contracts/agent-sdk/`

## ADR-20260815-built-in-provider-expansion

- Date: 2026-08-15
- Status: Accepted
- Context: Developers need Kimi, Claude, and Gemini in the same Qt coding workflow already used for DeepSeek, Zhipu GLM, and OpenAI.
- Decision: Add Kimi, Claude, and Gemini as trusted built-in runtime providers using the documented OpenAI-compatible chat-completions surfaces. Their stable SunCode model identities are `kimi-k2.7-code`, `claude-opus-5`, and `gemini-3.6-flash`; provider endpoints, wire models, and environment aliases remain runtime configuration.
- Consequences: Existing canonical message, tool, usage, streaming, cancellation, and error normalization code is reused. Provider-native Messages, Responses, and Gemini `generateContent` features remain deferred. Credentials stay provider-keyed in Rust-owned SQLite and Qt remains a presentation client.
- Details: `features/agent-phase-1/`

## ADR-20260815-multi-model-provider-catalog

- Date: 2026-08-15
- Status: Accepted
- Context: A provider can expose many models. The previous provider-global model override could send a different wire model while clients and durable sessions still named the original catalog model.
- Decision: Keep one trusted adapter per provider, register multiple stable model IDs in the Rust catalog, and route each request through a model route carrying the catalog wire model. Remove provider endpoint/model environment overrides; retain only static trusted endpoints and the existing non-interactive credential override path.
- Consequences: `/models` is the source for all selectable models, session and turn records keep stable model IDs, and provider credentials remain provider-scoped. Vendor model discovery and custom user model registration remain deferred.
- Details: `features/agent-phase-1/`

## ADR-20260815-embedded-ripgrep-search

- Date: 2026-08-15
- Status: Accepted
- Context: The built-in Rust content search was a literal in-process directory walk, while the grep tool contract described regular-expression search. Calling an `rg` executable would add an installation, PATH, and child-process dependency to the embedded runtime.
- Decision: Embed ripgrep's reusable Rust crates (`ignore`, `globset`, `grep-regex`, and `grep-searcher`) in the audited operations crate. Use Rust regular expressions, standard ripgrep ignore/hidden-file traversal, bounded project-relative glob filtering, and the existing bounded JSON result contract. Do not invoke an external `rg` process and defer PCRE2.
- Consequences: The desktop runtime has no ripgrep installation prerequisite and remains inside the Rust operation boundary. The search behavior now follows ripgrep standard filters and regex syntax; callers needing literal punctuation must escape it. Command-line-only features and output formats remain outside the operation contract.
- Details: `features/rust-core-phase-1/`, `agent/crates/tools/src/search.rs`

## ADR-20260815-embedded-git2-review

- Date: 2026-08-15
- Status: Superseded by ADR-20261012-desktop-system-git (Git implementation and SDK ownership only).
- Context: The Qt project window needs the actual Git working-tree and index state, but invoking a Git executable would add an installation, PATH, and child-process dependency and allowing Qt to inspect `.git` would violate the SDK ownership boundary.
- Decision: Embed `git2` with vendored libgit2 in the audited Rust operations crate. Expose bounded read-only status and per-file diff methods through the typed Rust SDK and C ABI. Repository discovery may locate a root above the opened project, but every result and requested path remains filtered to the opened project. Qt owns only transient drawer presentation state.
- Consequences: The desktop can review all, staged, unstaged, untracked, renamed, deleted, binary, and conflicted local changes without an installed Git executable or system libgit2. Vendoring increases build time and binary size, and the Qt static-library link must include libgit2's native compression and character-conversion dependencies. Stage, discard, commit, refs, remotes, and credentials require separate policy and recovery designs.
- Details: `features/rust-core-phase-1/`, `agent/crates/tools/src/git.rs`

## ADR-20260812-plaintext-provider-secrets

- Date: 2026-08-12
- Status: Superseded by ADR-20261018-provider-secret-storage
- Context: Provider API keys need one cross-platform persistence path. The prior design used the OS credential store, and an intermediate implementation used a local encryption key beside SQLite. The current desktop release prioritizes a simple embedded implementation over at-rest encryption.
- Decision: Store provider API keys as plaintext values in the Rust-owned SQLite `llm_model_provider.api_key` column. Keep keys out of protocol responses, events, audit records, and logs. Accept explicit environment-variable overrides only in non-interactive mode. Import a legacy macOS Keychain value into an empty provider slot when possible.
- Consequences: API keys are exposed to any process or user that can read the SQLite database and its backups. The runtime must keep database access inside Rust, restrict the data directory where the platform permits it, and never include secret values in diagnostics or serialized DTOs. Reintroducing encryption or an OS credential store requires a new decision record and migration plan.
- Details: `ARCHITECTURE.md`, `contracts/persistence.md`, `contracts/sqlite-schema.md`

## ADR-20260811-built-in-provider-expansion

- Date: 2026-08-11
- Status: Accepted
- Context: The Qt desktop client needs model provider choice while preserving the embedded runtime boundary and runtime-owned credential persistence.
- Decision: Add Zhipu GLM and OpenAI as trusted built-in runtime providers alongside DeepSeek. Zhipu GLM and OpenAI use a shared OpenAI-compatible chat-completions adapter. Stable SunCode model identities are `deepseek-v4-flash`, `glm-5.2`, and `gpt-5.6-sol`.
- Consequences: Provider credentials are provider-keyed and stored by the Rust runtime in SQLite. Qt consumes provider/model availability from the runtime and stores/removes credentials through provider-keyed runtime routes. Third-party provider adapters and OpenAI Responses-native behavior remain deferred.
- Details: `features/agent-phase-1/`

## ADR-20260809-runtime-sdk-layout

- Date: 2026-08-09
- Status: Accepted
- Context: The root `rust/` workspace name described the implementation language instead of the product role. Future TypeScript and Python SDK packages need a home without implying that they own runtime state or duplicate runtime behavior.
- Decision: Rename the product runtime workspace to `agent/`, keep the Rust core at `agent/crates/core`, keep built-in tool definitions and audited operations in the `suncode-tool` package at `agent/crates/tools`, and introduce `sdks/` for future TypeScript and Python language bindings. Keep `contracts/` at the root as the shared protocol and storage contract source.
- Consequences: Repository layout now names responsibilities rather than languages. Qt continues to link the Rust runtime static library through CMake. Future SDKs wrap the native runtime boundary instead of reading SQLite or calling providers directly.
- Details: `ARCHITECTURE.md`

## ADR-20260809-ephemeral-streaming-deltas

- Date: 2026-08-09
- Status: Accepted for streaming behavior; versioned cleanup details superseded by ADR-20260819-current-schema-bootstrap
- Context: OpenCode treats text, reasoning, and tool-input deltas as live projection data rather than durable database records. SunCode was persisting every `assistant.delta`, which made session startup slow when Qt replayed long histories and made token fragments look like part of the durable content model.
- Decision: Streaming deltas are live-only events. The normalized message projection retains final user/assistant/thinking content rather than raw token fragments; current provider context derives tool-role messages from `session_tool_use` under ADR-20260820-session-storage.
- Consequences: Connected clients keep streaming UX, while session replay and startup load compact final messages and durable activity only. Sequence numbers remain monotonic after compaction or delta removal. Rebuilding message projections no longer requires replaying high-volume transient events.
- Details: `../contracts/sqlite-schema.md`

## ADR-20260808-rust-unified-runtime

- Date: 2026-08-08
- Status: Superseded in its client transport and process-topology details by ADR-20260815-embedded-runtime-sdk; Rust ownership remains accepted
- Supersedes: ADR-20260807-runtime-owns-durable-state, ADR-20260807-rust-boundary-rationale, and the process-topology portions of ADR-20260804-foundational-architecture
- Context: The TypeScript runtime plus Rust child split duplicates lifecycle, protocol, recovery, and state coordination without providing OS isolation between processes running as the same user. Phase 1 has one Qt client and benefits more from one ownership model than from a language boundary.
- Decision: Implement Phase 1 as one Rust runtime process. Rust owns provider integration, agent behavior, policy, SQLite, credentials, authenticated HTTP/SSE, and machine operations. Operations retain a narrow internal audited interface but are called in-process. Qt remains the only Phase 1 client. Production TypeScript, Node.js, and runtime-to-core JSON-RPC are removed after parity verification.
- Consequences: SQLite ownership moves to Rust; the client API and current schema remain explicit contracts. The internal operations boundary provides reviewability, not OS isolation. Protocol contracts remain hand-written. Existing TypeScript and stdio code are implementation references, not the final product.
- Details: `ARCHITECTURE.md`

## ADR-20260808-rust-sdk-client-facade

- Date: 2026-08-08
- Status: Superseded by ADR-20260815-embedded-runtime-sdk
- Context: Phase 1 needs the Rust runtime to be reusable by Qt now and by future Web, CLI, and TUI adapters later, without forcing the client boundary to stay network-only.
- Decision: Expose the Rust runtime as an embedded SDK facade for direct client adapters, with Qt as the first consumer. Keep HTTP/SSE as a separate adapter over the same runtime core for compatibility and future non-Qt surfaces. The SDK is an embedding boundary, not a new authority boundary, and it does not change SQLite ownership or the runtime trust model.
- Consequences: Qt can call the Rust core without loopback transport, while Web/CLI/TUI can still use adapter-specific transports over the same runtime. The HTTP contract remains relevant for compatibility and future surfaces, but it is no longer the only Phase 1 client path.
- Details: superseded contract replaced by `../contracts/agent-sdk/README.md`

## ADR-20260808-qt-client-state-boundary

- Date: 2026-08-08
- Status: Superseded in its transport details by ADR-20260815-embedded-runtime-sdk; presentation-state ownership remains accepted
- Context: The Phase 1 desktop needs reconnect, conversation, activity, approvals, touched files, undo, credentials, and diagnostics without becoming a second runtime or reading local state directly.
- Decision: The Qt C++ adapter holds only presentation state and an in-memory runtime credential. All durable state, file content, authority, recovery, provider, and diagnostic facts come from authenticated runtime DTOs and ordered SSE events. Conversation and activity are separate projections over the same event stream; Qt does not derive filesystem diffs by reading the project.
- Consequences: Client restart is recovered through snapshots/replay, and additional client surfaces can reuse the same API. Rich diff computation remains a agent/core-derived future package rather than Qt authority.
- Details: `../contracts/agent-sdk/README.md`

## ADR-20260807-runtime-phase-1-defaults

- Date: 2026-08-07
- Status: Accepted
- Context: The first provider and vertical slice require concrete choices for authentication, message normalization, authorization, and bounded execution.
- Decision: Phase 1 uses DeepSeek V4 with API-key authentication. The canonical provider schema is SunCode-owned, role-based messages containing text content parts; the schema remains extensible, but multimodal content is deferred. The default interactive policy permits read-only project inspection and requires approval for writes, process execution, network access, secret use, destructive operations, and access outside the project. Non-interactive runs deny operations without an explicit profile grant. Default per-turn limits are 32 iterations, 32 tool calls, 10 minutes wall-clock, a configurable cost cap, and 8 MiB total output. Provider-reported token usage is recorded but is not a fixed turn termination threshold.
- Consequences: Provider credentials are user secrets resolved through plaintext SQLite secret records; environment variables are supported only as an explicit CI/script override. Provider adapters translate the canonical schema and never expose vendor payloads to clients. The runtime must enforce every limit and fail closed when authorization or credential resolution is unavailable.
- Details: `contracts/agent-sdk/`, `contracts/persistence.md`

## ADR-20260807-first-provider-deepseek-v4

- Date: 2026-08-07
- Status: Accepted; provider scope superseded in part by `ADR-20260811-built-in-provider-expansion`
- Context: The agent-runtime Phase 1 needs one concrete provider to define the first provider catalog, adapter, streaming normalization, usage handling, and behavioral evaluation slice. Supporting multiple providers before the canonical runtime contracts are proven would widen the implementation surface prematurely.
- Decision: DeepSeek V4 is the first built-in provider/model integration. Its stable SunCode identities are provider `deepseek` and model `deepseek-v4-flash`. The adapter remains trusted runtime code in Phase 1 and is the only provider adapter implemented in the initial vertical slice. The vendor endpoint, wire model identifier, capabilities, limits, pricing, and authentication method remain provider-contract inputs; no vendor-specific details are exposed to clients.
- Consequences: The provider gateway and fixtures are prepared against one concrete adapter boundary. This decision established DeepSeek as the first provider; later built-in provider expansion is governed by `ADR-20260811-built-in-provider-expansion`. Third-party adapters remain out of Phase 1.
- Details: `ARCHITECTURE.md`

## ADR-20260807-trusted-runtime-extension-isolation

- Date: 2026-08-07
- Status: Accepted; MCP exclusion superseded by `ADR-20260908-mcp-server-runtime`
- Context: Treating third-party dependencies and extensions as isolated while they run in the trusted runtime would overstate the security boundary. A worker thread or child process without an OS sandbox still runs with the user's authority. The product needs a small, implementable Phase 1 before adding extension isolation and secret handoff machinery.
- Decision: Phase 1 excludes plugins, MCP servers, and third-party provider adapters from execution. Skills are data and instructions only. When third-party extensions are introduced, they must run in independent child processes and through a Rust-mediated, platform-specific OS sandbox with explicitly reported enforcement. Extension-originated requests carry an extension identity and are re-authorized at the runtime and Rust boundaries.
- Consequences: Extension IPC, sandbox profiles, scoped secret delivery, lifecycle, and failure recovery become prerequisites before third-party extensions are enabled. Built-in providers remain trusted runtime code; the trusted runtime is an explicit threat-model assumption, not an OS-enforced sandbox.
- Details: `ARCHITECTURE.md` sections 3.4, 9.5, and 14.1

## ADR-20260807-durable-stream-separation

- Date: 2026-08-07
- Status: Accepted; durable client-sync cursor superseded by ADR-20260819-current-schema-bootstrap
- Context: A single append-only journal was serving audit, conversation content, client synchronization, and crash recovery. Those consumers have contradictory retention needs: audit wants immutability and long life, conversation wants compaction, client sync wants only the recent tail, recovery wants bounded size. Any retention rule written for one damaged another, and the requirement that projections be deterministically rebuildable from the journal conflicted with the requirement that the journal be compactable.
- Decision: Split durable runtime state into three streams with independent lifetimes: an immutable audit log of authority decisions, a compactable session content store holding messages and tool results, and a disposable client synchronization cursor. Session content is the rebuild source for projections; audit is never rewritten; sync state is recreatable from content and never a source of truth.
- Consequences: Retention, compaction, and export are specified per stream. Compaction can rewrite conversation history without touching the audit record. "Deterministically rebuildable" applies only to projections over the content store, not to the audit log. Anything crossing streams needs an explicit correlation identifier rather than a shared sequence.
- Details: `ARCHITECTURE.md` section 7

## ADR-20260807-tool-call-state-machine

- Date: 2026-08-07
- Status: Accepted
- Context: The Phase 1 turn state machine was a single linear sequence through `awaiting_tool` and `executing_tool`. Every current major provider can return several tool calls in one assistant message, which that shape cannot represent: it has no state for three concurrent calls where one needs approval, one has timed out, and one has finished. The same sequence also placed `executing_tool` before `awaiting_approval`, contradicting the authority model.
- Decision: Model a turn as a two-level machine. The turn-level machine tracks conversation progress; each tool call gets an independent child machine with its own lifecycle, and the turn state is a function of its children. Approval always precedes execution.
- Consequences: Multiple tool calls per assistant message work in Phase 1. Per-call cancellation, timeout, and unknown-completion are expressible without special cases. Phase 1 still executes child calls sequentially by policy, so concurrency remains a scheduling change rather than a state-model change. Event payloads carry a tool-call identifier distinct from the turn identifier.
- Details: `ARCHITECTURE.md` section 8

## ADR-20260807-hand-written-protocol-contracts

- Date: 2026-08-07
- Status: Accepted; shared-vector portion superseded by ADR-20260826-contract-fixture-cleanup
- Supersedes: the code-generation portion of ADR-20260804-foundational-architecture
- Context: The foundation required JSON Schema and OpenRPC as canonical sources with deterministic generated Rust and TypeScript types, plus fixture equivalence across every language binding. With two protocol boundaries and several planned client languages, maintaining generators and cross-language fixture matrices was set to cost more than the protocol implementations themselves, before any product behavior existed.
- Decision: Protocol contracts are prose and schema documents that define messages, ordering, and error semantics. Each language implements its own types and validation by hand. No generator, and no generated-artifact drift check in CI.
- Consequences: Contract documents are the human-readable source of truth but are not machine-enforced. Each implementation verifies its contract behavior with focused tests instead of generated types or unconsumed fixtures. Adding a protocol field is a documented change plus a hand edit in each implementation.
- Details: `ARCHITECTURE.md` sections 5 and 11

## ADR-20260807-desktop-runtime-scope

- Date: 2026-08-07
- Status: Product-positioning conclusion superseded by ADR-20260819-general-purpose-coding-agent; network-client-boundary consequence superseded by ADR-20260815-embedded-runtime-sdk; Phase 1 desktop scope remains accepted
- Amends: ADR-20260804-foundational-architecture
- Context: The foundation treated desktop and cloud-hosted execution as equally weighted Phase 1 deployment modes. Carrying hosting through every document forced tenancy, ingress, remote identity, and KMS concerns into designs for subsystems that had no implementation.
- Decision: The Phase 1 runtime and OS core run on the user's machine, and hosted execution is out of current scope. Retain two properties that keep hosting possible later without designing for it now: client boundaries stay explicit, and authority checks never assume the caller is trusted merely because it runs in the same environment.
- Consequences: Tenancy, ingress, remote identity, cloud KMS, workspace provisioning, and sandbox-host infrastructure leave all current designs. Client authentication is a local-credential problem. The credential store is SQLite-backed local secret records. Cost and complexity drop across every package. Reintroducing hosting requires a new decision record.
- Details: `PRODUCT.md`, `ARCHITECTURE.md` section 4

## ADR-20260807-domain-vocabulary

- Date: 2026-08-07
- Status: Accepted
- Context: The UI used "project" and "task" while the runtime used "workspace" and "session" for the same two concepts, with an amendment explicitly endorsing the split. Renaming the two most central nouns at a layer boundary creates persistent ambiguity in documents, protocol messages, and logs.
- Decision: One vocabulary in all layers, protocols, and interfaces. A **project** is a directory tree the user has opened. A **session** is one conversation against one project. A **turn** is one user submission and its execution. Consistency with the user-facing term takes priority over internal convention.
- Consequences: "Workspace" and "task" are retired as domain nouns. "Workspace" survives only for build-tool workspaces such as Cargo and pnpm.
