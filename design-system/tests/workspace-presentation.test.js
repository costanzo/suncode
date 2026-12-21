import assert from "node:assert/strict";
import test from "node:test";
import {
  resolveApproval,
  reviewMode,
  sessionCounts,
  sessionPresentation,
  workspaceLayout,
} from "../src/projects/desktop/workspace/shell/workspacePresentation.js";
import {
  composerModel,
  modelSelection,
} from "../src/projects/desktop/workspace/data/conversation.js";
import { primarySessions } from "../src/projects/desktop/workspace/data/sessions.js";
import {
  completedTurnId,
  completedTurnChanges,
  completedTurnChangeSet,
  repositoryChanges,
  turnFiles,
} from "../src/projects/desktop/workspace/data/review.js";
import { comparisonsByRange } from "../src/projects/desktop/workspace/diff-reviewer/data.js";
import { displayChangePath } from "../src/projects/desktop/workspace/shared/changePath.js";
import { unifiedDiff } from "../src/projects/desktop/workspace/panels/source-control/unifiedDiff.js";

test("the project window hides each pane at its inclusive breakpoint", () => {
  const layout = (width) => workspaceLayout(width, "sessions", "review", "turn-diff");
  const wide = {
    navigation: "sessions",
    rightRegion: "review",
    drawer: "turn-diff",
    gutters: true,
  };
  assert.deepEqual(layout(1101), wide);
  assert.deepEqual(layout(1100), { ...wide, rightRegion: null });
  assert.equal(layout(861).navigation, "sessions");
  assert.deepEqual(layout(860), { ...wide, navigation: null, rightRegion: null });
  assert.equal(layout(621).drawer, "turn-diff");
  assert.deepEqual(layout(620), {
    navigation: null,
    rightRegion: null,
    drawer: null,
    gutters: false,
  });
  assert.deepEqual(layout(1440), wide);
  assert.equal(workspaceLayout(1100, null, "children", null).rightRegion, null);
});

test("both kinds of pending requests count towards running and waiting", () => {
  const sessions = ["idle", "running", "approval", "question", "failed"].map((status) => ({
    status,
  }));
  assert.deepEqual(sessionCounts(sessions), { running: 3, waiting: 2 });
  assert.deepEqual(sessionCounts(primarySessions), { running: 3, waiting: 2 });
  assert.deepEqual(sessionCounts([]), { running: 0, waiting: 0 });
  for (const status of ["approval", "question"]) {
    const state = sessionPresentation({ status });
    assert.equal(state.menu, status);
    assert.equal(state.review, status);
    assert.equal(state.conversation, status);
  }
});

test("only session approval grants Full Control", () => {
  const pending = primarySessions.find((session) => session.status === "approval");
  const once = { ...pending, ...resolveApproval("allow-once") };
  assert.equal(sessionPresentation(once).tools, "build");
  assert.ok(!once.fullControl);
  const granted = { ...pending, ...resolveApproval("allow-session") };
  assert.equal(granted.fullControl, true);
  assert.equal(sessionPresentation(granted).review, "running");
  assert.deepEqual(sessionCounts([granted]), { running: 1, waiting: 0 });
  assert.equal(pending.status, "approval");
});

test("denial stops the pending turn with an authorization error", () => {
  const denied = resolveApproval("deny");
  assert.equal(denied.failureCode, "authorization_denied");
  assert.equal(sessionPresentation(denied).tools, "denied");
  assert.equal(sessionPresentation(denied).review, "failed");
  assert.deepEqual(sessionCounts([denied]), { running: 0, waiting: 0 });
});

test("absent, new and archived sessions cannot inherit another turn's running tool", () => {
  assert.equal(sessionPresentation().conversation, "no-session");
  assert.equal(sessionPresentation({ empty: true }).conversation, "new-session");
  assert.equal(sessionPresentation({ status: "running", hasHistory: false }).tools, "empty");
  const archived = sessionPresentation({ archived: true, empty: true, hasHistory: false });
  assert.equal(archived.conversation, "archived");
  assert.equal(archived.tools, "empty");
});

test("menu and composer keep a supported effort and fall back when it is unavailable", () => {
  assert.equal(modelSelection().effort, "NONE");
  assert.equal(modelSelection("gpt-5.6-sol", "HIGH").effort, "HIGH");
  assert.equal(modelSelection("glm-5.2", "NONE").effort, "HIGH");
});

test("missing-key recovery switches provider capabilities along with the model", () => {
  assert.equal(composerModel("glm-5.2").configured, false);
  assert.equal(composerModel("gpt-5.6-sol").configured, true);
  assert.equal(composerModel("glm-5.2").vision, false);
  assert.equal(composerModel("gpt-5.6-sol").vision, true);
});

test("the conversation summary and per-file diff use retained turn edits independently of Git", () => {
  const files = turnFiles(completedTurnId, "ready");
  assert.deepEqual(files, completedTurnChangeSet);
  assert.deepEqual(completedTurnChanges, { added: 3, edited: 5, deleted: 1 });
  assert.notDeepEqual(
    files.map((file) => file.path),
    repositoryChanges.map((file) => file.path),
  );
  for (const file of files) {
    const lines = unifiedDiff(file);
    assert.equal(lines.filter((line) => line.kind === "addition").length, file.additions);
    assert.equal(lines.filter((line) => line.kind === "deletion").length, file.deletions);
  }
  assert.deepEqual(turnFiles(completedTurnId, "empty"), []);
  assert.deepEqual(turnFiles("unknown", "ready"), []);
});

test("review remains reachable at each breakpoint without pinning the overlay", () => {
  for (const width of [1100, 861, 860, 621, 620]) {
    assert.equal(reviewMode(width, "review", false), "hidden");
    assert.equal(reviewMode(width, null, true), "overlay");
    assert.equal(reviewMode(width, "children", true), "overlay");
  }
  assert.equal(reviewMode(1101, "review", true), "inline");
  assert.equal(reviewMode(1440, "children", false), "hidden");
});

test("both pending fixtures can be reached from the session list", () => {
  for (const status of ["approval", "question"]) {
    const session = primarySessions.find((entry) => entry.status === status);
    const current = sessionPresentation(session);
    assert.equal(current.review, status);
    assert.equal(current.menu, status);
  }
});

test("stopping ends the active turn without suggesting a provider failure", () => {
  const stopped = { status: "idle", stopped: true };
  assert.equal(sessionPresentation(stopped).review, "cancelled");
  assert.equal(sessionPresentation(stopped).conversation, "content-waiting");
  assert.deepEqual(sessionCounts([stopped]), { running: 0, waiting: 0 });
  assert.equal(sessionPresentation({ status: "idle" }).review, "idle");
});

test("compact change paths retain enough parent folders to distinguish repeated filenames", () => {
  const changes = [
    "packages/desktop/src/index.ts",
    "packages/mobile/src/index.ts",
    "packages/desktop/tests/index.ts",
    "README.md",
  ].map((path) => ({ path }));
  assert.deepEqual(
    changes.map(({ path }) => displayChangePath(path, changes)),
    ["desktop/src/index.ts", "mobile/src/index.ts", "tests/index.ts", "README.md"],
  );
});

test("staged and unstaged diffs use the same index content and range-specific counts", () => {
  const { all, staged, unstaged } = comparisonsByRange;
  const mixed = all.find((file) => file.staged && file.unstaged);
  const index = staged.find((file) => file.path === mixed.path);
  const worktree = unstaged.find((file) => file.path === mixed.path);
  const source = (file, side) =>
    file.blocks.flatMap((block) =>
      block.rows.filter((row) => row[side]).map((row) => row[side].text),
    );
  assert.deepEqual(source(mixed, "before"), source(index, "before"));
  assert.deepEqual(source(index, "after"), source(worktree, "before"));
  assert.deepEqual(source(worktree, "after"), source(mixed, "after"));
  assert.notEqual(index.additions, worktree.additions);
  for (const files of [all, staged, unstaged]) {
    for (const file of files) {
      const lines = unifiedDiff(file);
      assert.equal(file.additions, lines.filter((line) => line.kind === "addition").length);
      assert.equal(file.deletions, lines.filter((line) => line.kind === "deletion").length);
    }
  }
});
