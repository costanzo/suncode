import { useState } from "react";
import { builtInAgentCatalog as agentCatalog } from "../../../agents/catalog.js";
import { Button } from "../../../components/universal/button/index.js";
import { PageHeader, Section } from "../../../shared/PagePrimitives.jsx";
import { NativeWindowFrame } from "../../../platforms/desktop/components/titlebar/index.js";
import { WorkspaceGuideState } from "../workspace/WorkspaceGuide.jsx";
import {
  getDesktopSettingsContext,
  setPreviewCredential,
  usePreviewCredentials,
  usePreviewProject,
} from "../desktopPreview.js";
import { WindowSizeNote } from "../WindowSizeNote.jsx";
import { SettingsNav } from "./components/index.js";
import { providerCatalog } from "./data/catalog.js";
import { settingsGuide } from "./data/guide.js";
import { AppearancePanel } from "./sections/AppearancePanel.jsx";
import { DefaultsPanel } from "./sections/DefaultsPanel.jsx";
import { ShortcutsPanel } from "./sections/ShortcutsPanel.jsx";
import {
  AgentPanel,
  AgentsPanel,
  ProviderPanel,
  ProvidersPanel,
} from "./sections/AgentProviderPanels.jsx";
import { BrowserUsePanel } from "./sections/BrowserUsePanel.jsx";
import { BrowserReviewControls } from "./components/BrowserReviewControls.jsx";
import { ComputerUsePanel } from "./sections/ComputerUsePanel.jsx";
import { initialLanguageServers, LanguageServersPanel } from "./sections/LanguageServersPanel.jsx";
import { LoggingPanel } from "./sections/LoggingPanel.jsx";
import { initialMcpServers, McpServersPanel } from "./sections/McpServersPanel.jsx";
import { NetworkPanel } from "./sections/NetworkPanel.jsx";
import { RemoteServerPanel } from "./sections/RemoteServerPanel.jsx";
import { TerminalPanel } from "./sections/TerminalPanel.jsx";
import { TerminalReviewControls } from "./components/TerminalReviewControls.jsx";
import { UpdatesPanel } from "./sections/UpdatesPanel.jsx";
import { UpdateReviewControls } from "./components/UpdateReviewControls.jsx";
import "../styles/remote-server.css";
import "./styles/provider-credentials.css";
import "./styles/terminal.css";
import "./styles/updates.css";
import "./styles/browser.css";

export function SettingsPage({
  initialPage = "defaults",
  initialLanguageServerId = null,
  languageServerHasProject = true,
  credentialReview = false,
}) {
  const currentProject = usePreviewProject();
  const {
    returnPath,
    providerId: requestedProvider,
    projectId,
    projectName,
  } = getDesktopSettingsContext(currentProject);
  const [page, setPage] = useState(
    providerCatalog[requestedProvider] ? `provider:${requestedProvider}` : initialPage,
  );
  const [agentsExpanded, setAgentsExpanded] = useState(false);
  const [providersExpanded, setProvidersExpanded] = useState(page.startsWith("provider"));
  const [platform, setPlatform] = useState(initialPage === "terminal" ? "windows" : "macos");
  const [shellArchitecture, setShellArchitecture] = useState("x64");
  const [shellScenario, setShellScenario] = useState("default");
  const [shellWindowSize, setShellWindowSize] = useState("default");
  const [updateScenario, setUpdateScenario] = useState("sdk");
  const [updateWindowSize, setUpdateWindowSize] = useState("default");
  const [browserScenario, setBrowserScenario] = useState("missing");
  const [browserWindowSize, setBrowserWindowSize] = useState("default");
  const [issue, setIssue] = useState("none");
  const [reviewVersion, setReviewVersion] = useState(0);
  const credentials = usePreviewCredentials();
  const [providerEndpoints, setProviderEndpoints] = useState(() =>
    Object.fromEntries(
      Object.entries(providerCatalog).map(([id, provider]) => [id, provider.endpoint]),
    ),
  );
  const [status, setStatus] = useState("");
  const [mcpServers, setMcpServers] = useState(initialMcpServers);
  const [languageServers, setLanguageServers] = useState(initialLanguageServers);
  const [guideOpen, setGuideOpen] = useState(false);
  const navigateBack = () => {
    window.location.hash = returnPath;
  };
  const save = (message) => setStatus(typeof message === "string" ? message : "Settings saved.");
  const showProvider = (providerId) => {
    setPage(`provider:${providerId}`);
    setProvidersExpanded(true);
    setStatus("");
  };
  const renderPanel = () => {
    if (page === "terminal" || page === "updates" || page === "browser") return null;
    if (page === "appearance") return <AppearancePanel onSave={save} />;
    if (page === "shortcuts") return <ShortcutsPanel />;
    if (page === "network") return <NetworkPanel onSave={save} />;
    if (page === "remote-server") return <RemoteServerPanel onSave={save} />;
    if (page === "computer") return <ComputerUsePanel onSave={save} />;
    if (page === "mcp")
      return <McpServersPanel servers={mcpServers} setServers={setMcpServers} onSave={save} />;
    if (page === "lsp")
      return (
        <LanguageServersPanel
          servers={languageServers}
          setServers={setLanguageServers}
          onSave={save}
          initialSelectedId={initialLanguageServerId}
          hasProject={languageServerHasProject && Boolean(projectId)}
        />
      );
    if (page === "agents")
      return (
        <AgentsPanel
          onSelect={(agentId) => {
            setPage(`agent:${agentId}`);
            setStatus("");
          }}
        />
      );
    if (page.startsWith("agent:")) return <AgentPanel agentId={page.slice("agent:".length)} />;
    if (page === "logging") return <LoggingPanel onSave={save} />;
    if (page === "providers")
      return (
        <ProvidersPanel
          endpoints={providerEndpoints}
          credentials={credentials}
          onSelect={showProvider}
        />
      );
    if (page.startsWith("provider:")) {
      const providerId = page.split(":")[1];
      return (
        <ProviderPanel
          key={`${page}-${reviewVersion}`}
          providerId={providerId}
          credential={credentials[providerId]}
          onCredentialChange={(credential) => setPreviewCredential(providerId, credential)}
          focusCredential={!credentialReview && !credentials[providerId].mask}
          platform={platform}
          issue={issue}
          onRetry={() => setIssue("none")}
          endpoint={providerEndpoints[providerId]}
          onEndpointChange={(endpoint) =>
            setProviderEndpoints((current) => ({ ...current, [providerId]: endpoint }))
          }
          onSave={save}
        />
      );
    }
    return (
      <DefaultsPanel
        key={projectId}
        projectId={projectId}
        projectName={projectName}
        credentials={credentials}
        onConfigure={showProvider}
        onSave={save}
      />
    );
  };
  return (
    <>
      <PageHeader
        title="Settings"
        description={
          page.startsWith("provider:") && !credentialReview
            ? "Use a sample API key. This preview keeps only its mask in memory until you reload."
            : "The Avalonia desktop settings window for local defaults, appearance, terminal shells, network, tools, and providers."
        }
        path="projects/desktop/settings/"
      />
      {page === "terminal" && (
        <TerminalReviewControls
          platform={platform}
          setPlatform={(next) => {
            setPlatform(next);
            setShellScenario("default");
          }}
          architecture={shellArchitecture}
          setArchitecture={setShellArchitecture}
          scenario={shellScenario}
          setScenario={setShellScenario}
          windowSize={shellWindowSize}
          setWindowSize={setShellWindowSize}
        />
      )}
      {page === "updates" && (
        <UpdateReviewControls
          scenario={updateScenario}
          setScenario={setUpdateScenario}
          platform={platform}
          setPlatform={setPlatform}
          windowSize={updateWindowSize}
          setWindowSize={setUpdateWindowSize}
        />
      )}
      {page === "browser" && (
        <BrowserReviewControls
          scenario={browserScenario}
          setScenario={(next) => {
            setBrowserScenario(next);
            setStatus("");
          }}
          platform={platform}
          setPlatform={setPlatform}
          windowSize={browserWindowSize}
          setWindowSize={setBrowserWindowSize}
        />
      )}
      {credentialReview && (
        <div className="credential-review-controls" aria-label="Credential specimen controls">
          <div>
            <strong>API key storage · Design preview</strong>
            <span>Fictional keys. Changes stay in memory; no operating-system access.</span>
          </div>
          <label>
            Platform
            <select
              className="field"
              value={platform}
              onChange={(event) => setPlatform(event.target.value)}
            >
              <option value="macos">macOS</option>
              <option value="windows">Windows</option>
              <option value="linux">Linux</option>
            </select>
          </label>
          <label>
            Review state
            <select
              className="field"
              value={issue}
              onChange={(event) => {
                setIssue(event.target.value);
                setReviewVersion((value) => value + 1);
              }}
            >
              <option value="none">Normal</option>
              <option value="locked">Keychain locked</option>
              <option value="denied">Access denied</option>
              <option value="unavailable">Service unavailable</option>
              <option value="missing">Saved entry missing</option>
              <option value="saving">Saving</option>
              <option value="save_failed">Save failed</option>
              <option value="remove_failed">Remove failed</option>
            </select>
          </label>
        </div>
      )}
      <WindowSizeNote width="900" height="672" minimumWidth="720" minimumHeight="552" />
      <Section
        id="settings-window"
        title="Desktop settings"
        description="A focused settings window whose outer title bar and controls are native to the operating system."
      >
        <WorkspaceGuideState
          className="settings-guide-state"
          title="Settings controls"
          description="Navigate local defaults, terminal shells, network, tools, diagnostics, and providers."
          guide={settingsGuide}
          side="right"
          open={guideOpen}
          onToggle={() => setGuideOpen((open) => !open)}
          onClose={() => setGuideOpen(false)}
        >
          <NativeWindowFrame
            platform={platform}
            title="Settings"
            width={
              (page === "terminal" && shellWindowSize === "minimum") ||
              (page === "updates" && updateWindowSize === "minimum") ||
              (page === "browser" && browserWindowSize === "minimum")
                ? "720px"
                : "900px"
            }
            height={
              (page === "terminal" && shellWindowSize === "minimum") ||
              (page === "updates" && updateWindowSize === "minimum") ||
              (page === "browser" && browserWindowSize === "minimum")
                ? "552px"
                : "672px"
            }
            className={`settings-window${page === "terminal" ? " terminal-settings-window" : ""}${page === "updates" ? " updates-settings-window" : ""}${page === "browser" ? " browser-settings-window" : ""}`}
          >
            <div className="settings-toolbar">
              <strong>Settings</strong>
              <Button variant="primary" size="sm" onClick={navigateBack}>
                Done
              </Button>
            </div>
            <div className="settings-body">
              <SettingsNav
                credentials={credentials}
                page={page}
                agentCatalog={agentCatalog}
                setPage={(nextPage) => {
                  setPage(nextPage);
                  setStatus("");
                }}
                agentsExpanded={agentsExpanded}
                setAgentsExpanded={setAgentsExpanded}
                providersExpanded={providersExpanded}
                setProvidersExpanded={setProvidersExpanded}
              />
              <main className="settings-panel">
                <div hidden={page !== "browser"}>
                  <BrowserUsePanel
                    key={`${platform}-${browserScenario}`}
                    scenario={browserScenario}
                    platform={platform}
                    onSave={save}
                  />
                </div>
                <div hidden={page !== "updates"}>
                  <UpdatesPanel key={updateScenario} scenario={updateScenario} />
                </div>
                <div hidden={page !== "terminal"}>
                  <TerminalPanel
                    key={`${platform}-${shellArchitecture}-${shellScenario}`}
                    platform={platform}
                    architecture={shellArchitecture}
                    scenario={shellScenario}
                  />
                </div>
                {renderPanel()}
                {status && (
                  <div className="settings-global-status" role="status">
                    {status}
                  </div>
                )}
              </main>
            </div>
          </NativeWindowFrame>
        </WorkspaceGuideState>
      </Section>
    </>
  );
}
