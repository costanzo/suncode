import { useEffect, useRef, useState } from "react";
import { Icon } from "../../../../../shared/Icon.jsx";
import { repositoryBranch, repositoryChanges } from "../../data/review.js";
import { comparisonsByRange, gitScopes } from "../../diff-reviewer/data.js";
import { IconButton } from "../../shared/IconButton.jsx";
import { DiffPanelBody } from "./DiffPanelBody.jsx";
import { openReviewer } from "./reviewer.js";
import { gitPatch, unifiedDiff } from "./unifiedDiff.js";

const statusMessages = {
  loading: "Reading repository changes...",
  "not-repository": "This project is not inside a Git repository.",
  error: "Git could not read this repository. Refresh to retry.",
};

function filteredFiles(scope, filter) {
  const query = filter.toLowerCase();
  return comparisonsByRange[scope].filter((file) => file.path.toLowerCase().includes(query));
}

export function SourceControlPanel({
  onClose,
  onOpenReviewer = openReviewer,
  standalone = false,
  clean = false,
  state = "changed",
}) {
  const [status, setStatus] = useState(state);
  const [scope, setScope] = useState("all");
  const [filter, setFilter] = useState("");
  const [selectedPath, setSelectedPath] = useState(
    () =>
      (state === "binary" ? repositoryChanges.find((file) => file.binary) : repositoryChanges[0])
        .path,
  );
  const refreshTimer = useRef(null);
  useEffect(() => () => clearTimeout(refreshTimer.current), []);

  const unavailable = Boolean(statusMessages[status]);
  const files = clean || unavailable ? [] : filteredFiles(scope, filter);
  const selected = files.find((file) => file.path === selectedPath);
  const limited = status === "limited" && selected?.path === repositoryChanges[0].path;
  const lines = limited ? [] : unifiedDiff(selected);
  let message = statusMessages[status];
  if (!message && !files.length) {
    message = filter
      ? "No changed files match this filter."
      : scope === "all"
        ? "Working tree clean."
        : `No ${scope} changes.`;
  }
  if (limited) message = "This diff exceeds the reading limit.";
  const preview = clean ? "clean" : limited || status === "status-limited" ? status : undefined;

  function updateSelection(nextScope, nextFilter) {
    const nextFiles = filteredFiles(nextScope, nextFilter);
    setScope(nextScope);
    setFilter(nextFilter);
    setSelectedPath(
      nextFiles.find((file) => file.path === selectedPath)?.path ?? nextFiles[0]?.path,
    );
  }

  function refresh() {
    clearTimeout(refreshTimer.current);
    setStatus("loading");
    refreshTimer.current = setTimeout(() => {
      setStatus(state === "error" || state === "loading" ? "changed" : state);
    }, 450);
  }

  return (
    <section
      className={`workspace-drawer workspace-git ${standalone ? "is-standalone" : ""}`}
      aria-label="Source control"
    >
      <header>
        <Icon className="workspace-git-icon" name="git" size={16} />
        <strong>{unavailable ? "Source control" : repositoryBranch}</strong>
        <span className="workspace-git-divider" aria-hidden="true" />
        <div className="workspace-scope" role="group" aria-label="Git range">
          {gitScopes.map(([value, label]) => (
            <button
              key={value}
              type="button"
              disabled={unavailable}
              aria-pressed={scope === value}
              className={scope === value ? "is-selected" : ""}
              onClick={() => updateSelection(value, filter)}
            >
              {label}
            </button>
          ))}
        </div>
        <select
          className="workspace-git-range"
          aria-label="Git range"
          value={scope}
          disabled={unavailable}
          onChange={(event) => updateSelection(event.target.value, filter)}
        >
          {gitScopes.map(([value, label]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </select>
        <input
          value={filter}
          onChange={(event) => updateSelection(scope, event.target.value)}
          placeholder="Filter changed files"
          aria-label="Filter changed files"
          disabled={unavailable}
        />
        <div className="workspace-git-actions" role="group" aria-label="Repository actions">
          <IconButton icon="refresh" label="Refresh Git status" onClick={refresh} />
          <IconButton
            icon="expand"
            label="Open Diff Reviewer"
            disabled={unavailable}
            onClick={() =>
              onOpenReviewer({
                standalone,
                source: "git",
                path: selected?.path,
                scope,
                preview,
              })
            }
          />
          <IconButton
            icon="copy"
            label="Copy patch"
            disabled={!lines.length}
            onClick={() => navigator.clipboard?.writeText(gitPatch(selected, lines))}
          />
        </div>
        <IconButton
          icon="close"
          label="Close source control"
          onClick={onClose}
          disabled={!onClose}
        />
      </header>
      <DiffPanelBody
        showCount
        statusLimited={status === "status-limited"}
        files={files}
        selected={selected}
        onSelect={setSelectedPath}
        lines={lines}
        message={message}
        loading={status === "loading"}
        limited={limited}
      />
    </section>
  );
}
