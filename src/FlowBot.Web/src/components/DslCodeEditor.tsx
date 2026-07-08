import React, { useRef, useEffect } from 'react';

interface DslCodeEditorProps {
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
  onSave?: () => void;
}

export function DslCodeEditor({ value, onChange, placeholder, onSave }: DslCodeEditorProps) {
  const textareaRef = useRef<HTMLTextAreaElement>(null);
  const preRef = useRef<HTMLPreElement>(null);

  // Sync scroll from textarea to pre
  const handleScroll = () => {
    if (textareaRef.current && preRef.current) {
      preRef.current.scrollTop = textareaRef.current.scrollTop;
      preRef.current.scrollLeft = textareaRef.current.scrollLeft;
    }
  };

  // Sync scroll on value change just in case
  useEffect(() => {
    handleScroll();
  }, [value]);

  const handleKeyDown = (e: React.KeyboardEvent<HTMLTextAreaElement>) => {
    if ((e.ctrlKey || e.metaKey) && e.key === 's') {
      e.preventDefault();
      if (onSave) {
        onSave();
      }
    }
  };

  // JS-like DSL Syntax Highlighting Function with strict tokenization to prevent recursive replacement bugs
  const highlightDSL = (code: string): string => {
    if (!code) return '';

    // Regex to split code into tokens: strings, comments, numbers, words, operators/punctuation, and whitespaces
    const tokenRegex = /(\/\*[\s\S]*?\*\/|\/\/[^\n]*|`[\s\S]*?`|"(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'|\b\d+(?:\.\d+)?\b|\b[a-zA-Z_$][a-zA-Z0-9_$]*\b|[{}()[\].,;:+\-*/%&|^!~=<>? ]|\s+|\n)/g;

    const parts = code.split(tokenRegex);

    // Helpers to check type and lookahead for function invocation
    const isNextParen = (index: number): boolean => {
      for (let j = index + 1; j < parts.length; j++) {
        if (!parts[j]) continue;
        if (/^\s+$/.test(parts[j])) continue;
        return parts[j] === '(';
      }
      return false;
    };

    const escapeHtml = (text: string): string => {
      return text
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;');
    };

    const keywords = new Set([
      'const', 'let', 'var', 'function', 'return', 'if', 'else', 'for', 'while', 'do',
      'switch', 'case', 'break', 'continue', 'default', 'async', 'await', 'try', 'catch',
      'throw', 'new', 'this', 'class', 'extends', 'import', 'export', 'from', 'as', 'in', 'of',
      'typeof', 'instanceof', 'void', 'delete', 'debugger'
    ]);

    const constants = new Set(['true', 'false', 'null', 'undefined', 'NaN', 'Infinity']);

    const dslBuiltins = new Set([
      'flow', 'click', 'tap', 'find', 'match', 'wait', 'tone', 'vibrate', 'ocr', 'swipe',
      'whenMatched', 'whenNotMatched', 'loopSteps', 'defaultSteps', 'steps', 'StepKind',
      'OcrSwitch', 'Repeat', 'FindTap', 'Text', 'Plan', 'Step', 'ocrBranches'
    ]);

    const highlighted = parts.map((part, i) => {
      if (!part) return '';

      // 1. Comments
      if (part.startsWith('//') || part.startsWith('/*')) {
        return `<span class="text-slate-500 italic font-mono">${escapeHtml(part)}</span>`;
      }

      // 2. Strings
      if (part.startsWith('"') || part.startsWith("'") || part.startsWith('`')) {
        return `<span class="text-teal-400 font-mono">${escapeHtml(part)}</span>`;
      }

      // 3. Numbers
      if (/^\d+(?:\.\d+)?$/.test(part)) {
        return `<span class="text-indigo-400">${escapeHtml(part)}</span>`;
      }

      // 4. Identifiers/Words
      if (/^[a-zA-Z_$][a-zA-Z0-9_$]*$/.test(part)) {
        if (keywords.has(part)) {
          return `<span class="text-pink-400 font-bold">${escapeHtml(part)}</span>`;
        }
        if (constants.has(part)) {
          return `<span class="text-amber-400 font-semibold">${escapeHtml(part)}</span>`;
        }
        if (dslBuiltins.has(part)) {
          return `<span class="text-sky-400 font-semibold font-mono">${escapeHtml(part)}</span>`;
        }
        if (isNextParen(i)) {
          return `<span class="text-emerald-400">${escapeHtml(part)}</span>`;
        }
        return escapeHtml(part);
      }

      // 5. Operators & punctuation
      if (/^[{}()[\].,;:+\-*/%&|^!~=<>?]$/.test(part)) {
        return `<span class="text-slate-500 font-bold">${escapeHtml(part)}</span>`;
      }

      // 6. Whitespace and everything else
      return escapeHtml(part);
    });

    return highlighted.join('');
  };

  // We enforce exactly identical CSS properties for font, padding, line-height, letter-spacing
  // to guarantee that the transparent text in textarea sits EXACTLY on top of the highlighted text in the <pre> tag.
  const commonStyles: React.CSSProperties = {
    fontFamily: 'JetBrains Mono, ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, "Liberation Mono", "Courier New", monospace',
    fontSize: '12px',
    lineHeight: '1.625', // matches leading-relaxed
    padding: '20px',
    margin: '0',
    border: '0',
    letterSpacing: 'normal',
    whiteSpace: 'pre-wrap',
    wordBreak: 'break-all',
  };

  return (
    <div className="absolute inset-0 w-full h-full bg-slate-950 rounded-b-2xl overflow-hidden relative">
      {/* Background Code Highlight Layer (Unclickable, no events) */}
      <pre
        ref={preRef}
        style={{ ...commonStyles, pointerEvents: 'none' }}
        className="absolute inset-0 w-full h-full overflow-hidden text-slate-200 select-none z-0 bg-slate-950"
        dangerouslySetInnerHTML={{ __html: highlightDSL(value) + '\n' }} // Added newline to prevent vertical scroll lag on last empty line
      />

      {/* Foreground Editing Layer (Pristine transparent text, cursor caret fully visible) */}
      <textarea
        ref={textareaRef}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        onKeyDown={handleKeyDown}
        onScroll={handleScroll}
        placeholder={placeholder}
        style={{
          ...commonStyles,
          background: 'transparent',
          color: 'transparent',
          caretColor: '#38bdf8', // sky-400 caret color
          outline: 'none',
          resize: 'none',
        }}
        className="absolute inset-0 w-full h-full overflow-auto z-10 focus:outline-none selection:bg-slate-800/80"
        spellCheck="false"
        id="dsl-code-textarea"
      />
    </div>
  );
}
