import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { request, resetAntiforgery } from './client';
import type { Session } from './types';

export const sessionKey = ['session'] as const;

export function useSession(): UseQueryResult<Session> {
  return useQuery({
    queryKey: sessionKey,
    queryFn: () => request<Session>('GET', '/api/session', { quietUnauthorised: true }),
    staleTime: 30_000,
  });
}

export function isAdmin(session: Session | undefined): boolean {
  return session?.authenticated === true && session.role === 'admin';
}

interface Credentials {
  userName: string;
  password: string;
  displayName?: string;
  rememberMe?: boolean;
}

export function useSignIn(): UseMutationResult<Session, Error, Credentials> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: async (credentials: Credentials) => {
      const session = await request<Session>('POST', '/api/session', {
        body: credentials,
        quietUnauthorised: true,
      });
      resetAntiforgery();
      return session;
    },
    onSuccess: async () => {
      client.removeQueries({ predicate: (query) => query.queryKey[0] !== sessionKey[0] });
      await client.invalidateQueries({ queryKey: sessionKey });
    },
  });
}

export function useSignOut(): UseMutationResult<void, Error, void> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: async () => {
      await request<undefined>('DELETE', '/api/session', { quietUnauthorised: true });
      resetAntiforgery();
    },
    onSettled: async () => {
      client.removeQueries({ predicate: (query) => query.queryKey[0] !== sessionKey[0] });
      await client.invalidateQueries({ queryKey: sessionKey });
    },
  });
}

export function useCompleteSetup(): UseMutationResult<Session, Error, Credentials> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: async (credentials: Credentials) => {
      await request<unknown>('POST', '/api/setup', { body: credentials, quietUnauthorised: true });
      resetAntiforgery();
      const session = await request<Session>('POST', '/api/session', {
        body: credentials,
        quietUnauthorised: true,
      });
      resetAntiforgery();
      return session;
    },
    onSuccess: (session) => {
      client.setQueryData(sessionKey, session);
    },
  });
}
