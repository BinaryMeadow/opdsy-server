import type { ReactNode } from 'react';
import { Navigate, useSearchParams } from 'react-router';

export function OrganisationPage(): ReactNode {
  const [params] = useSearchParams();
  const library = params.get('library');
  return (
    <Navigate
      to={library === null ? '/libraries' : `/libraries/${encodeURIComponent(library)}`}
      replace
    />
  );
}
