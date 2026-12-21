const reviewerRoute = "#/projects/desktop/workspace/diff-reviewer";
const reviewers = new Map();

function activeReviewer(owner) {
  const tab = reviewers.get(owner);
  if (!tab || tab.closed) return;
  try {
    if (tab.location.hash === reviewerRoute) return tab;
  } catch {
    // A tab navigated to a different origin no longer belongs to the specimen.
  }
  reviewers.delete(owner);
}

export function closeProjectReviewer(source) {
  activeReviewer(source)?.close();
  reviewers.delete(source);
}

export function openReviewer({ source, turnId, path, scope, preview, standalone }) {
  // Standalone examples should never close or activate a project window.
  const owner = standalone ? `example-${source}-${preview ?? "ready"}` : source;
  const existing = activeReviewer(owner);
  if (existing) {
    existing.focus();
    return;
  }

  // The router matches the whole hash, so the window's inputs go in the query string.
  const url = new URL(window.location.href);
  url.search = new URLSearchParams({ reviewSource: source });
  if (path) url.searchParams.set("path", path);
  if (source === "turn") url.searchParams.set("turnId", turnId);
  else url.searchParams.set("scope", scope);
  if (preview) url.searchParams.set("preview", preview);
  url.hash = reviewerRoute;
  const reviewer = window.open(url.href, "_blank");
  if (!reviewer) return;
  reviewer.opener = null;
  reviewer.name = "suncode-diff-reviewer";
  reviewers.set(owner, reviewer);
}
