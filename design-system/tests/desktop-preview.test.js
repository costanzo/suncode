import assert from "node:assert/strict";
import test from "node:test";
import {
  getDefaultModel,
  getDesktopSettingsContext,
  getPreviewProject,
  getRecentPreviewProjects,
  openDesktopSettings,
  openPreviewProject,
  setDefaultModel,
  setPreviewCredential,
} from "../src/projects/desktop/desktopPreview.js";
import { composerModel } from "../src/projects/desktop/workspace/data/conversation.js";

test("adding or removing a provider key updates all of its models without changing their capabilities", () => {
  const original = getDefaultModel();
  setDefaultModel("glm-5.2");
  assert.equal(composerModel(getDefaultModel()).configured, false);
  setPreviewCredential("zhipu", { mask: "••••••••" });
  assert.equal(composerModel(getDefaultModel()).configured, true);
  assert.equal(composerModel("glm-5.3-flash").configured, true);
  assert.equal(composerModel("glm-5.2").vision, false);
  setPreviewCredential("zhipu", { mask: "" });
  assert.equal(composerModel("glm-5.3-flash").configured, false);
  assert.equal(composerModel("gpt-5.6-sol").configured, true);
  setDefaultModel(original);
});

test("the hub, project and conversation open Settings with the right return path and scope", (t) => {
  const location = new URL("https://example.test/#/projects/desktop/project-hub");
  const history = {
    state: null,
    replaceState(state) {
      this.state = state;
    },
  };
  globalThis.window = { location, history };
  t.after(() => {
    delete globalThis.window;
  });
  openDesktopSettings();
  const hubEntry = history.state;
  assert.equal(location.hash, "#/projects/desktop/settings");
  assert.equal(getDesktopSettingsContext().projectId, null);
  assert.equal(getDesktopSettingsContext().projectName, null);
  assert.equal(getDesktopSettingsContext().returnPath, "/projects/desktop/project-hub");

  const folder = { id: "demo", name: "Demo", path: "~/Projects/demo", isNew: true };
  openPreviewProject(folder);
  assert.deepEqual(getPreviewProject(), folder);
  assert.equal(location.hash, "#/projects/desktop/workspace");
  openDesktopSettings();
  const workspaceEntry = history.state;
  assert.equal(getDesktopSettingsContext().returnPath, "/projects/desktop/workspace");
  assert.equal(getDesktopSettingsContext().projectId, folder.id);
  assert.equal(getDesktopSettingsContext().projectName, "Demo");

  location.hash = "/projects/desktop/workspace/conversation";
  openDesktopSettings({ providerId: "zhipu" });
  assert.equal(getDesktopSettingsContext().returnPath, "/projects/desktop/workspace/conversation");
  assert.equal(getDesktopSettingsContext().providerId, "zhipu");

  openPreviewProject(folder);
  const recent = getRecentPreviewProjects();
  assert.deepEqual(recent[0], folder);
  assert.equal(recent.filter((item) => item.path === folder.path).length, 1);

  // Done, switch projects at the same URL, then revisit the earlier Settings entries.
  const other = { id: "other", name: "Other", path: "~/Projects/other", isNew: true };
  openPreviewProject(other);
  location.hash = "/projects/desktop/settings";
  history.state = workspaceEntry;
  assert.deepEqual(getDesktopSettingsContext(), {
    returnPath: "/projects/desktop/workspace",
    providerId: null,
    projectId: other.id,
    projectName: other.name,
  });
  history.state = hubEntry;
  assert.equal(getDesktopSettingsContext().projectId, null);
  assert.equal(getDesktopSettingsContext().projectName, null);
});
