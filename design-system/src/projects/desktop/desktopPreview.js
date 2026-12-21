import { useSyncExternalStore } from "react";
import { providerCatalog } from "./settings/data/catalog.js";
import { workspaceRecentProjects } from "./workspace/data/projects.js";

// Shared only for this review tab. Never persist a credential or touch the filesystem.
const hubPath = "/projects/desktop/project-hub";
const settingsPath = "/projects/desktop/settings";
const workspacePath = "/projects/desktop/workspace";
const listeners = new Set();

function subscribe(listener) {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

function notify() {
  listeners.forEach((listener) => listener());
}

let credentials = Object.fromEntries(
  Object.entries(providerCatalog).map(([id, { keyPreview }]) => [id, { mask: keyPreview }]),
);
let defaultModel = "deepseek-v4-flash";

const getCredentials = () => credentials;
export const getDefaultModel = () => defaultModel;
export const isProviderConfigured = (id) => Boolean(credentials[id]?.mask);

export function usePreviewCredentials() {
  return useSyncExternalStore(subscribe, getCredentials, getCredentials);
}

export function setPreviewCredential(id, { mask }) {
  credentials = { ...credentials, [id]: { mask } };
  notify();
}

export function useDefaultModel() {
  return useSyncExternalStore(subscribe, getDefaultModel, getDefaultModel);
}

export function setDefaultModel(model) {
  defaultModel = model;
  notify();
}

let recentProjects = workspaceRecentProjects.slice(0, 2).map(({ id, name, path }) => ({
  id,
  name,
  path,
  isNew: false,
}));
let project = recentProjects[0];

export const getPreviewProject = () => project;
export const getRecentPreviewProjects = () => recentProjects;

export function usePreviewProject() {
  return useSyncExternalStore(subscribe, getPreviewProject, getPreviewProject);
}

export function openPreviewProject({ id, name, path, isNew = false }) {
  project = { id: id ?? path, name, path, isNew };
  recentProjects = [project, ...recentProjects.filter((item) => item.path !== path)];
  notify();
  window.location.hash = workspacePath;
}

// Remember the calling page, but resolve its project when the entry is visited.
// Switching projects in the same window does not change the workspace URL.
export function openDesktopSettings({ providerId = null } = {}) {
  const returnPath = window.location.hash.slice(1) || hubPath;
  window.location.hash = settingsPath;
  window.history.replaceState(
    {
      ...window.history.state,
      desktopSettings: { returnPath, providerId },
    },
    "",
  );
}

export function getDesktopSettingsContext(currentProject = project) {
  const entry = typeof window !== "undefined" && window.history.state?.desktopSettings;
  const scopedProject = entry?.returnPath === hubPath ? null : currentProject;
  return {
    returnPath: entry?.returnPath ?? hubPath,
    providerId: entry?.providerId ?? null,
    projectId: scopedProject?.id ?? null,
    projectName: scopedProject?.name ?? null,
  };
}
