// Conversation fixtures used by the desktop workspace specimens.

import { isProviderConfigured } from "../../desktopPreview.js";
import { providerCatalog } from "../../settings/data/catalog.js";

export const workspaceModelGroups = Object.entries(providerCatalog).map(
  ([id, { label, models }]) => ({
    id,
    label,
    models,
    get configured() {
      return isProviderConfigured(id);
    },
  }),
);

// Match the model capabilities in the desktop catalog (llm_model.sql).
const standardEfforts = ["LOW", "MEDIUM", "HIGH", "XHIGH", "MAX"];
const flashEfforts = ["LOW", "HIGH", "MAX"];
const grokEfforts = ["LOW", "MEDIUM", "HIGH", "XHIGH"];
const providerEfforts = {
  openai: ["NONE", ...standardEfforts],
  claude: standardEfforts,
  gemini: ["LOW", "MEDIUM", "HIGH"],
  meta: ["MINIMAL", ...standardEfforts],
  mimo: ["NONE", "HIGH"],
};
const modelEfforts = {
  "deepseek-v4-flash": flashEfforts,
  "qwen4-max": ["LOW", "HIGH", "XHIGH"],
  "glm-5.2": ["HIGH", "MAX"],
  "glm-5.3": flashEfforts,
  "glm-5.3-flash": flashEfforts,
  "gpt-6.2-astra": standardEfforts,
  "gpt-6.2-sol": standardEfforts,
  "kimi-k3": flashEfforts,
  "kimi-k3.1-pro": flashEfforts,
  "kimi-k3.1-pro-highspeed": flashEfforts,
  "gemini-3.6-flash": ["MINIMAL", "LOW", "MEDIUM", "HIGH"],
  "grok-4.7": grokEfforts,
  "grok-4.6": grokEfforts,
  "grok-4.5": ["LOW", "MEDIUM", "HIGH"],
  "grok-4.3": ["NONE", ...grokEfforts],
  "MiniMax-M4": standardEfforts,
  "MiniMax-M3.1-Flash": standardEfforts,
  "MiniMax-M3.1-Flash-Preview": standardEfforts,
};
const textOnly = new Set(["deepseek-v4-pro", "glm-5.2", "glm-5.3", "MiniMax-M4", "hy4-preview"]);

export function composerModel(model) {
  const group = workspaceModelGroups.find((provider) => provider.models.includes(model));
  return {
    providerId: group?.id,
    provider: group?.label,
    configured: group?.configured ?? false,
    vision: Boolean(group) && !textOnly.has(model),
    efforts: modelEfforts[model] ?? providerEfforts[group?.id] ?? [],
  };
}

// A model change retains a compatible effort, otherwise the catalog's first choice wins.
export function modelSelection(model = "gpt-5.6-sol", effort) {
  const { efforts } = composerModel(model);
  return { model, effort: efforts.includes(effort) ? effort : (efforts[0] ?? "") };
}

export const runningConversationToolCalls = [
  {
    icon: "terminal",
    title: "Run shell command",
    state: "Running",
    tone: "running",
    request: "mvn -pl design-system compile",
    result: "Command still running",
    liveLabel: "Command output",
    liveOutput: [
      "[INFO] Scanning for projects...",
      "[INFO] ------------------------------------------------------------------------",
      "[INFO] Building design-system 0.0.0-review",
      "[INFO] --- frontend-maven-plugin:1.15.0:npm (npm install) @ design-system ---",
      "[INFO] added 214 packages in 4s",
      "[INFO] --- frontend-maven-plugin:1.15.0:npm (npm run build) @ design-system ---",
      "> design-system@0.0.0 build",
      "> vite build",
      "vite v7.1.3 building for production...",
      "transforming modules...",
      "rendering chunks...",
    ],
    error: "",
  },
  {
    icon: "files",
    title: "Updated workspace routes and modules",
    state: "Succeeded",
    tone: "success",
    request: "workspace route modules",
    result: "8 modules updated",
    error: "",
  },
];

export const longQueuedMessageText =
  "Please update the conversation layout using the attached reference. Keep the composer available while the build is running, preserve the existing image previews, and make the queue easier to scan without covering the assistant output.\n\nCheck the light and dark themes, keyboard navigation, and narrow windows. Long messages should remain readable when expanded, including all paragraphs and line breaks.\n\nFinally, verify the existing tests and summarize any remaining limitations. Do not discard or shorten this instruction when it is promoted to steering.";

export const workspaceConversationExample = {
  prompt: "Review the conversation layout and keep the existing attachment behavior.",
  progress:
    "Inspecting the workspace shell and keeping the long-running build visible in the conversation timeline.",
  response:
    "I split Workspace into a complete composition and focused pages for sessions, explorer, conversation, review, source control, and provider trace.",
  tools: runningConversationToolCalls,
};

export const conversationExamples = {
  approval: {
    prompt: "Check the provider migration and verify the design system still builds.",
    progress: "I’ll run vite build in the design-system directory to check the updated panels.",
    tools: [{ title: "Run shell command", tone: "running", toolIndex: 0 }],
  },
  question: {
    prompt: "Adjust the focused trace layout for narrow windows.",
    progress: "I need to confirm how the trace should behave at smaller widths.",
  },
  failed: {
    prompt: "Check the provider connection before running the migration.",
  },
  archived: {
    prompt: "Summarize the previous release.",
    response: "The release introduced session history, project navigation and provider settings.",
    changes: null,
  },
};
