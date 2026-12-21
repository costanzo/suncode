import { useState } from "react";
import { PageHeader, Section } from "../../../../shared/PagePrimitives.jsx";
import { WorkspaceGuideState } from "../WorkspaceGuide.jsx";
import { WorkspaceWindow } from "../shell/WorkspaceShell.jsx";
import { SourceControlPanel } from "../panels/source-control/index.js";

const sourceControlGuides = {
  clean: {
    tabs: {
      actions: [
        "Confirm the repository has no changed files.",
        "Switch ranges to verify that the index and working tree are clean.",
        "Refresh after a local edit to check repository status.",
      ],
      style: [
        "The clean state uses a centered empty message inside the diff area.",
        "Repository chrome stays at the same 36px header height as the changed state.",
        "The empty list and the clean message share the same background as a populated diff.",
      ],
      logic: [
        "The read-only Git status contains no staged or unstaged changes.",
        "No diff can be selected while the repository is clean.",
        "Reading the current snapshot leaves Git state unchanged.",
      ],
    },
  },
  changed: {
    tabs: {
      actions: [
        "Switch between All, Staged, and Unstaged scopes.",
        "Select a changed file to inspect its line-level diff.",
        "Use the filter, refresh, or copy patch controls from the header.",
        "Open Diff Reviewer beside Refresh to launch the separate side-by-side review page.",
      ],
      style: [
        "The drawer uses a 36px toolbar and a file list between 230px and 260px wide.",
        "Below 980px the selected range stays visible in a compact dropdown.",
        "Diff rows are 22px high with 34px old/new line-number columns.",
        "Added, deleted, and modified markers use success, danger, and warning tones.",
      ],
      logic: [
        "Each file’s line counts and the copied patch use the selected Git range. The footer shows repository totals.",
        "Filter by any part of the full path. Hover a short path to see its complete location.",
        "Turn Diff reads a separate historical snapshot from the SDK.",
      ],
    },
  },
};

export function WorkspaceSourceControlPage() {
  const [openGuide, setOpenGuide] = useState(null);
  const states = [
    {
      id: "clean",
      title: "No changes",
      description: "The repository snapshot has no staged or unstaged files.",
      side: "right",
      content: <SourceControlPanel standalone clean />,
    },
    {
      id: "changed",
      title: "Changed files",
      description: "Changed files and their line-level patch are available for review.",
      side: "left",
      content: <SourceControlPanel standalone />,
    },
    ...[
      [
        "loading",
        "Loading",
        "Git is reading the repository status.",
        "Refresh to restart the read.",
      ],
      [
        "not-repository",
        "Not a repository",
        "Git is installed but the open project has no repository.",
        "Refresh after opening a repository.",
      ],
      [
        "error",
        "Repository error",
        "The last status read failed.",
        "Refresh to retry the status read.",
      ],
      [
        "binary",
        "Binary file",
        "Binary files keep their paths and show BIN in the file list.",
        "Select a text file to view its patch.",
      ],
      [
        "limited",
        "Diff reading limit",
        "The selected diff exceeds the size limit.",
        "Select a smaller file to copy a complete patch.",
      ],
      [
        "status-limited",
        "File list reading limit",
        "The file list reached the status reading limit.",
        "Inspect a loaded file or open Diff Reviewer.",
      ],
    ].map(([id, title, description, action]) => ({
      id,
      title,
      description,
      action,
      side: "right",
      content: <SourceControlPanel standalone state={id} />,
    })),
  ];
  return (
    <>
      <PageHeader
        title="Source control"
        description="Read-only repository status and patch review for the open project."
      />
      <Section id="git-unavailable" title="Git unavailable">
        <p>
          When an installed Git executable cannot be verified, hide Source Control, its footer data,
          and its opening actions. Ignore a saved Git drawer. The conversation and Review panel can
          still open historical changes in Turn Diff and the Diff Reviewer.
        </p>
        <WorkspaceWindow gitAvailable={false} initialDrawer="git" />
      </Section>
      <Section id="source-control-panel" title="Changed files and diff">
        <div className="workspace-state-grid workspace-drawer-state-grid">
          {states.map((state) => (
            <WorkspaceGuideState
              key={state.id}
              title={state.title}
              description={state.description}
              guide={
                sourceControlGuides[state.id] || {
                  tabs: {
                    actions: [state.action],
                    style: ["Keep the toolbar and diff region stable in both themes."],
                    logic: [
                      "Open Diff Reviewer once Git status is ready. Copy patch requires a complete text patch.",
                    ],
                  },
                }
              }
              side={state.side}
              open={openGuide === state.id}
              onToggle={() => setOpenGuide(openGuide === state.id ? null : state.id)}
              onClose={() => setOpenGuide(null)}
            >
              {state.content}
            </WorkspaceGuideState>
          ))}
        </div>
      </Section>
    </>
  );
}
