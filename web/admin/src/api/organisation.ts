import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from './client';
import { keys } from './keys';
import type { ImportBatch, LibraryRequest, OrganisationPreview } from './types';

export function useOrganisationPreview(
  libraryId: number | null,
  draft: LibraryRequest | null,
): UseQueryResult<OrganisationPreview> {
  return useQuery({
    queryKey: ['organisation-preview', libraryId, draft?.mode, draft?.template, draft?.rules],
    queryFn: () =>
      api.post<OrganisationPreview>(
        `/api/admin/libraries/${String(libraryId ?? 0)}/organisation/preview`,
        {
          mode: draft?.mode,
          template: draft?.template,
          rules: draft?.rules ?? [],
        },
      ),
    enabled: libraryId !== null && draft !== null,
    placeholderData: (previous) => previous,
    retry: false,
  });
}

export function useImports(libraryId: number | null): UseQueryResult<ImportBatch[]> {
  return useQuery({
    queryKey: keys.imports(libraryId ?? 0),
    queryFn: () => api.get<ImportBatch[]>(`/api/admin/libraries/${String(libraryId ?? 0)}/imports`),
    enabled: libraryId !== null,
    refetchInterval: (query) =>
      query.state.data?.some((batch) => batch.state === 'Running' || batch.state === 'Undoing') ===
      true
        ? 1500
        : false,
  });
}

export function useImportBatch(batch: ImportBatch, enabled: boolean): UseQueryResult<ImportBatch> {
  return useQuery({
    queryKey: [
      ...keys.imports(batch.libraryId),
      batch.batchId,
      batch.state,
      batch.moved,
      batch.restored,
    ],
    queryFn: () =>
      api.get<ImportBatch>(
        `/api/admin/libraries/${String(batch.libraryId)}/imports/${batch.batchId}`,
      ),
    enabled,
  });
}

type ImportAction =
  | { kind: 'plan' }
  | { kind: 'confirm'; batchId: string; fingerprint: string }
  | { kind: 'undo'; batchId: string };

export function useImportAction(
  libraryId: number,
): UseMutationResult<ImportBatch, Error, ImportAction> {
  const client = useQueryClient();
  const base = `/api/admin/libraries/${String(libraryId)}/imports`;
  return useMutation({
    mutationFn: (action: ImportAction) => {
      switch (action.kind) {
        case 'plan':
          return api.post<ImportBatch>(base);
        case 'confirm':
          return api.post<ImportBatch>(`${base}/${action.batchId}/confirm`, {
            fingerprint: action.fingerprint,
          });
        case 'undo':
          return api.post<ImportBatch>(`${base}/${action.batchId}/undo`);
      }
    },
    onSuccess: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: keys.imports(libraryId) }),
        client.invalidateQueries({ queryKey: keys.libraries }),
      ]);
    },
  });
}
