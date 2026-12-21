import { PageHeader, Section } from "../../shared/PagePrimitives.jsx";
import { WorkspaceWindow } from "../../projects/desktop/workspace/shell/index.js";
import { primarySessions } from "../../projects/desktop/workspace/data/sessions.js";

export function DesktopAnatomyPage() {
  return (
    <>
      <PageHeader
        title="Window anatomy"
        description="The project window keeps the conversation between independently collapsible navigation and review panels."
        path="platforms/desktop/anatomy/"
      />
      <Section
        id="window-anatomy"
        title="Project window anatomy"
        description="Sessions and Explorer share the left side. Above 1100 DIP, Review shows a pending approval on the right. Open a changed file to inspect the turn in the bottom drawer."
      >
        <div className="ubuntu-workspace-scroll">
          <div className="ubuntu-workspace-preview">
            <WorkspaceWindow
              titlebarPlatform="ubuntu"
              initialSession={primarySessions.find((session) => session.status === "approval")}
              initialDrawer={null}
            />
          </div>
        </div>
      </Section>
    </>
  );
}
