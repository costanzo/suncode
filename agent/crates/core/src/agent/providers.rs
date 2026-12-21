//! Tool providers registered with the agent, and the core's implementations
//! of the provider context: path scopes, live output, and cancellation.
//!
//! Tool sources implement `suncode_common::tool::ToolProvider` in their own
//! crates. The core routes calls to them by name and keeps policy, approval,
//! auditing, and events. Turn-level tools (`question`, `todowrite`, `skill`,
//! `delegate_agent`) stay in the core because they act on the turn itself.

use super::services::TurnServices;
use super::{EventPayload, ToolOutputPayload};
use base64::{engine::general_purpose::STANDARD, Engine};
use serde_json::Value;
use std::{
    path::{Component, Path},
    sync::Arc,
};
use suncode_common::tool::{
    BoxFuture, Cancellation, CatalogContext, Document, DocumentReader, PathScopes, ScopedPath,
    ToolDefinition, ToolOutput, ToolProvider,
};
use suncode_common::BusinessError;
use suncode_data::Store;
use tokio_util::sync::CancellationToken;

#[derive(Clone, Default)]
pub(super) struct ToolProviders(Vec<Arc<dyn ToolProvider>>);

impl ToolProviders {
    pub(super) fn new(providers: Vec<Arc<dyn ToolProvider>>) -> Self {
        Self(providers)
    }

    /// The provider that handles `name`, if any.
    pub(super) fn find(&self, name: &str) -> Option<&dyn ToolProvider> {
        self.0
            .iter()
            .find(|provider| provider.owns(name))
            .map(Arc::as_ref)
    }

    /// Tools advertised by every provider, in registration order.
    pub(super) async fn catalog(&self, context: &CatalogContext<'_>) -> Vec<ToolDefinition> {
        let mut definitions = Vec::new();
        for provider in &self.0 {
            definitions.extend(provider.catalog(context).await);
        }
        definitions
    }
}

/// Adapts the turn's Tokio token to the runtime-neutral provider interface.
pub(super) struct TokenCancellation(pub(super) CancellationToken);

impl Cancellation for TokenCancellation {
    fn is_cancelled(&self) -> bool {
        self.0.is_cancelled()
    }

    fn cancelled(&self) -> BoxFuture<'_, ()> {
        Box::pin(self.0.cancelled())
    }
}

const DEPENDENCY_PREFIX: &str = "dependency:";

/// Splits `dependency:<id>/<relative>` into its parts; the relative part
/// defaults to `.`. `None` for paths without the prefix or without an id.
pub(super) fn dependency_path(path: &str) -> Option<(&str, &str)> {
    let value = path.strip_prefix(DEPENDENCY_PREFIX)?;
    let (dependency_id, relative_path) = value.split_once('/').unwrap_or((value, "."));
    if dependency_id.is_empty() {
        return None;
    }
    Some((dependency_id, relative_path))
}

/// Resolves `dependency:` aliases against the project's registered
/// dependencies, and maps absolute paths inside the project or a registered
/// dependency to their scoped relative form. Other paths stay
/// project-relative; other absolute paths are denied.
pub(super) struct StorePathScopes<'a> {
    pub(super) store: &'a Store,
    pub(super) project_id: &'a str,
    /// Canonical project root, for mapping absolute paths back.
    pub(super) project_root: &'a std::path::Path,
}

impl StorePathScopes<'_> {
    fn resolve_absolute(&self, path: &std::path::Path) -> Result<ScopedPath, BusinessError> {
        let denied = || {
            BusinessError::new(
                "scope_denied",
                "absolute paths must be inside the project or a registered dependency",
            )
        };
        if path
            .components()
            .any(|component| matches!(component, std::path::Component::ParentDir))
        {
            return Err(denied());
        }
        // Compare the path as given and its canonical form, so aliases such as
        // `/tmp` for `/private/tmp` still match.
        let candidates = std::iter::once(path.to_path_buf())
            .chain(canonical_prefix(path))
            .collect::<Vec<_>>();
        let relative = |root: &std::path::Path| {
            candidates.iter().find_map(|candidate| {
                candidate.strip_prefix(root).ok().map(|relative| {
                    let relative = relative.to_string_lossy().replace('\\', "/");
                    if relative.is_empty() {
                        ".".to_string()
                    } else {
                        relative
                    }
                })
            })
        };
        if let Some(relative) = relative(self.project_root) {
            return Ok(ScopedPath::Project { relative });
        }
        for dependency in self.store.project_dependencies(self.project_id)? {
            if let Some(relative) = relative(std::path::Path::new(&dependency.canonical_root)) {
                return Ok(ScopedPath::Dependency {
                    dependency_id: dependency.dependency_id,
                    root: dependency.canonical_root.into(),
                    relative,
                });
            }
        }
        Err(denied())
    }
}

/// `path` with its longest existing ancestor canonicalized, so paths to files
/// that do not exist yet still resolve.
fn canonical_prefix(path: &std::path::Path) -> Option<std::path::PathBuf> {
    let mut existing = path;
    let mut missing = Vec::new();
    loop {
        if let Ok(canonical) = existing.canonicalize() {
            return Some(
                missing
                    .iter()
                    .rev()
                    .fold(canonical, |path, part| path.join(part)),
            );
        }
        missing.push(existing.file_name()?);
        existing = existing.parent()?;
    }
}

/// File URIs drop the verbatim prefix from canonical Windows paths. Match
/// the drive or UNC share lexically, without probing a server-supplied path.
fn display_relative<'a>(path: &'a Path, root: &Path) -> Option<&'a Path> {
    if let Ok(relative) = path.strip_prefix(root) {
        return Some(relative);
    }
    #[cfg(windows)]
    {
        use std::path::Prefix;
        let mut path = path.components();
        let mut root = root.components();
        let (Component::Prefix(prefix), Component::Prefix(base)) = (path.next()?, root.next()?)
        else {
            return None;
        };
        match (prefix.kind(), base.kind()) {
            (Prefix::Disk(a), Prefix::VerbatimDisk(b)) if a == b => {}
            (Prefix::UNC(host, share), Prefix::VerbatimUNC(server, name))
                if host.eq_ignore_ascii_case(server) && share == name => {}
            _ => return None,
        }
        // A bare verbatim UNC share has an implicit root with no separator.
        if path.next()? != Component::RootDir {
            return None;
        }
        match root.next() {
            Some(Component::RootDir) => {}
            None if matches!(base.kind(), Prefix::VerbatimUNC(_, _)) => {}
            _ => return None,
        }
        path.as_path().strip_prefix(root.as_path()).ok()
    }
    #[cfg(not(windows))]
    None
}

impl PathScopes for StorePathScopes<'_> {
    fn resolve(&self, path: &str) -> Result<ScopedPath, BusinessError> {
        if !path.starts_with(DEPENDENCY_PREFIX) {
            if std::path::Path::new(path).is_absolute() {
                return self.resolve_absolute(std::path::Path::new(path));
            }
            return Ok(ScopedPath::Project {
                relative: path.to_string(),
            });
        }
        let (dependency_id, relative) = dependency_path(path).ok_or_else(|| {
            BusinessError::new(
                "invalid_arguments",
                "dependency path must include a dependency ID",
            )
        })?;
        let dependency = self
            .store
            .project_dependency_by_id(self.project_id, dependency_id)?
            .ok_or_else(|| BusinessError::new("dependency_not_found", "dependency not found"))?;
        Ok(ScopedPath::Dependency {
            dependency_id: dependency_id.to_string(),
            root: dependency.canonical_root.into(),
            relative: relative.to_string(),
        })
    }

    fn display_path(&self, path: &Path) -> Option<String> {
        let relative_to = |root: &Path| {
            display_relative(path, root).filter(|relative| {
                relative
                    .components()
                    .all(|part| matches!(part, Component::Normal(_)))
            })
        };
        if let Some(relative) = relative_to(self.project_root) {
            return Some(relative.to_string_lossy().replace('\\', "/"));
        }
        let dependencies = self.store.project_dependencies(self.project_id).ok()?;
        dependencies.iter().find_map(|dependency| {
            let root = Path::new(&dependency.canonical_root);
            let relative = relative_to(root)?;
            Some(root.join(relative).to_string_lossy().into_owned())
        })
    }
}

/// Reads documents through the audited `tool/read` operation, so providers
/// get file content without their own file system access.
pub(super) struct OperationsDocumentReader<'a> {
    pub(super) services: &'a TurnServices,
    pub(super) paths: &'a StorePathScopes<'a>,
    pub(super) token: CancellationToken,
}

impl DocumentReader for OperationsDocumentReader<'_> {
    fn read_text<'a>(
        &'a self,
        path: &'a str,
        max_bytes: u64,
    ) -> BoxFuture<'a, Result<Document, BusinessError>> {
        Box::pin(async move {
            let (root, relative) = match self.paths.resolve(path)? {
                ScopedPath::Project { relative } => {
                    (self.paths.project_root.to_path_buf(), relative)
                }
                ScopedPath::Dependency { root, relative, .. } => (root, relative),
            };
            let read = self
                .services
                .operation_in_project(
                    &root.to_string_lossy(),
                    "tool/read",
                    serde_json::json!({"path": relative, "offset": 1, "max_bytes": max_bytes}),
                    self.token.clone(),
                )
                .await?;
            if read.get("truncated").and_then(Value::as_bool) == Some(true) {
                return Err(BusinessError::new(
                    "file_too_large",
                    format!("document exceeds {max_bytes} bytes"),
                ));
            }
            let bytes = read
                .get("data_base64")
                .and_then(Value::as_str)
                .ok_or_else(|| BusinessError::new("read_failed", "file content is unavailable"))
                .and_then(|encoded| {
                    STANDARD.decode(encoded).map_err(|_| {
                        BusinessError::new("read_failed", "file content could not be decoded")
                    })
                })?;
            let text = String::from_utf8(bytes).map_err(|_| {
                BusinessError::new("encoding_unsupported", "document is not UTF-8 text")
            })?;
            let document = root
                .join(&relative)
                .canonicalize()
                .map_err(|_| BusinessError::new("path_unavailable", "path is unavailable"))?;
            Ok(Document {
                path: document,
                display_path: path.to_string(),
                text,
            })
        })
    }
}

/// Publishes live tool output as session events.
pub(super) struct EventOutput {
    pub(super) services: TurnServices,
    pub(super) session_id: String,
    pub(super) turn_id: String,
    pub(super) call_id: Option<String>,
    pub(super) tool_call_id: String,
}

impl ToolOutput for EventOutput {
    fn chunk(&self, stream: &str, bytes: &[u8]) {
        self.services.emit_live(
            &self.session_id,
            EventPayload::ToolOutput(ToolOutputPayload {
                turn_id: self.turn_id.clone(),
                call_id: self.call_id.clone(),
                tool_call_id: self.tool_call_id.clone(),
                stream: stream.to_owned(),
                chunk_base64: STANDARD.encode(bytes),
            }),
        );
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::path::PathBuf;

    #[test]
    fn lsp_file_uris_map_to_project_and_dependency_paths() {
        fn server_path(path: &Path) -> PathBuf {
            url::Url::from_file_path(path)
                .unwrap()
                .to_file_path()
                .unwrap()
        }
        let directory = tempfile::tempdir().unwrap();
        let root = directory.path().canonicalize().unwrap();
        let project_root = root.join("project");
        let dependency = root.join("shared");
        std::fs::create_dir(&project_root).unwrap();
        std::fs::create_dir(&dependency).unwrap();
        let store = Store::open_memory().unwrap();
        let project = store
            .project(project_root.to_str().unwrap(), "Fixture")
            .unwrap();
        store
            .add_project_dependency(&project.project_id, dependency.to_str().unwrap(), "Shared")
            .unwrap();
        let paths = StorePathScopes {
            store: &store,
            project_id: &project.project_id,
            project_root: &project_root,
        };

        assert_eq!(
            paths
                .display_path(&server_path(&project_root.join("src").join("lib.rs")))
                .as_deref(),
            Some("src/lib.rs")
        );
        let shared = dependency.join("lib.rs");
        assert_eq!(
            paths.display_path(&server_path(&shared)).as_deref(),
            shared.to_str()
        );
        assert_eq!(
            paths.display_path(&server_path(&root.join("outside.rs"))),
            None
        );
        assert_eq!(
            paths.display_path(&server_path(&project_root).join("..").join("outside.rs")),
            None
        );
    }

    #[cfg(windows)]
    #[test]
    fn windows_display_paths_must_match_the_drive_or_share() {
        let root = Path::new(r"\\?\UNC\Server\share\project");
        assert_eq!(
            display_relative(
                Path::new(r"\\server\share\lib.rs"),
                Path::new(r"\\?\UNC\server\share")
            ),
            Some(Path::new("lib.rs"))
        );
        assert_eq!(
            display_relative(Path::new(r"\\server\share\project\lib.rs"), root),
            Some(Path::new("lib.rs"))
        );
        assert_eq!(
            display_relative(Path::new(r"\\server\other\project\lib.rs"), root),
            None
        );
        assert_eq!(
            display_relative(Path::new(r"\\other\share\project\lib.rs"), root),
            None
        );
        assert_eq!(
            display_relative(
                Path::new(r"D:\project\lib.rs"),
                Path::new(r"\\?\C:\project")
            ),
            None
        );
    }
}
