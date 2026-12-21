import { Icon } from "../../../../shared/Icon.jsx";
import { repositoryChanges, repositoryBranch } from "../data/review.js";
import { McpLoadingStatus } from "./McpLoadingStatus.jsx";
import { RemoteServerStatus } from "./RemoteServerStatus.jsx";
import { sessionCounts } from "./workspacePresentation.js";

const additions = repositoryChanges.reduce((sum, file) => sum + file.additions, 0);
const deletions = repositoryChanges.reduce((sum, file) => sum + file.deletions, 0);

export function SessionCounts({ running, waiting, showDetails = true }) {
  return (
    <>
      <span
        className={`workspace-running-session-status${running ? " is-running" : ""}`}
        role="status"
        aria-label={`${running} running`}
        title={`${running} running`}
      >
        <i aria-hidden="true" />
        {showDetails && <code>{running} running</code>}
      </span>
      {waiting > 0 && (
        <span
          className="workspace-waiting-session-status"
          role="status"
          aria-label={`${waiting} waiting`}
          title={`${waiting} waiting`}
        >
          <Icon name="message" size={10} />
          {showDetails && <code>{waiting} waiting</code>}
        </span>
      )}
    </>
  );
}

export function WorkspaceFooter({ sessions, gitAvailable, showDetails, children }) {
  const counts = sessionCounts(sessions);
  const transferring = counts.running > counts.waiting;
  return (
    <footer className="workspace-statusbar">
      {children ?? (
        <>
          <div>
            {gitAvailable && (
              <>
                <code>{repositoryBranch}</code>
                {showDetails && (
                  <>
                    <b>{repositoryChanges.length} changed</b>
                    <span>+{additions}</span>
                    <i>-{deletions}</i>
                  </>
                )}
              </>
            )}
          </div>
          <div>
            <code
              title={
                transferring
                  ? "OpenAI / gpt-5.6-sol · 12.4 KiB uploaded, 84.2 KiB downloaded"
                  : "No active provider transfers"
              }
            >
              {transferring ? "↑ 12.4 KiB/s  ↓ 84.2 KiB/s" : "↑ 0 B/s  ↓ 0 B/s"}
            </code>
            <RemoteServerStatus configured connected showDetails={showDetails} />
            <McpLoadingStatus
              settled={3}
              total={5}
              connected={2}
              failed={1}
              showDetails={showDetails}
            />
            <SessionCounts {...counts} showDetails={showDetails} />
          </div>
        </>
      )}
    </footer>
  );
}
