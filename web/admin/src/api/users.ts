import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from './client';
import { keys } from './keys';
import { sessionKey } from './session';
import { useDeleteById } from './mutations';
import type {
  AppPasswordSummary,
  AuditItem,
  CreatedAppPassword,
  LibraryAccess,
  Role,
  UserLibraryAccess,
  UserSummary,
} from './types';

export function useUsers(): UseQueryResult<UserSummary[]> {
  return useQuery({
    queryKey: keys.users,
    queryFn: () => api.get<UserSummary[]>('/api/admin/users'),
  });
}

interface CreateUser {
  userName: string;
  password: string;
  role: Role;
}

export function useCreateUser(): UseMutationResult<UserSummary, Error, CreateUser> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (user: CreateUser) => api.post<UserSummary>('/api/admin/users', user),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.users }),
  });
}

interface UpdateUser {
  id: number;
  role: Role;
  disabled: boolean;
  displayName: string;
}

export function useUpdateUser(): UseMutationResult<UserSummary, Error, UpdateUser> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ id, role, disabled, displayName }: UpdateUser) =>
      api.put<UserSummary>(`/api/admin/users/${String(id)}`, { role, disabled, displayName }),
    onSuccess: async () => {
      await client.invalidateQueries({ queryKey: keys.users });
      await client.invalidateQueries({ queryKey: sessionKey });
    },
  });
}

export function useSetPassword(): UseMutationResult<
  unknown,
  Error,
  { id: number; password: string }
> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ id, password }: { id: number; password: string }) =>
      api.put(`/api/admin/users/${String(id)}/password`, { password }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.users }),
  });
}

export function useRemovePassword(): UseMutationResult<unknown, Error, number> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (id: number) => api.delete(`/api/admin/users/${String(id)}/password`),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.users }),
  });
}

export function useDeleteUser(): UseMutationResult<unknown, Error, number> {
  return useDeleteById('/api/admin/users', keys.users);
}

export function useAppPasswords(userId: number): UseQueryResult<AppPasswordSummary[]> {
  return useQuery({
    queryKey: keys.appPasswords(userId),
    queryFn: () =>
      api.get<AppPasswordSummary[]>(`/api/admin/users/${String(userId)}/app-passwords`),
  });
}

export function useCreateAppPassword(
  userId: number,
): UseMutationResult<CreatedAppPassword, Error, string> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (name: string) =>
      api.post<CreatedAppPassword>(`/api/admin/users/${String(userId)}/app-passwords`, { name }),
    onSuccess: () => client.invalidateQueries({ queryKey: keys.appPasswords(userId) }),
  });
}

export function useRevokeAppPassword(userId: number): UseMutationResult<unknown, Error, number> {
  return useDeleteById(
    `/api/admin/users/${String(userId)}/app-passwords`,
    keys.appPasswords(userId),
  );
}

export function useLibraryAccess(libraryId: number | null): UseQueryResult<LibraryAccess> {
  return useQuery({
    queryKey: keys.access(libraryId ?? 0),
    queryFn: () => api.get<LibraryAccess>(`/api/admin/libraries/${String(libraryId ?? 0)}/access`),
    enabled: libraryId !== null,
  });
}

export function useSaveLibraryAccess(
  libraryId: number,
): UseMutationResult<unknown, Error, LibraryAccess> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (access: LibraryAccess) =>
      api.put(`/api/admin/libraries/${String(libraryId)}/access`, {
        restricted: access.restricted,
        allowAnonymous: access.allowAnonymous,
        userIds: access.userIds,
      }),
    onSuccess: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: keys.access(libraryId) }),
        client.invalidateQueries({ queryKey: keys.libraries }),
        client.invalidateQueries({ queryKey: keys.users }),
      ]);
    },
  });
}

export function useUserLibraryAccess(userId: number): UseQueryResult<UserLibraryAccess> {
  return useQuery({
    queryKey: keys.userLibraryAccess(userId),
    queryFn: () => api.get<UserLibraryAccess>(`/api/admin/users/${String(userId)}/library-access`),
  });
}

interface SaveUserLibraryAccess {
  limited: boolean;
  libraryIds: number[];
}

export function useSaveUserLibraryAccess(
  userId: number,
): UseMutationResult<UserLibraryAccess, Error, SaveUserLibraryAccess> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (access: SaveUserLibraryAccess) =>
      api.put<UserLibraryAccess>(`/api/admin/users/${String(userId)}/library-access`, access),
    onSuccess: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: keys.users }),
        client.invalidateQueries({ queryKey: keys.libraries }),
      ]);
    },
  });
}

export function useAudit(): UseQueryResult<AuditItem[]> {
  return useQuery({
    queryKey: keys.audit,
    queryFn: () => api.get<AuditItem[]>('/api/admin/audit?limit=100'),
  });
}
