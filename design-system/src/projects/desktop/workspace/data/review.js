import { change, comparison, comparisonsByRange, context } from "../diff-reviewer/data.js";

export const repositoryBranch = "main";
export const repositoryChanges = comparisonsByRange.all;

// Retained SDK edits for one turn. No Git range or current file contents are involved.
const workspace = "design-system/src/projects/desktop/workspace";
export const completedTurnId = "0198e82c";
export const completedTurnChangeSet = [
  comparison(
    `${workspace}/source-control/index.jsx`,
    "A",
    "react",
    [],
    [
      change(
        [],
        [
          'import { SourceControlPanel } from "../panels/source-control/index.js";',
          "",
          "export function WorkspaceSourceControlPage() {",
          "  return <SourceControlPanel standalone />;",
          "}",
        ],
      ),
    ],
  ),
  comparison(
    `${workspace}/provider-trace/index.jsx`,
    "A",
    "react",
    [],
    [
      change(
        [],
        [
          'import { ProviderTracePanel } from "../panels/provider-trace/index.js";',
          "",
          "export function WorkspaceProviderTracePage() {",
          "  return <ProviderTracePanel standalone />;",
          "}",
        ],
      ),
    ],
  ),
  comparison(
    "design-system/src/components/universal/radio/index.js",
    "A",
    "javascript",
    [],
    [change([], ['export { Radio } from "./Radio.jsx";'])],
  ),
  comparison(
    `${workspace}/legacy-drawer.jsx`,
    "D",
    "react",
    [],
    [
      change(
        [
          "export function LegacyDrawer({ children }) {",
          '  return <aside className="drawer">{children}</aside>;',
          "}",
        ],
        [],
      ),
    ],
  ),
  comparison(
    `${workspace}/WorkspacePrimitives.jsx`,
    "M",
    "react",
    [],
    [
      context(['import { Icon } from "../../../shared/Icon.jsx";', ""]),
      change(
        ['export { LegacyDrawer } from "./legacy-drawer.jsx";'],
        [
          'export { SourceControlPanel } from "./panels/source-control/index.js";',
          'export { ProviderTracePanel } from "./panels/provider-trace/index.js";',
        ],
      ),
      context(["", "export function StatusIcon({ name }) {"]),
      change(["  return <Icon name={name} />;"], ["  return <Icon name={name} size={16} />;"]),
      context(["}"]),
    ],
    { oldStart: 12, newStart: 12 },
  ),
  comparison(
    "design-system/src/styles/review.css",
    "M",
    "css",
    [],
    [
      context([
        "  --workspace-content-height: 788px;",
        "  --workspace-composer-height: 126px;",
        "  --workspace-drawer-width: 1337px;",
      ]),
      change(["  --workspace-git-height: 360px;"], ["  --workspace-git-height: 340px;"]),
      context([
        "  --workspace-git-min-height: 240px;",
        "  --workspace-trace-height: 360px;",
        "  --workspace-trace-min-height: 300px;",
      ]),
    ],
    { oldStart: 56, newStart: 56 },
  ),
  comparison(
    "design-system/src/app/navigation.js",
    "M",
    "javascript",
    [],
    [
      context(["export const workspacePages = [", '  "conversation",']),
      change(['  "drawer",'], ['  "source-control",', '  "provider-trace",']),
      context(["];"]),
    ],
    { oldStart: 29, newStart: 29 },
  ),
  comparison(
    "design-system/src/shared/Icon.jsx",
    "M",
    "react",
    [],
    [
      context(["const icons = {"]),
      change(["  drawer: PanelBottom,"], ["  git: GitBranch,", "  activity: Activity,"]),
      context(["};"]),
    ],
    { oldStart: 37, newStart: 37 },
  ),
  comparison(
    `${workspace}/conversation/index.jsx`,
    "M",
    "react",
    [],
    [
      context(["  return (", "    <Section>"]),
      change(["      <ConversationPanel />"], ["      <ConversationPanel standalone />"]),
      context(["    </Section>", "  );"]),
    ],
    { oldStart: 85, newStart: 85 },
  ),
];

export const completedTurnChanges = {
  added: completedTurnChangeSet.filter((file) => file.status === "A").length,
  deleted: completedTurnChangeSet.filter((file) => file.status === "D").length,
  edited: completedTurnChangeSet.filter((file) => file.status === "M").length,
};

const turnPreviews = {
  binary: [comparison("assets/app-icon.png", "M", "image", [], [], { binary: true })],
  "no-text": [comparison("scripts/launch.sh", "M", "file", [], [])],
  empty: [],
};

export function turnFiles(turnId, state) {
  if (turnId !== completedTurnId) return turnPreviews.empty;
  return turnPreviews[state] ?? completedTurnChangeSet;
}

export const currentTurnTodos = [
  { content: "Inspect Avalonia workspace", status: "completed", icon: "check" },
  { content: "Build focused modules", status: "in-progress", icon: "activity" },
  { content: "Verify responsive routes", status: "pending", icon: "more" },
  { content: "Remove stale fixtures", status: "cancelled", icon: "close" },
];
