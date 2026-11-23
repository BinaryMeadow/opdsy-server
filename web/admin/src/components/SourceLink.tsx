import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Icon } from './Icon';

function safe(url: string | null): string | null {
  if (url === null) {
    return null;
  }
  try {
    const parsed = new URL(url);
    return parsed.protocol === 'https:' || parsed.protocol === 'http:' ? parsed.href : null;
  } catch {
    return null;
  }
}

export function SourceLink({
  url,
  provider,
  className,
}: {
  url: string | null;
  provider: string;
  className?: string | undefined;
}): ReactNode {
  const { t } = useTranslation();
  const href = safe(url);
  if (href === null) {
    return null;
  }
  return (
    <a href={href} rel="noopener noreferrer" className={className}>
      {t('common.viewOn', { provider })}
      <Icon name="open" size={14} />
    </a>
  );
}
