import { useQuery } from '@tanstack/react-query';
import type { UseQueryResult } from '@tanstack/react-query';
import { api } from './client';
import type { LibraryRequest, OrganisationPreview } from './types';

export function useOrganisationPreview(
  libraryId: number | null,
  draft: LibraryRequest | null,
): UseQueryResult<OrganisationPreview> {
  return useQuery({
    queryKey: [
      'organisation-preview',
      libraryId,
      draft?.mode,
      draft?.template,
      draft?.fallbackTemplates,
      draft?.rules,
    ],
    queryFn: () =>
      api.post<OrganisationPreview>(
        `/api/admin/libraries/${String(libraryId ?? 0)}/organisation/preview`,
        {
          mode: draft?.mode,
          template: draft?.template,
          fallbackTemplates: draft?.mode === 'Managed' ? draft.fallbackTemplates : [],
          rules: draft?.rules ?? [],
        },
      ),
    enabled: libraryId !== null && draft !== null,
    placeholderData: (previous) => previous,
    retry: false,
  });
}
