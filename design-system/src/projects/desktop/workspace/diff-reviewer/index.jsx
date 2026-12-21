import { useState } from "react";
import { PageHeader, Section } from "../../../../shared/PagePrimitives.jsx";
import { DiffReviewerWindow } from "./DiffReviewerWindow.jsx";
import "../styles/diff-reviewer.css";
import { TurnDiffPanel } from "../panels/source-control/index.js";
import { gitScopes } from "./data.js";

const commonPreviews = [
  ["ready", "Changes"],
  ["loading", "Loading"],
  ["error", "Read failure"],
  ["binary", "Binary file"],
];
const turnPreviews = [...commonPreviews, ["no-text", "No textual changes"]];
const previewOptions = {
  turn: [...turnPreviews, ["clean", "Empty or expired"], ["unselected", "No selection"]],
  git: [
    ...commonPreviews,
    ["deep", "Deep paths"],
    ["clean", "No changes"],
    ["unselected", "No selection"],
    ["limited", "Diff reading limit"],
    ["status-limited", "File list reading limit"],
  ],
};

function initialReview() {
  const query = new URLSearchParams(window.location.search);
  const source = query.get("reviewSource") === "turn" ? "turn" : "git";
  const preview =
    previewOptions[source].find(([value]) => value === query.get("preview"))?.[0] ?? "ready";
  const scope = gitScopes.find(([value]) => value === query.get("scope"))?.[0] ?? "all";
  return {
    source,
    preview,
    scope,
    path: query.get("path"),
    turnId: query.get("turnId") ?? undefined,
  };
}

export function DiffReviewerPage() {
  const [review, setReview] = useState(initialReview);
  const { source, preview, scope, path, turnId } = review;
  const [platform, setPlatform] = useState("macos");
  const [constrained, setConstrained] = useState(false);
  const [open, setOpen] = useState(true);
  const [entryOpen, setEntryOpen] = useState(true);
  const [entryState, setEntryState] = useState("ready");
  return (
    <>
      <PageHeader
        title="Diff Reviewer"
        description="A separate window for browsing changed files and reviewing each difference side by side."
      />
      <Section title="Change review window" id="diff-reviewer-window">
        <div className="diff-reviewer-preview-controls">
          <label>
            Comparison source{" "}
            <select
              value={source}
              onChange={(event) => {
                setReview({ source: event.target.value, preview: "ready" });
                setOpen(true);
              }}
            >
              <option value="git">Source control</option>
              <option value="turn">Turn Diff</option>
            </select>
          </label>
          <label>
            Preview state{" "}
            <select
              value={preview}
              onChange={(event) => {
                setReview({ source, preview: event.target.value, turnId });
                setOpen(true);
              }}
            >
              {previewOptions[source].map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </select>
          </label>
          <label>
            Window frame{" "}
            <select value={platform} onChange={(event) => setPlatform(event.target.value)}>
              <option value="macos">macOS</option>
              <option value="windows">Windows</option>
            </select>
          </label>
          <label className="diff-reviewer-width-toggle">
            <input
              type="checkbox"
              checked={constrained}
              onChange={(event) => setConstrained(event.target.checked)}
            />
            Constrained width
          </label>
        </div>
        <div className={`diff-reviewer-preview ${constrained ? "is-constrained" : ""}`}>
          {open ? (
            <DiffReviewerWindow
              key={`${source}-${preview}`}
              initialState={preview}
              initialScope={scope}
              initialPath={path}
              turnId={turnId}
              source={source}
              platform={platform}
              onClose={() => {
                setOpen(false);
                if (window.name === "suncode-diff-reviewer") window.close();
              }}
            />
          ) : (
            <div className="diff-reviewer-reopen">
              <button type="button" className="button button-neutral" onClick={() => setOpen(true)}>
                Open Diff reviewer
              </button>
            </div>
          )}
        </div>
        <p className="diff-reviewer-caption">
          Illustrative comparison data. Select a file, expand unchanged lines, and use the arrows to
          move between difference blocks.
        </p>
      </Section>
      <Section title="Turn Diff entry" id="turn-diff-entry">
        <div className="diff-reviewer-preview-controls">
          <label>
            Drawer state{" "}
            <select
              value={entryState}
              onChange={(event) => {
                setEntryState(event.target.value);
                setEntryOpen(true);
              }}
            >
              {[...turnPreviews, ["empty", "Empty or expired"]].map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </select>
          </label>
        </div>
        {entryOpen ? (
          <TurnDiffPanel
            key={entryState}
            standalone
            state={entryState}
            onClose={() => setEntryOpen(false)}
          />
        ) : (
          <button
            type="button"
            className="button button-neutral"
            onClick={() => setEntryOpen(true)}
          >
            Open Turn Diff
          </button>
        )}
      </Section>
      <Section title="Interaction contract" id="diff-reviewer-contract">
        <ul className="diff-reviewer-contract">
          <li>
            Source control opens one non-modal reviewer per project, carrying its Git range and
            selected file. Reopening activates that project’s reviewer.
          </li>
          <li>
            Turn Diff’s expand action immediately before Close opens a separate reviewer for that
            turn’s retained SDK changes, even when Git is unavailable. The selected path carries
            into the reviewer. Its headings are Before turn and After turn. Refresh reloads the same
            historical turn. Changing turns or closing the project closes this reviewer.
          </li>
          <li>
            Binary files and PDF or Office documents show Cannot compare this file, with disabled
            difference navigation and empty text editors.
          </li>
          <li>
            The changed-file tree contains changed paths and their parent folders. File selection
            opens the comparison at its first difference. Consecutive single-child directories share
            one slash-separated row. Branches retain their hierarchy, and files have separate rows.
            Folder and file labels display their complete text on one line. The list scrolls
            horizontally when its contents exceed the sidebar width. File tooltips show the complete
            filename, and folder tooltips show the full path.
          </li>
          <li>
            Previous and next navigate contiguous difference blocks in the current file. Buttons
            disable at the first and last block.
          </li>
          <li>
            Both versions share row alignment and vertical scrolling. Unchanged ranges expand and
            collapse together. Copying a selection across folded lines includes their source text
            and excludes line numbers and fold labels. Long lines scroll horizontally.
          </li>
          <li>
            Refresh retains the selected file and expanded folders where possible. Closing the
            project ends the reviewer’s reads and window lifetime.
          </li>
        </ul>
      </Section>
    </>
  );
}
