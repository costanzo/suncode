import { BrandMark } from "../../shared/BrandMark.jsx";
import { useState } from "react";
import { createPortal } from "react-dom";
import { Modal } from "../../components/universal/modal/index.js";
import { Button } from "../../components/universal/button/index.js";
import { ProjectCard } from "../../components/universal/card/index.js";
import { EmptyState } from "../../components/universal/feedback/index.js";
import { PageHeader, Section } from "../../shared/PagePrimitives.jsx";
import { NativeWindowFrame } from "../../platforms/desktop/components/titlebar/index.js";
import { WorkspaceGuideState } from "./workspace/WorkspaceGuide.jsx";
import {
  getRecentPreviewProjects,
  openDesktopSettings,
  openPreviewProject,
} from "./desktopPreview.js";
import { WindowSizeNote } from "./WindowSizeNote.jsx";

const sampleFolders = [
  { id: "docs-site", name: "docs-site", path: "~/Projects/docs-site" },
  { id: "sample-api", name: "sample-api", path: "~/Projects/sample-api" },
];

export function ProjectFolderPicker({ open, onClose }) {
  if (!open) return null;
  return createPortal(
    <Modal
      open
      title="Open a local project"
      description="Choose a sample folder. This preview does not access your files."
      hideClose
      onClose={onClose}
      className="project-hub-picker"
      actions={<Button onClick={onClose}>Cancel</Button>}
    >
      <div className="project-hub-list">
        {sampleFolders.map((folder) => (
          <ProjectCard
            key={folder.id}
            {...folder}
            onClick={() => {
              onClose();
              openPreviewProject({ ...folder, isNew: true });
            }}
          />
        ))}
      </div>
    </Modal>,
    document.body,
  );
}

const projectHubGuides = {
  recent: {
    tabs: {
      actions: [
        "Select a recent project card to reopen its local project window.",
        "Use Open project to choose a sample folder and create a session.",
        "Open Settings when defaults, providers, or logging need attention.",
      ],
      style: [
        "The operating system owns the title bar, window buttons, shadow, and outer resize behavior.",
        "The window uses the Avalonia default width of 980 DIP and a 760 DIP minimum width.",
        "The client toolbar is 62px high with 22px horizontal padding and an 18px brand title.",
        "Project cards are 70px minimum height with 14px horizontal padding and an 8px list gap.",
      ],
      logic: [
        "Recent projects are local paths that can be reopened without provisioning a remote project.",
        "Selecting a card transitions to the active desktop project window.",
        "The list is a convenience index; the opened folder remains the project boundary.",
      ],
    },
  },
  empty: {
    tabs: {
      actions: [
        "Select Open project and choose a sample folder. Create a session in the project window.",
        "After opening a folder, return to ProjectHub to see it in Recents.",
        "Use Settings before opening a project when provider setup is required.",
      ],
      style: [
        "The window uses the Avalonia default width of 980 DIP and a 760 DIP minimum width.",
        "The empty content area uses a 130px minimum height and 18px inset padding.",
        "Empty state copy is centered with a compact icon, 12px title, and 10px supporting text.",
        "The client area starts with the 62px toolbar beneath the operating system title bar.",
      ],
      logic: [
        "No local project has been opened in the current recent-project projection.",
        "Open project creates the first project entry and navigates to its workspace.",
        "An empty state does not imply an error or missing provider configuration.",
      ],
    },
  },
};

function ProjectHubWindow({ projects = [], onOpen }) {
  const hasProjects = projects.length > 0;

  return (
    <NativeWindowFrame
      platform="macos"
      title="Welcome to SunCode"
      width="var(--project-hub-window-width)"
      className="project-hub-frame"
    >
      <div className="project-hub-toolbar">
        <div className="project-hub-brand">
          <BrandMark size={30} />
          <strong>SunCode</strong>
        </div>
        <div className="project-hub-actions">
          <Button variant="quiet" onClick={() => openDesktopSettings()}>
            Settings
          </Button>
          <Button variant="primary" icon="plus" onClick={onOpen}>
            Open project
          </Button>
        </div>
      </div>
      <div className="project-hub-content">
        <div className="project-hub-heading">
          <span className="type-label">RECENT PROJECTS</span>
        </div>
        {hasProjects ? (
          <div className="project-hub-list">
            {projects.map((project) => (
              <ProjectCard
                key={project.path}
                {...project}
                onClick={() => openPreviewProject(project)}
              />
            ))}
          </div>
        ) : (
          <EmptyState
            title="No projects yet"
            description="Open a local folder to create your first project window."
          />
        )}
      </div>
    </NativeWindowFrame>
  );
}

export function ProjectHubPage() {
  const [openGuide, setOpenGuide] = useState(null);
  const [pickerOpen, setPickerOpen] = useState(false);
  const states = [
    {
      id: "recent",
      title: "With recent projects",
      description: "The hub lists local projects that can be reopened.",
      side: "right",
      projects: getRecentPreviewProjects(),
    },
    {
      id: "empty",
      title: "Without recent projects",
      description: "The first-run state appears automatically when no project has been opened.",
      side: "left",
      projects: [],
    },
  ];
  return (
    <>
      <PageHeader
        title="ProjectHub"
        description="The project landing surface from the Avalonia desktop client: reconnect to a recent project or open a local folder."
        path="projects/desktop/project-hub/"
      />
      <WindowSizeNote width="980" height="712" minimumWidth="760" minimumHeight="552" />
      {states.map((state) => (
        <Section
          key={state.id}
          id={`project-hub-${state.id}`}
          title={state.id === "recent" ? "Recent project flow" : "First project flow"}
        >
          <WorkspaceGuideState
            className="project-hub-guide-state"
            title={state.title}
            description={state.description}
            guide={projectHubGuides[state.id]}
            side={state.side}
            open={openGuide === state.id}
            onToggle={() => setOpenGuide(openGuide === state.id ? null : state.id)}
            onClose={() => setOpenGuide(null)}
          >
            <ProjectHubWindow projects={state.projects} onOpen={() => setPickerOpen(true)} />
          </WorkspaceGuideState>
        </Section>
      ))}
      <ProjectFolderPicker open={pickerOpen} onClose={() => setPickerOpen(false)} />
    </>
  );
}
