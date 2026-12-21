//! Per-project language-server runtime: lazy start, reconciliation against
//! the desired configuration, document sync, and semantic requests.
//!
//! Each `(project, server)` pair owns one slot. A per-pair start lock makes
//! concurrent callers share one launch, and a slot's generation discards late
//! results from a replaced server.

use crate::spec::{ServerSource, ServerSpec};
use crate::{
    connect, match_root_marker, Client, ConnectionConfig, PositionEncoding, ServerCapabilities,
};
use serde::{Deserialize, Serialize};
use serde_json::{json, Map, Value};
use std::{
    collections::HashMap,
    path::{Path, PathBuf},
    sync::{
        atomic::{AtomicBool, Ordering},
        Arc,
    },
};
use suncode_common::tool::PathScopes;
use suncode_common::BusinessError;
use tokio::sync::Mutex as AsyncMutex;
use tokio_util::sync::CancellationToken;
use url::Url;

const MAX_NORMALIZED_ITEMS: usize = 500;

/// Start locks keyed by (project id, language server id).
type StartLocks = std::sync::Mutex<HashMap<(String, String), Arc<AsyncMutex<()>>>>;

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "snake_case")]
pub enum LanguageServerRuntimeState {
    NotStarted,
    Disabled,
    Starting,
    Indexing,
    Ready,
    Failed,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub struct LanguageServerRuntimeStatus {
    pub state: LanguageServerRuntimeState,
    pub capability_count: usize,
    pub error: Option<String>,
}

#[derive(Clone)]
pub struct LspRuntime {
    inner: Arc<Inner>,
}

struct Inner {
    source: Arc<dyn ServerSource>,
    projects: AsyncMutex<HashMap<String, ProjectRuntime>>,
    /// One lock per (project, server) so concurrent callers wait for an in-flight
    /// start instead of launching a second server process. Entries are bounded by
    /// projects × configured servers and are kept for the manager's lifetime.
    start_locks: StartLocks,
    closed: AtomicBool,
}

struct ProjectRuntime {
    root: PathBuf,
    slots: HashMap<String, RuntimeSlot>,
}

struct RuntimeSlot {
    generation: u64,
    revision: u64,
    state: LanguageServerRuntimeState,
    error: Option<String>,
    client: Option<Client>,
}

#[derive(Debug, Clone, Copy)]
pub(crate) enum SemanticOperation {
    Diagnostics,
    Definition,
    References,
    Hover,
    Symbols,
}

pub(crate) struct SemanticRequest<'a> {
    pub project_id: &'a str,
    pub project_root: &'a Path,
    /// Root the document was resolved under; the file must stay inside it.
    pub scope_root: &'a Path,
    pub display_path: &'a str,
    pub document: &'a Path,
    pub language_id: &'a str,
    pub text: &'a str,
    pub line: Option<u32>,
    pub column: Option<u32>,
    pub operation: SemanticOperation,
    pub paths: &'a dyn PathScopes,
}

impl LspRuntime {
    pub fn new(source: Arc<dyn ServerSource>) -> Self {
        Self {
            inner: Arc::new(Inner {
                source,
                projects: AsyncMutex::new(HashMap::new()),
                start_locks: std::sync::Mutex::new(HashMap::new()),
                closed: AtomicBool::new(false),
            }),
        }
    }

    pub async fn activate_project(
        &self,
        project_id: &str,
        root: &Path,
    ) -> Result<(), BusinessError> {
        self.ensure_open()?;
        let created = {
            let mut projects = self.inner.projects.lock().await;
            if let Some(runtime) = projects.get_mut(project_id) {
                runtime.root = root.to_path_buf();
                false
            } else {
                projects.insert(
                    project_id.to_string(),
                    ProjectRuntime {
                        root: root.to_path_buf(),
                        slots: HashMap::new(),
                    },
                );
                true
            }
        };
        if !created {
            return Ok(());
        }
        for server in self
            .inner
            .source
            .servers(project_id)?
            .into_iter()
            .filter(|server| server.enabled)
        {
            let manager = self.clone();
            let project_id = project_id.to_string();
            tokio::spawn(async move {
                let _ = manager.ensure_server(&project_id, server).await;
            });
        }
        Ok(())
    }

    pub async fn reconcile_project(
        &self,
        project_id: &str,
        language_server_id: &str,
    ) -> Result<(), BusinessError> {
        let desired = self.inner.source.server(project_id, language_server_id)?;
        match desired {
            Some(server) if server.enabled => {
                // Persistence is already committed before reconciliation. A launch failure is
                // retained on the runtime slot and surfaced through status instead of turning
                // a successful configuration mutation into an ambiguous SDK failure.
                let _ = self.start_server(project_id, server).await;
            }
            _ => self.retire_server(project_id, language_server_id).await,
        }
        Ok(())
    }

    pub async fn retry(
        &self,
        project_id: &str,
        language_server_id: &str,
    ) -> Result<(), BusinessError> {
        let server = self
            .inner
            .source
            .server(project_id, language_server_id)?
            .ok_or_else(|| BusinessError::missing("language_server"))?;
        if !server.enabled {
            return Err(BusinessError::new(
                "language_server_disabled",
                "Language server is disabled",
            ));
        }
        self.start_server(project_id, server).await
    }

    pub async fn status(
        &self,
        project_id: Option<&str>,
        server: &ServerSpec,
    ) -> LanguageServerRuntimeStatus {
        if !server.enabled {
            return LanguageServerRuntimeStatus {
                state: LanguageServerRuntimeState::Disabled,
                capability_count: 0,
                error: None,
            };
        }
        let Some(project_id) = project_id else {
            return LanguageServerRuntimeStatus {
                state: LanguageServerRuntimeState::NotStarted,
                capability_count: 0,
                error: None,
            };
        };
        let (state, error, client) = {
            let projects = self.inner.projects.lock().await;
            let Some(slot) = projects
                .get(project_id)
                .and_then(|runtime| runtime.slots.get(&server.server_id))
            else {
                return LanguageServerRuntimeStatus {
                    state: LanguageServerRuntimeState::NotStarted,
                    capability_count: 0,
                    error: None,
                };
            };
            (slot.state.clone(), slot.error.clone(), slot.client.clone())
        };
        let capability_count = match client {
            Some(client) => capability_count(&client.capabilities().await),
            None => 0,
        };
        LanguageServerRuntimeStatus {
            state,
            capability_count,
            error,
        }
    }

    fn start_lock(&self, project_id: &str, language_server_id: &str) -> Arc<AsyncMutex<()>> {
        let mut locks = self
            .inner
            .start_locks
            .lock()
            .unwrap_or_else(std::sync::PoisonError::into_inner);
        locks
            .entry((project_id.to_string(), language_server_id.to_string()))
            .or_default()
            .clone()
    }

    async fn needs_start(&self, project_id: &str, server: &ServerSpec) -> bool {
        let projects = self.inner.projects.lock().await;
        projects
            .get(project_id)
            .and_then(|runtime| runtime.slots.get(&server.server_id))
            .is_none_or(|slot| {
                slot.client.as_ref().is_none_or(Client::is_closed)
                    || slot.revision != server.revision
            })
    }

    /// Starts the server only if no usable client exists, waiting for any start
    /// already in flight for the same project and server.
    async fn ensure_server(
        &self,
        project_id: &str,
        server: ServerSpec,
    ) -> Result<(), BusinessError> {
        let lock = self.start_lock(project_id, &server.server_id);
        let _guard = lock.lock().await;
        if !self.needs_start(project_id, &server).await {
            return Ok(());
        }
        self.start_server_locked(project_id, server).await
    }

    /// Unconditionally (re)starts the server, used for retry and reconciliation.
    async fn start_server(
        &self,
        project_id: &str,
        server: ServerSpec,
    ) -> Result<(), BusinessError> {
        let lock = self.start_lock(project_id, &server.server_id);
        let _guard = lock.lock().await;
        self.start_server_locked(project_id, server).await
    }

    async fn start_server_locked(
        &self,
        project_id: &str,
        server: ServerSpec,
    ) -> Result<(), BusinessError> {
        self.ensure_open()?;
        let prepared = {
            let mut projects = self.inner.projects.lock().await;
            let runtime = projects
                .get_mut(project_id)
                .ok_or_else(|| BusinessError::missing("project_runtime"))?;
            let marker_matches = server.root_markers.is_empty()
                || match_root_marker(&runtime.root, &server.root_markers).is_some();
            let previous = runtime.slots.remove(&server.server_id);
            let generation = previous
                .as_ref()
                .map(|slot| slot.generation.saturating_add(1))
                .unwrap_or(1);
            let old_client = previous.and_then(|slot| slot.client);
            runtime.slots.insert(
                server.server_id.clone(),
                RuntimeSlot {
                    generation,
                    revision: server.revision,
                    state: if marker_matches {
                        LanguageServerRuntimeState::Starting
                    } else {
                        LanguageServerRuntimeState::NotStarted
                    },
                    error: None,
                    client: None,
                },
            );
            marker_matches.then(|| (runtime.root.clone(), generation, old_client))
        };
        let Some((root, generation, old_client)) = prepared else {
            return Ok(());
        };
        if let Some(client) = old_client {
            client.close().await;
        }
        let result = connect(
            ConnectionConfig {
                command: server.command.clone(),
                arguments: server.arguments.clone(),
                working_directory: root.clone(),
                environment: server.environment.clone(),
                initialization_options: server.initialization_options.clone(),
                configuration: server.configuration.clone(),
                startup_timeout: server.startup_timeout,
                request_timeout: server.request_timeout,
            },
            &root,
        )
        .await;
        let stale_client = {
            let mut projects = self.inner.projects.lock().await;
            if let Some(slot) = projects
                .get_mut(project_id)
                .and_then(|runtime| runtime.slots.get_mut(&server.server_id))
            {
                if slot.generation != generation || slot.revision != server.revision {
                    result.ok()
                } else {
                    match result {
                        Ok(client) => {
                            slot.state = LanguageServerRuntimeState::Indexing;
                            slot.error = None;
                            slot.client = Some(client);
                            None
                        }
                        Err(error) => {
                            slot.state = LanguageServerRuntimeState::Failed;
                            slot.error = Some(error.message.clone());
                            return Err(error);
                        }
                    }
                }
            } else {
                result.ok()
            }
        };
        if let Some(client) = stale_client {
            client.close().await;
        }
        Ok(())
    }

    pub async fn shutdown(&self) {
        if self.inner.closed.swap(true, Ordering::AcqRel) {
            return;
        }
        let clients = {
            let mut projects = self.inner.projects.lock().await;
            projects
                .drain()
                .flat_map(|(_, project)| project.slots.into_values())
                .filter_map(|slot| slot.client)
                .collect::<Vec<_>>()
        };
        for client in clients {
            client.close().await;
        }
    }

    fn ensure_open(&self) -> Result<(), BusinessError> {
        if self.inner.closed.load(Ordering::Acquire) {
            Err(BusinessError::new(
                "agent_shutting_down",
                "agent shutdown is in progress",
            ))
        } else {
            Ok(())
        }
    }

    async fn retire_server(&self, project_id: &str, language_server_id: &str) {
        let client = self
            .inner
            .projects
            .lock()
            .await
            .get_mut(project_id)
            .and_then(|runtime| runtime.slots.remove(language_server_id))
            .and_then(|slot| slot.client);
        if let Some(client) = client {
            client.close().await;
        }
    }

    pub(crate) async fn execute(
        &self,
        request: SemanticRequest<'_>,
        cancellation: CancellationToken,
    ) -> Result<Value, BusinessError> {
        self.activate_project(request.project_id, request.project_root)
            .await?;
        let server = self
            .inner
            .source
            .servers(request.project_id)?
            .into_iter()
            .find(|server| {
                server.enabled
                    && root_markers_match(request.project_root, &server.root_markers)
                    && server
                        .language_ids
                        .iter()
                        .any(|value| value.eq_ignore_ascii_case(request.language_id))
            })
            .ok_or_else(|| {
                BusinessError::new(
                    "lsp_server_unavailable",
                    format!(
                        "No enabled language server is configured for `{}`",
                        request.language_id
                    ),
                )
            })?;
        self.ensure_server(request.project_id, server.clone())
            .await?;
        let client = {
            let projects = self.inner.projects.lock().await;
            projects
                .get(request.project_id)
                .and_then(|runtime| runtime.slots.get(&server.server_id))
                .and_then(|slot| slot.client.clone())
                .ok_or_else(|| {
                    BusinessError::new(
                        "lsp_server_unavailable",
                        "Language server is not ready for this project",
                    )
                })?
        };
        let canonical = request
            .document
            .canonicalize()
            .map_err(|_| BusinessError::new("path_unavailable", "path is unavailable"))?;
        if !canonical.starts_with(request.scope_root) {
            return Err(BusinessError::new(
                "scope_denied",
                "path is outside the authorized source root",
            ));
        }
        let uri = Url::from_file_path(&canonical)
            .map_err(|_| BusinessError::invalid("path could not be converted to a file URI"))?
            .to_string();
        client
            .sync_document(&uri, request.language_id, request.text)
            .await?;
        let capabilities = client.capabilities().await;
        let (line, character) = match (request.line, request.column) {
            (Some(line), Some(column)) => {
                position(request.text, line, column, capabilities.position_encoding)?
            }
            _ => (0, 0),
        };
        let raw = match request.operation {
            SemanticOperation::Diagnostics => client.diagnostics(&uri, cancellation).await?,
            SemanticOperation::Definition if capabilities.definition => {
                client
                    .definition(&uri, line, character, cancellation)
                    .await?
            }
            SemanticOperation::References if capabilities.references => {
                client
                    .references(&uri, line, character, cancellation)
                    .await?
            }
            SemanticOperation::Hover if capabilities.hover => {
                client.hover(&uri, line, character, cancellation).await?
            }
            SemanticOperation::Symbols if capabilities.document_symbols => {
                client.document_symbols(&uri, cancellation).await?
            }
            _ => {
                return Err(BusinessError::new(
                    "lsp_capability_unavailable",
                    "Language server does not advertise the requested capability",
                ))
            }
        };
        {
            let mut projects = self.inner.projects.lock().await;
            if let Some(slot) = projects
                .get_mut(request.project_id)
                .and_then(|runtime| runtime.slots.get_mut(&server.server_id))
            {
                slot.state = LanguageServerRuntimeState::Ready;
                slot.error = None;
            }
        }
        Ok(normalize_result(request.display_path, raw, request.paths))
    }
}

fn root_markers_match(project_root: &Path, root_markers: &[String]) -> bool {
    root_markers.is_empty() || match_root_marker(project_root, root_markers).is_some()
}

fn capability_count(capabilities: &ServerCapabilities) -> usize {
    [
        capabilities.pull_diagnostics,
        capabilities.definition,
        capabilities.references,
        capabilities.hover,
        capabilities.document_symbols,
    ]
    .into_iter()
    .filter(|value| *value)
    .count()
}

fn position(
    text: &str,
    line: u32,
    column: u32,
    encoding: PositionEncoding,
) -> Result<(u32, u32), BusinessError> {
    if line == 0 || column == 0 {
        return Err(BusinessError::invalid("line and column must be one-based"));
    }
    let line_index =
        usize::try_from(line - 1).map_err(|_| BusinessError::invalid("line invalid"))?;
    let source_line = text
        .split('\n')
        .nth(line_index)
        .ok_or_else(|| BusinessError::invalid("line is beyond the end of the file"))?
        .trim_end_matches('\r');
    let character_count =
        usize::try_from(column - 1).map_err(|_| BusinessError::invalid("column invalid"))?;
    let prefix = source_line
        .chars()
        .take(character_count)
        .collect::<String>();
    if prefix.chars().count() != character_count {
        return Err(BusinessError::invalid(
            "column is beyond the end of the line",
        ));
    }
    let character = match encoding {
        PositionEncoding::Utf8 => prefix.len(),
        PositionEncoding::Utf16 => prefix.encode_utf16().count(),
        PositionEncoding::Utf32 => prefix.chars().count(),
    };
    Ok((line - 1, u32::try_from(character).unwrap_or(u32::MAX)))
}

fn normalize_value(value: &mut Value, paths: &dyn PathScopes) {
    match value {
        Value::Array(values) => {
            values.truncate(MAX_NORMALIZED_ITEMS);
            for value in values {
                normalize_value(value, paths);
            }
        }
        Value::Object(object) => {
            normalize_uri_key(object, "uri", paths);
            normalize_uri_key(object, "targetUri", paths);
            for key in [
                "range",
                "selectionRange",
                "targetRange",
                "targetSelectionRange",
            ] {
                if let Some(range) = object.get_mut(key) {
                    normalize_range(range);
                }
            }
            for value in object.values_mut() {
                normalize_value(value, paths);
            }
        }
        _ => {}
    }
}

/// Replaces a file URI with its model-facing path, or marks it external so
/// absolute paths outside the authorized roots are never exposed.
fn normalize_uri_key(object: &mut Map<String, Value>, key: &str, paths: &dyn PathScopes) {
    let Some(uri) = object
        .remove(key)
        .and_then(|value| value.as_str().map(str::to_string))
    else {
        return;
    };
    let normalized = Url::parse(&uri)
        .ok()
        .and_then(|uri| uri.to_file_path().ok())
        .and_then(|path| paths.display_path(&path));
    match normalized {
        Some(path) => {
            object.insert("path".into(), json!(path));
        }
        None => {
            object.insert("external".into(), json!(true));
        }
    }
}

fn normalize_range(value: &mut Value) {
    let Some(object) = value.as_object_mut() else {
        return;
    };
    for endpoint in ["start", "end"] {
        let Some(position) = object.get_mut(endpoint).and_then(Value::as_object_mut) else {
            continue;
        };
        if let Some(line) = position.get_mut("line") {
            if let Some(value) = line.as_u64() {
                *line = json!(value.saturating_add(1));
            }
        }
        if let Some(character) = position.get_mut("character") {
            if let Some(value) = character.as_u64() {
                *character = json!(value.saturating_add(1));
            }
        }
    }
}

/// Maps server URIs to model-facing paths, converts ranges to one-based
/// positions, and bounds the result size.
fn normalize_result(display_path: &str, mut value: Value, paths: &dyn PathScopes) -> Value {
    normalize_value(&mut value, paths);
    if let Some(items) = value.as_array_mut() {
        items.truncate(MAX_NORMALIZED_ITEMS);
    }
    json!({"path":display_path,"result":value})
}

pub fn is_lsp_tool(name: &str) -> bool {
    matches!(
        name,
        "lsp_diagnostics" | "lsp_definition" | "lsp_references" | "lsp_hover" | "lsp_symbols"
    )
}

pub(crate) fn operation(name: &str) -> Option<SemanticOperation> {
    match name {
        "lsp_diagnostics" => Some(SemanticOperation::Diagnostics),
        "lsp_definition" => Some(SemanticOperation::Definition),
        "lsp_references" => Some(SemanticOperation::References),
        "lsp_hover" => Some(SemanticOperation::Hover),
        "lsp_symbols" => Some(SemanticOperation::Symbols),
        _ => None,
    }
}

pub(crate) fn infer_language_id(path: &str) -> Option<&'static str> {
    let path = path.to_ascii_lowercase();
    let extension = path.rsplit('.').next().unwrap_or_default();
    match extension {
        "rs" => Some("rust"),
        "go" => Some("go"),
        "py" | "pyi" => Some("python"),
        "ts" => Some("typescript"),
        "tsx" => Some("typescriptreact"),
        "js" | "mjs" | "cjs" => Some("javascript"),
        "jsx" => Some("javascriptreact"),
        "cs" => Some("csharp"),
        "c" | "h" => Some("c"),
        "cc" | "cpp" | "cxx" | "hpp" => Some("cpp"),
        "java" => Some("java"),
        "kt" | "kts" => Some("kotlin"),
        "swift" => Some("swift"),
        "rb" => Some("ruby"),
        "php" => Some("php"),
        "lua" => Some("lua"),
        "zig" => Some("zig"),
        "ex" | "exs" => Some("elixir"),
        "vue" => Some("vue"),
        "svelte" => Some("svelte"),
        "json" => Some("json"),
        "yaml" | "yml" => Some("yaml"),
        "toml" => Some("toml"),
        _ => None,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[cfg(unix)]
    use std::time::Duration;

    #[cfg(unix)]
    #[tokio::test]
    async fn concurrent_starts_launch_one_server_process() {
        let root = tempfile::tempdir().unwrap();
        let log = root.path().join("launches.log");
        let script = root.path().join("fake-lsp.sh");
        // Records each launch, answers `initialize` (request id 1), then idles.
        std::fs::write(
            &script,
            "echo started >> \"$1\"\nsleep 0.3\nbody='{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"capabilities\":{}}}'\nprintf 'Content-Length: %d\\r\\n\\r\\n%s' \"${#body}\" \"$body\"\ncat > /dev/null\n",
        )
        .unwrap();
        let server = ServerSpec {
            server_id: "fake".into(),
            enabled: true,
            revision: 1,
            command: "/bin/sh".into(),
            arguments: vec![script.display().to_string(), log.display().to_string()],
            language_ids: vec!["fake".into()],
            root_markers: Vec::new(),
            initialization_options: json!({}),
            configuration: json!({}),
            environment: Default::default(),
            startup_timeout: Duration::from_secs(5),
            request_timeout: Duration::from_secs(1),
        };
        struct Fixed(ServerSpec);
        impl ServerSource for Fixed {
            fn servers(&self, _: &str) -> Result<Vec<ServerSpec>, BusinessError> {
                Ok(vec![self.0.clone()])
            }
            fn server(&self, _: &str, _: &str) -> Result<Option<ServerSpec>, BusinessError> {
                Ok(Some(self.0.clone()))
            }
        }
        let manager = LspRuntime::new(Arc::new(Fixed(server.clone())));
        manager
            .activate_project("project", root.path())
            .await
            .unwrap();
        let starts = (0..3).map(|_| manager.ensure_server("project", server.clone()));
        for result in futures_util::future::join_all(starts).await {
            result.unwrap();
        }
        // Let the background start from activation finish too.
        manager
            .ensure_server("project", server.clone())
            .await
            .unwrap();
        let launches = std::fs::read_to_string(&log).unwrap();
        assert_eq!(launches.lines().count(), 1, "launches: {launches:?}");
        manager.shutdown().await;
    }

    #[test]
    fn converts_one_based_unicode_positions() {
        assert_eq!(
            position("a😀b", 1, 3, PositionEncoding::Utf8).unwrap(),
            (0, 5)
        );
        assert_eq!(
            position("a😀b", 1, 3, PositionEncoding::Utf16).unwrap(),
            (0, 3)
        );
        assert_eq!(
            position("a😀b", 1, 3, PositionEncoding::Utf32).unwrap(),
            (0, 2)
        );
    }

    #[test]
    fn maps_common_extensions_to_language_ids() {
        assert_eq!(infer_language_id("src/lib.rs"), Some("rust"));
        assert_eq!(infer_language_id("src/App.tsx"), Some("typescriptreact"));
        assert_eq!(infer_language_id("README"), None);
    }

    #[test]
    fn root_markers_limit_server_selection() {
        let root =
            std::env::temp_dir().join(format!("suncode-lsp-root-markers-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&root);
        std::fs::create_dir_all(&root).unwrap();
        std::fs::write(root.join("Cargo.toml"), "[package]\nname = \"sample\"\n").unwrap();

        assert!(root_markers_match(&root, &[]));
        assert!(root_markers_match(&root, &["Cargo.toml".into()]));
        assert!(!root_markers_match(&root, &["package.json".into()]));

        std::fs::remove_dir_all(root).unwrap();
    }

    #[test]
    fn results_use_model_facing_paths_and_one_based_ranges() {
        struct Paths(PathBuf);
        impl PathScopes for Paths {
            fn resolve(&self, _: &str) -> Result<suncode_common::tool::ScopedPath, BusinessError> {
                unreachable!()
            }
            fn display_path(&self, path: &Path) -> Option<String> {
                path.strip_prefix(&self.0)
                    .ok()
                    .map(|relative| relative.to_string_lossy().replace('\\', "/"))
            }
        }
        let directory = tempfile::tempdir().unwrap();
        let paths = Paths(directory.path().join("project"));
        let uri = |path| {
            Url::from_file_path(directory.path().join(path))
                .unwrap()
                .to_string()
        };
        let raw = json!([
            {"uri":uri("project/src/lib.rs"),"range":{"start":{"line":0,"character":4},"end":{"line":0,"character":9}}},
            {"uri":uri("elsewhere/secret.rs"),"range":{"start":{"line":2,"character":0},"end":{"line":2,"character":1}}}
        ]);
        let result = normalize_result("src/main.rs", raw, &paths);
        assert_eq!(result["path"], "src/main.rs");
        assert_eq!(result["result"][0]["path"], "src/lib.rs");
        assert_eq!(
            result["result"][0]["range"]["start"],
            json!({"line":1,"character":5})
        );
        assert_eq!(result["result"][1]["external"], true);
        assert!(!result.to_string().contains("elsewhere"));
    }
}
