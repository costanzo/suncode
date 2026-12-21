import { useEffect, useState } from "react";
import { IconButton } from "../../shared/IconButton.jsx";

export function CopyToolDetails({ tool, position, output }) {
  const [feedback, setFeedback] = useState("");
  useEffect(() => {
    if (!feedback) return;
    const timer = setTimeout(() => setFeedback(""), 1800);
    return () => clearTimeout(timer);
  }, [feedback]);

  async function copy() {
    setFeedback("");
    const sections = [
      [position, tool.title, `State: ${tool.state}`],
      ["Request", tool.request],
      ...(output ? [["Live output", output]] : []),
      [tool.live ? "Latest status" : "Result", tool.result],
      ...(tool.error ? [["Error", tool.error]] : []),
    ];
    try {
      await navigator.clipboard.writeText(
        sections.map((section) => section.join("\n")).join("\n\n"),
      );
      setFeedback("Copied");
    } catch {
      setFeedback("Copy failed");
    }
  }

  return (
    <>
      <span
        role="status"
        className={feedback && (feedback === "Copied" ? "is-copied" : "is-error")}
      >
        {feedback}
      </span>
      <IconButton
        icon={feedback === "Copied" ? "check" : "copy"}
        label="Copy selected tool details"
        disabled={!tool}
        onClick={copy}
      />
    </>
  );
}
