import { Icon } from "../../../../shared/Icon.jsx";

// The specimen colors illustrative source text. The native design calls for AvaloniaEdit + TextMate.
function Syntax({ text }) {
  const tokens = text.split(
    /("[^"\n]*"|'[^'\n]*'|\/\*.*?\*\/|\b\d+(?:px)?\b|--[\w-]+|\b(?:var|display|grid|color|background|min-width|height|font-family|user-select|public|class)\b)/g,
  );
  return tokens.map((token, index) => {
    let kind = "punctuation";
    if (/^["']/.test(token)) kind = "string";
    else if (token.startsWith("/*")) kind = "comment";
    else if (/^\d/.test(token)) kind = "number";
    else if (token.startsWith("--")) kind = "type";
    else if (/^[a-z][\w-]*$/.test(token)) kind = "keyword";
    return (
      <span key={index} className={`workspace-editor-token is-${kind}`}>
        {token}
      </span>
    );
  });
}

function ChangedText({ text, other }) {
  if (other === undefined || other === text) return <Syntax text={text} />;
  let start = 0;
  while (start < Math.min(text.length, other.length) && text[start] === other[start]) start++;
  let end = 0;
  while (
    end < Math.min(text.length, other.length) - start &&
    text[text.length - end - 1] === other[other.length - end - 1]
  )
    end++;
  return (
    <>
      <Syntax text={text.slice(0, start)} />
      <mark>
        <Syntax text={text.slice(start, text.length - end)} />
      </mark>
      <Syntax text={text.slice(text.length - end)} />
    </>
  );
}

// Only intervene in a single pane. Cloning the range preserves partial first and last lines.
export function copyDiffSelection(event, file) {
  const selection = window.getSelection();
  if (!event.clipboardData || !selection || selection.isCollapsed || selection.rangeCount !== 1)
    return;
  const range = selection.getRangeAt(0);
  const pane = event.currentTarget;
  if (!pane.contains(range.startContainer) || !pane.contains(range.endContainer)) return;
  const fragment = range.cloneContents();
  const decorations = fragment.querySelectorAll("[data-decoration]");
  if (!decorations.length) return;

  for (const element of decorations) {
    // Context rows are identical on both sides. Other decorations are gutters or fold controls.
    const context = file.blocks[element.dataset.foldIndex];
    element.textContent = context
      ? context.rows.map(({ before }) => before.text + "\n").join("")
      : "";
  }
  event.clipboardData.setData("text/plain", fragment.textContent);
  event.preventDefault();
}

export function DiffDocument({ file, side, expanded, activeChange, onToggleContext }) {
  const otherSide = side === "before" ? "after" : "before";
  return (
    <div className="diff-reviewer-lines">
      {file.blocks.map((block, blockIndex) => {
        const foldable = block.kind === "context" && block.rows.length > 3;
        const isExpanded = expanded.has(block.id);
        return (
          <div
            key={block.id}
            data-change={block.changeIndex ?? undefined}
            className={`diff-reviewer-block ${block.kind === "change" && activeChange === block.changeIndex ? "is-current" : ""}`}
          >
            {foldable && (
              <button
                type="button"
                className="diff-reviewer-fold"
                data-decoration="true"
                data-fold-index={isExpanded ? undefined : blockIndex}
                aria-expanded={isExpanded}
                onClick={() => onToggleContext(block.id)}
              >
                <Icon name={isExpanded ? "arrow-up" : "expand"} size={12} />
                {isExpanded ? "Collapse" : `${block.rows.length} unmodified lines`}
              </button>
            )}
            {(!foldable || isExpanded) &&
              block.rows.map((row, index) => {
                const line = row[side];
                const other = row[otherSide];
                if (!line)
                  return (
                    <div
                      key={index}
                      className="diff-reviewer-line is-placeholder"
                      aria-hidden="true"
                    />
                  );
                return (
                  <div
                    key={index}
                    className={`diff-reviewer-line ${block.kind === "change" ? `is-${side}` : ""}`}
                  >
                    <span
                      className="diff-reviewer-line-number"
                      data-decoration="true"
                      aria-hidden="true"
                    >
                      {line.number}
                    </span>
                    <code>
                      <ChangedText
                        text={line.text}
                        other={block.kind === "change" ? other?.text : undefined}
                      />
                      {"\n"}
                    </code>
                  </div>
                );
              })}
          </div>
        );
      })}
    </div>
  );
}
