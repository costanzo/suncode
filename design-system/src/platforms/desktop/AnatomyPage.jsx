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
        description="Sessions and Explorer share the left side. Review shows the pending approval on the right above 1100 DIP. In narrower windows, select Approval required to open it over the conversation."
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
