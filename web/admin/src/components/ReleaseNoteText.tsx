import type { ReactNode } from 'react';

const TOKEN = /\*\*([^*]+)\*\*|`([^`]+)`|\[([^\]]+)\]\(([^)\s]+)\)/g;

export function ReleaseNoteText({ text }: { text: string }): ReactNode {
  const parts: ReactNode[] = [];
  let last = 0;
  for (const match of text.matchAll(TOKEN)) {
    const [whole, bold, code, linkText, href] = match;
    parts.push(text.slice(last, match.index));
    const key = match.index;
    if (bold !== undefined) {
      parts.push(<strong key={key}>{bold}</strong>);
    } else if (code !== undefined) {
      parts.push(<code key={key}>{code}</code>);
    } else if (href?.startsWith('https://') === true) {
      parts.push(
        <a key={key} href={href} rel="noreferrer">
          {linkText}
        </a>,
      );
    } else {
      parts.push(linkText);
    }
    last = match.index + whole.length;
  }
  parts.push(text.slice(last));
  return <>{parts}</>;
}
