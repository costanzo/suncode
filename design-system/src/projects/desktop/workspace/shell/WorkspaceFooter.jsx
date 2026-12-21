import { Icon } from "../../../../shared/Icon.jsx";
import { repositoryChanges, repositoryBranch } from "../data/review.js";
import { composerModel, modelSelection } from "../data/conversation.js";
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

export function WorkspaceFooter({
  sessions,
  gitAvailable,
  showDetails,
  newProject,
  onOpenReview,
  children,
}) {
  const counts = sessionCounts(sessions);
  const transferring = sessions.find((item) => item.status === "running");
  const { model } = modelSelection(transferring?.model);
  return (
    <footer className="workspace-statusbar">
      {children ?? (
        <>
          <div>
            {gitAvailable && (
              <>
                <code>{repositoryBranch}</code>
                {showDetails &&
                  (newProject ? (
                    <b>Clean</b>
                  ) : (
                    <>
                      <b>{repositoryChanges.length} changed</b>
                      <span>+{additions}</span>
                      <i>-{deletions}</i>
                    </>
                  ))}
              </>
            )}
            {onOpenReview && (
              <button
                type="button"
                className="workspace-footer-review"
                onClick={() => onOpenReview()}
              >
                Review
              </button>
            )}
          </div>
          <div>
            <code
              title={
                transferring
                  ? `${composerModel(model).provider} / ${model} · 12.4 KiB uploaded, 84.2 KiB downloaded`
                  : "No active provider transfers"
              }
            >
              {transferring ? "↑ 12.4 KiB/s  ↓ 84.2 KiB/s" : "↑ 0 B/s  ↓ 0 B/s"}
            </code>
            {!newProject && (
              <>
                <RemoteServerStatus configured connected showDetails={showDetails} />
                <McpLoadingStatus
                  settled={3}
                  total={5}
                  connected={2}
                  failed={1}
                  showDetails={showDetails}
                />
              </>
            )}
            <SessionCounts {...counts} showDetails={showDetails} />
          </div>
        </>
      )}
    </footer>
  );
}
