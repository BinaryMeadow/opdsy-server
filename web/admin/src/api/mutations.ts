import { useMutation, useQueryClient } from '@tanstack/react-query';
import type { QueryKey, UseMutationResult } from '@tanstack/react-query';
import { api } from './client';

export function useDeleteById(
  base: string,
  invalidate: QueryKey,
): UseMutationResult<unknown, Error, number> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: number) => api.delete(`${base}/${String(id)}`),
    onSuccess: () => {
      void client.invalidateQueries({ queryKey: invalidate });
    },
  });
}
