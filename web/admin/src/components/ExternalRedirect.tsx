import type { ReactNode } from 'react';
import { useEffect } from 'react';
import { Loading } from './Feedback';

export function ExternalRedirect({ to }: { to: string }): ReactNode {
  useEffect(() => {
    window.location.assign(to);
  }, [to]);
  return <Loading />;
}
