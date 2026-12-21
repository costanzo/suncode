// A replacement is aligned side by side in the reviewer. A unified hunk lists its
// removed lines first, then its inserted lines, with a single copy of unchanged rows.
export function unifiedDiff(file) {
  if (!file?.changes) return [];
  const lines = [];
  for (const block of file.blocks) {
    for (const { before, after } of block.rows) {
      if (block.kind === "context") {
        lines.push({
          kind: "context",
          oldLine: before.number,
          newLine: after.number,
          text: " " + before.text,
        });
      } else if (before) {
        lines.push({ kind: "deletion", oldLine: before.number, text: "-" + before.text });
      }
    }
    if (block.kind === "change") {
      for (const { after } of block.rows) {
        if (after) lines.push({ kind: "addition", newLine: after.number, text: "+" + after.text });
      }
    }
  }
  const oldLength = lines.length - file.additions;
  const newLength = lines.length - file.deletions;
  const oldStart = oldLength ? (file.oldStart ?? 1) : 0;
  const newStart = newLength ? (file.newStart ?? 1) : 0;
  const text = `@@ -${oldStart},${oldLength} +${newStart},${newLength} @@`;
  return [{ kind: "hunk", text }, ...lines];
}

export function gitPatch(file, lines) {
  const oldPath = file.oldPath ?? file.path;
  const added = file.status === "A" || file.status === "?";
  const deleted = file.status === "D";
  return [
    `diff --git a/${oldPath} b/${file.path}`,
    ...(added ? ["new file mode 100644"] : []),
    ...(deleted ? ["deleted file mode 100644"] : []),
    ...(file.oldPath ? [`rename from ${oldPath}`, `rename to ${file.path}`] : []),
    added ? "--- /dev/null" : `--- a/${oldPath}`,
    deleted ? "+++ /dev/null" : `+++ b/${file.path}`,
    ...lines.map((line) => line.text),
    "",
  ].join("\n");
}
