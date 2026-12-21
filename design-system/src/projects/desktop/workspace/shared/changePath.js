// Keep the filename and its parent. Add ancestors only to disambiguate matching suffixes.
export function displayChangePath(path, changes) {
  const parts = path.split("/");
  for (let depth = 2; depth < parts.length; depth++) {
    const suffix = parts.slice(-depth).join("/");
    const duplicate = changes.some(
      (other) =>
        other.path !== path && (other.path === suffix || other.path.endsWith("/" + suffix)),
    );
    if (!duplicate) return suffix;
  }
  return path;
}
