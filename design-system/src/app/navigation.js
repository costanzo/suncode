import { builtInAgentCatalog } from "../agents/catalog.js";

export const overviewItem = {
  path: "/",
  label: "Design system",
  icon: "home",
  keywords: "overview index entry architecture layers",
};

export const primaryModules = [
  {
    id: "core",
    label: "Core",
    path: "/core",
    icon: "foundation",
    items: [
      {
        path: "/core/tokens",
        label: "Tokens",
        icon: "foundation",
        keywords: "colors typography spacing theme",
        children: [
          { path: "/core/tokens/colors", label: "Colors", keywords: "color roles semantic theme" },
          { path: "/core/tokens/typography", label: "Typography", keywords: "font type hierarchy" },
          {
            path: "/core/tokens/spacing",
            label: "Spacing & shape",
            keywords: "spacing radius controls dimensions",
          },
        ],
      },
      {
        path: "/core/assets",
        label: "Assets",
        icon: "assets",
        keywords: "icons logos fonts",
        children: [
          { path: "/core/assets/brand", label: "Brand marks", keywords: "logo brand" },
          { path: "/core/assets/icons", label: "Interface icons", keywords: "icons svg symbols" },
          { path: "/core/assets/fonts", label: "Fonts", keywords: "font typeface" },
        ],
      },
    ],
  },
  {
    id: "components",
    label: "Components",
    path: "/components/universal",
    icon: "components",
    items: [
      {
        path: "/components/universal",
        label: "Universal",
        icon: "components",
        keywords:
          "button input checkbox radio toggle badge avatar card modal dialog confirmation tooltip file icons markdown",
        children: [
          {
            path: "/components/universal/actions",
            label: "Actions",
            keywords: "button primary danger",
          },
          {
            path: "/components/universal/fields",
            label: "Fields",
            keywords: "input select textarea validation",
          },
          {
            path: "/components/universal/selection",
            label: "Selection",
            keywords: "checkbox radio toggle dropdown menu provider model nested",
          },
          { path: "/components/universal/surfaces", label: "Surfaces", keywords: "card authority" },
          {
            path: "/components/universal/overlays",
            label: "Overlays",
            keywords: "avatar modal tooltip",
          },
          {
            path: "/components/universal/navigation",
            label: "Navigation",
            keywords: "tabs segmented filters",
          },
          {
            path: "/components/universal/icons",
            label: "Icons",
            keywords: "file explorer seti language extension filename type glyph",
          },
          {
            path: "/components/universal/feedback",
            label: "Feedback",
            keywords: "status alert progress loading empty",
          },
          { path: "/components/universal/data", label: "Data", keywords: "code table mono" },
          {
            path: "/components/universal/markdown",
            label: "Markdown",
            keywords: "heading prose lists quote code",
          },
        ],
      },
      {
        path: "/components/platform-specific",
        label: "Platform-specific",
        icon: "platform",
        keywords: "desktop mobile tui only",
        children: [
          {
            path: "/components/platform-specific/platform-indexes",
            label: "Platform indexes",
            keywords: "desktop mobile tui",
          },
        ],
      },
    ],
  },
  {
    id: "platforms",
    label: "Platforms",
    path: "/platforms",
    icon: "platform",
    items: [
      {
        path: "/platforms/desktop",
        label: "Desktop",
        icon: "platform",
        keywords: "avalonia shell sidebar inspector",
        children: [
          {
            path: "/platforms/desktop/titlebar",
            label: "Titlebar",
            keywords: "macos windows native window frame traffic lights minimize maximize close",
          },
          {
            path: "/platforms/desktop/anatomy",
            label: "Window anatomy",
            keywords: "conversation sidebar review",
          },
          {
            path: "/platforms/desktop/ownership",
            label: "Desktop ownership",
            keywords: "desktop-only components",
          },
        ],
      },
      {
        path: "/platforms/mobile",
        label: "Mobile",
        icon: "mobile",
        keywords: "deferred bottom nav tab swipe",
        children: [
          {
            path: "/platforms/mobile/boundary",
            label: "Adaptation boundary",
            keywords: "deferred future",
          },
          {
            path: "/platforms/mobile/ownership",
            label: "Ownership contract",
            keywords: "tokens components pages",
          },
        ],
      },
      {
        path: "/platforms/tui",
        label: "TUI",
        icon: "terminal",
        keywords: "deferred terminal command palette tree",
        children: [
          {
            path: "/platforms/tui/boundary",
            label: "Adaptation boundary",
            keywords: "deferred future",
          },
          {
            path: "/platforms/tui/ownership",
            label: "Ownership contract",
            keywords: "tokens components",
          },
        ],
      },
      {
        path: "/platforms/web",
        label: "Web",
        icon: "platform",
        keywords: "deferred browser web client",
        children: [
          {
            path: "/platforms/web/boundary",
            label: "Adaptation boundary",
            keywords: "deferred future browser",
          },
          {
            path: "/platforms/web/ownership",
            label: "Ownership contract",
            keywords: "tokens components pages",
          },
        ],
      },
    ],
  },
  {
    id: "projects",
    label: "Projects",
    path: "/projects",
    icon: "project",
    items: [
      {
        path: "/projects/desktop",
        label: "Desktop",
        icon: "project",
        keywords: "project hub avalonia runtime mapping resources",
        children: [
          {
            path: "/projects/desktop/project-hub",
            label: "ProjectHub",
            keywords: "welcome recent projects open project settings",
          },
          {
            path: "/projects/desktop/dialog-window",
            label: "DialogWindow",
            keywords: "confirmation dialog secondary confirm archive consequential action",
          },
          {
            path: "/projects/desktop/about",
            label: "About",
            keywords: "product version application information",
          },
          {
            path: "/projects/desktop/settings",
            label: "Settings",
            keywords:
              "defaults appearance keyboard shortcuts network remote server pairing mobile qr mcp language servers lsp semantic diagnostics logging updates model providers credentials",
            children: [
              {
                path: "/projects/desktop/settings/updates",
                label: "Updates",
                keywords:
                  "desktop agent sdk independent update download verify restart repair version",
              },
              {
                path: "/projects/desktop/settings/provider-credentials",
                label: "Provider credentials",
                keywords: "api key storage keychain plaintext credential permission denied locked",
              },
              {
                path: "/projects/desktop/settings/terminal",
                label: "Terminal",
                keywords:
                  "agent shell terminal powershell windows path install download validation",
              },
              {
                path: "/projects/desktop/settings/browser",
                label: "Browser use",
                keywords: "cef chromium plugin nuget mirror download sha256 install repair browser",
              },
              {
                path: "/projects/desktop/settings/remote-server",
                label: "Remote Server",
                keywords: "remote server pairing code mobile qr sse connection",
              },
              {
                path: "/projects/desktop/settings/language-servers",
                label: "Language servers",
                keywords: "lsp semantic diagnostics definitions references hover symbols indexing",
              },
              {
                path: "/projects/desktop/settings/agents",
                label: "Agents",
                keywords: "built-in agents tools allowlist immutable delegation",
              },
            ],
          },
          {
            path: "/projects/desktop/workspace",
            label: "Workspace",
            icon: "workspace",
            keywords:
              "project workspace sessions explorer conversation editor review child sessions built-in browser source control provider trace tool activity terminal local shell",
            children: [
              {
                path: "/projects/desktop/workspace/sessions",
                label: "Sessions",
                keywords: "session list pin rename archive",
              },
              {
                path: "/projects/desktop/workspace/explorer",
                label: "Explorer",
                keywords: "project files dependencies tree",
              },
              {
                path: "/projects/desktop/workspace/conversation",
                label: "Conversation",
                keywords:
                  "messages tools composer model reasoning follow-up steering queue attachments",
              },
              {
                path: "/projects/desktop/workspace/editor",
                label: "Editor",
                keywords:
                  "read-only file viewer avaloniaedit textmate syntax highlighting line numbers",
              },
              {
                path: "/projects/desktop/workspace/review",
                label: "Review",
                keywords:
                  "agent process approvals full control questions turn changes diff usage todo",
              },
              {
                path: "/projects/desktop/workspace/source-control",
                label: "Source control",
                keywords: "git changed files diff additions deletions",
              },
              {
                path: "/projects/desktop/workspace/diff-reviewer",
                label: "Diff Reviewer",
                keywords:
                  "git turn changes historical diff changed files tree side by side comparison window difference navigation",
              },
              {
                path: "/projects/desktop/workspace/provider-trace",
                label: "Provider trace",
                keywords: "model calls tokens cache duration request response",
              },
              {
                path: "/projects/desktop/workspace/tool-activity",
                label: "Tool activity",
                keywords: "tool calls progress live output turns operations details",
              },
              {
                path: "/projects/desktop/workspace/terminal",
                label: "Terminal",
                keywords: "local shell pty command prompt workspace drawer",
              },
              {
                path: "/projects/desktop/workspace/child-sessions",
                label: "Child sessions",
                keywords: "subagent child session delegation linked read-only agent",
              },
              {
                path: "/projects/desktop/workspace/browser",
                label: "Built-in browser",
                keywords: "browser use chromium cdp navigation tabs address bar local page preview",
              },
            ],
          },
        ],
      },
      {
        path: "/projects/mobile",
        label: "Mobile",
        icon: "mobile",
        keywords:
          "cmp kotlin multiplatform sessions hosts settings remote server websocket qr pairing offline",
        children: [
          {
            path: "/projects/mobile/shell",
            label: "App shell",
            keywords: "bottom navigation rail theme dark light system",
            children: [
              {
                path: "/projects/mobile/adaptive",
                label: "Adaptive tablet",
                keywords: "tablet rail two pane list detail expanded width",
              },
            ],
          },
          {
            path: "/projects/mobile/sessions",
            label: "Sessions",
            keywords: "global inbox host project filter chat approval offline cache",
            children: [
              {
                path: "/projects/mobile/new-session",
                label: "New session",
                keywords: "create session host project title prompt primary",
              },
              {
                path: "/projects/mobile/question",
                label: "Question response",
                keywords: "question answer approval turn options text",
              },
              {
                path: "/projects/mobile/reconnect",
                label: "Reconnect",
                keywords: "remote server websocket offline retry recovery",
              },
            ],
          },
          {
            path: "/projects/mobile/hosts",
            label: "Hosts",
            keywords: "desktop pairing qr remote server websocket connected offline",
            children: [
              {
                path: "/projects/mobile/pairing",
                label: "QR pairing",
                keywords: "scanner one-time qr fingerprint confirmation trust",
              },
              {
                path: "/projects/mobile/host-detail",
                label: "Host detail",
                keywords: "host projects endpoint protocol connected",
              },
            ],
          },
          {
            path: "/projects/mobile/settings",
            label: "Settings",
            keywords: "appearance notifications security cache version",
            children: [
              {
                path: "/projects/mobile/cache",
                label: "Offline cache",
                keywords: "cache sessions attachments metadata offline clear",
              },
            ],
          },
        ],
      },
      {
        path: "/projects/web",
        label: "Web",
        icon: "platform",
        keywords: "browser remote control sessions pairing e2e encryption sse responsive",
        children: [
          {
            path: "/projects/web/shell",
            label: "Control desk",
            keywords: "browser shell hosts projects sessions conversation review",
          },
          {
            path: "/projects/web/pairing",
            label: "Secure pairing",
            keywords: "qr pairing e2e encryption key fingerprint trust browser",
          },
          {
            path: "/projects/web/session",
            label: "Session detail",
            keywords: "sse stream approval question reconnect composer",
          },
          {
            path: "/projects/web/security",
            label: "Security settings",
            keywords: "token encryption unpair recovery https",
          },
        ],
      },
      {
        path: "/projects/proxy-tool",
        label: "Proxy Tool",
        icon: "activity",
        keywords: "local api proxy requests responses headers sse stream inspector developer tool",
      },
      {
        path: "/projects/website",
        label: "Official website",
        icon: "platform",
        keywords:
          "suncode.ai marketing overview features catalog search availability public website",
      },
    ],
  },
  {
    id: "agents",
    label: "Agents",
    path: "/agents",
    icon: "agent",
    items: [
      {
        path: "/agents/general",
        label: "General",
        icon: "agent",
        keywords: "general agent prompts orchestration behavior",
        children: [
          {
            path: "/agents/general/prompt",
            label: "Prompt",
            icon: "message",
            keywords: "system prompt repository instructions tool guidance questions context",
          },
        ],
      },
      ...builtInAgentCatalog.map((agent) => ({
        path: `/agents/${agent.slug}`,
        label: agent.displayName,
        icon: "agent",
        keywords: `${agent.name} ${agent.displayName} built-in specialist ${agent.description}`,
        children: [
          {
            path: `/agents/${agent.slug}/prompt`,
            label: "Prompt",
            icon: "message",
            keywords: `${agent.name} role instructions child session guardrails prompt`,
          },
        ],
      })),
    ],
  },
];

export function getModuleForPath(path) {
  return primaryModules.find(
    (module) => path === `/${module.id}` || path.startsWith(`/${module.id}/`),
  );
}
