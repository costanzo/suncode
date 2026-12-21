import { isTurnActive, isWaiting } from "../data/sessions.js";

export const reviewBreakpoint = 1100;

// Use the project window width. Keep the user's selected panes intact while hidden.
export function workspaceLayout(width, navigation, rightRegion, drawer) {
  const gutters = width > 620;
  return {
    gutters,
    navigation: width > 860 ? navigation : null,
    rightRegion: width > reviewBreakpoint || rightRegion === "preview" ? rightRegion : null,
    drawer: gutters ? drawer : null,
  };
}

export function reviewMode(width, rightRegion, opened) {
  if (width <= reviewBreakpoint) return opened ? "overlay" : "hidden";
  return rightRegion === "review" ? "inline" : "hidden";
}

export function sessionPresentation(session) {
  if (!session) {
    return { conversation: "no-session", review: "no-session", tools: "empty", menu: "empty" };
  }
  const hasHistory = session.hasHistory !== false;
  if (session.archived) {
    return {
      conversation: "archived",
      review: "idle",
      tools: hasHistory ? "completed" : "empty",
      menu: "archived",
    };
  }
  if (session.empty) {
    return { conversation: "new-session", review: "idle", tools: "empty", menu: "active" };
  }
  const status = session.status ?? "idle";
  const toolsByStatus = {
    idle: session.tools === "build" ? "stopped" : "completed",
    running: session.tools ?? "running",
    question: "empty",
    failed: session.failureCode === "authorization_denied" ? "denied" : "empty",
  };
  return {
    conversation:
      status === "running" ? "content-updating" : status === "idle" ? "content-waiting" : status,
    review: status === "idle" && session.stopped ? "cancelled" : status,
    tools: hasHistory ? (toolsByStatus[status] ?? status) : "empty",
    menu: status === "idle" ? "active" : status,
  };
}

export function sessionCounts(sessions) {
  return {
    running: sessions.filter(isTurnActive).length,
    waiting: sessions.filter(isWaiting).length,
  };
}

export function resolveApproval(decision) {
  if (decision === "deny") return { status: "failed", failureCode: "authorization_denied" };
  return decision === "allow-session"
    ? { status: "running", fullControl: true }
    : { status: "running" };
}
