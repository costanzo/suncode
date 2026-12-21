import { useEffect, useState } from "react";
import { Icon } from "../../../../../shared/Icon.jsx";
import { completedTurnId, turnFiles } from "../../data/review.js";
import { IconButton } from "../../shared/IconButton.jsx";
import { DiffPanelBody, fileCount } from "./DiffPanelBody.jsx";
import { openReviewer } from "./reviewer.js";
import { unifiedDiff } from "./unifiedDiff.js";

const messages = {
  loading: "Loading turn changes...",
  error: "Turn changes are unavailable.",
  empty: "This turn changed no files, or its changes have expired.",
};

export function TurnDiffPanel({
  path,
  turnId = completedTurnId,
  onClose,
  onOpenReviewer = openReviewer,
  standalone = false,
  state = "ready",
}) {
  const [selectedPath, setSelectedPath] = useState(path);
  useEffect(() => setSelectedPath(path), [turnId, path]);
  const files = state === "loading" || state === "error" ? [] : turnFiles(turnId, state);
  const selected = files.find((file) => file.path === selectedPath) ?? files[0];

  return (
    <section
      className={`workspace-drawer workspace-git workspace-turn-diff ${standalone ? "is-standalone" : ""}`}
      aria-label="Turn changes"
    >
      <header>
        <Icon className="workspace-git-icon" name="files" size={16} />
        <strong>Turn changes</strong>
        <span>{fileCount(files)}</span>
        <IconButton
          icon="expand"
          label="Open Diff Reviewer"
          disabled={!files.length}
          onClick={() =>
            onOpenReviewer({
              standalone,
              source: "turn",
              turnId,
              path: selected.path,
              preview: state === "ready" ? undefined : state,
            })
          }
        />
        <IconButton icon="close" label="Close turn changes" onClick={onClose} disabled={!onClose} />
      </header>
      <DiffPanelBody
        files={files}
        selected={selected}
        onSelect={setSelectedPath}
        lines={unifiedDiff(selected)}
        message={messages[state] ?? (files.length ? "No textual changes." : messages.empty)}
        loading={state === "loading"}
      />
    </section>
  );
}
