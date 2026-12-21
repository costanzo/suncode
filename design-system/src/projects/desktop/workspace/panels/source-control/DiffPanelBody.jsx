import { useEffect, useRef } from "react";
import { displayChangePath } from "../../shared/changePath.js";

export function fileCount(files) {
  return `${files.length} ${files.length === 1 ? "file" : "files"}`;
}

function LineStats({ file }) {
  return (
    <small className="workspace-diff-stats">
      {file.binary ? (
        "BIN"
      ) : (
        <>
          <b>+{file.additions}</b>
          <i>−{file.deletions}</i>
        </>
      )}
    </small>
  );
}

export function DiffPanelBody({
  files,
  selected,
  onSelect,
  lines,
  message,
  loading,
  limited,
  showCount = false,
  statusLimited,
}) {
  const list = useRef(null);
  useEffect(() => {
    const box = list.current;
    const row = box.querySelector(".is-selected");
    if (!row) return;
    const offset = row.getBoundingClientRect().top - box.getBoundingClientRect().top;
    const headerHeight = box.querySelector(".workspace-drawer-label")?.offsetHeight ?? 0;
    const bottom = offset + row.offsetHeight - box.clientHeight;
    if (offset < headerHeight) box.scrollTop += offset - headerHeight;
    else if (bottom > 0) box.scrollTop += bottom;
  }, [selected?.path, files.length]);

  return (
    <div className="workspace-git-body">
      <div className="workspace-change-list" ref={list}>
        {showCount && (
          <div className="workspace-drawer-label">
            {fileCount(files)}
            {statusLimited && <span>LIMITED</span>}
          </div>
        )}
        {files.map((file) => (
          <button
            key={file.path}
            type="button"
            className={selected?.path === file.path ? "is-selected" : ""}
            aria-pressed={selected?.path === file.path}
            title={file.path}
            aria-label={file.path}
            aria-description={
              file.binary
                ? "Binary file"
                : `${file.kind}, ${file.additions} additions, ${file.deletions} deletions`
            }
            onClick={() => onSelect(file.path)}
          >
            <b className={`workspace-change-status is-${file.kind}`}>{file.statusLetter}</b>
            <span>
              <code>
                <bdi dir="ltr">{displayChangePath(file.path, files)}</bdi>
              </code>
              {file.oldPath && (
                <small title={file.oldPath}>from {displayChangePath(file.oldPath, files)}</small>
              )}
            </span>
            <LineStats file={file} />
          </button>
        ))}
      </div>
      <div className="workspace-diff">
        <div className="workspace-diff-heading">
          <code title={selected?.path}>
            <bdi dir="ltr">{selected?.path ?? "No file selected"}</bdi>
          </code>
          {selected && !selected.binary && <LineStats file={selected} />}
        </div>
        {lines.length ? (
          <pre key={selected.path} aria-label={`Diff for ${selected.path}`}>
            {lines.map((line, index) => (
              <span key={index} className={`workspace-diff-line diff-${line.kind}`}>
                <span>{line.oldLine}</span>
                <span>{line.newLine}</span>
                <i aria-hidden="true" />
                <code>{line.text}</code>
              </span>
            ))}
          </pre>
        ) : (
          <div className="workspace-diff-empty" role="status">
            {loading && <progress aria-label={message} />}
            {selected?.binary
              ? "Binary files cannot be displayed as text."
              : (message ?? "Select a changed file to inspect its diff.")}
          </div>
        )}
        {limited && (
          <div className="workspace-diff-limit" role="status">
            Diff truncated at the review limit
          </div>
        )}
      </div>
    </div>
  );
}
