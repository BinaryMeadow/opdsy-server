import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { UseMutationResult, UseQueryResult } from '@tanstack/react-query';
import { api } from './client';

export interface VoiceEntry {
  id: string;
  name: string | null;
  gender: 'female' | 'male';
  accent: string | null;
  bytes: number;
  installed: boolean;
}

export interface VoicePack {
  id: string;
  bytes: number;
  installed: boolean;
  voices: VoiceEntry[];
}

export interface VoiceProgress {
  packId: string;
  state: 'downloading' | 'extracting' | 'failed';
  received: number;
  total: number;
  error: string | null;
}

export interface VoiceStatus {
  packs: VoicePack[];
  defaultVoice: string | null;
  progress: VoiceProgress | null;
}

export interface VoiceRef {
  packId: string;
  voiceId: string;
}

const KEY = ['voices'] as const;

export function voiceLabel(
  voice: { id: string; name: string | null },
  speaker: (id: string) => string,
): string {
  return voice.name ?? speaker(voice.id.replace(/^(vctk|cml-[a-z]+)-/, ''));
}
const ROOT = '/api/admin/voices';

function segment(value: string): string {
  return encodeURIComponent(value);
}

function isActive(status: VoiceStatus | undefined): boolean {
  const progress = status?.progress ?? null;
  return progress !== null && progress.state !== 'failed';
}

export function voiceKey(packId: string, voiceId: string): string {
  return `${packId}/${voiceId}`;
}

export function useVoices(): UseQueryResult<VoiceStatus> {
  return useQuery({
    queryKey: KEY,
    queryFn: () => api.get<VoiceStatus>(ROOT),
    refetchInterval: (query) => (isActive(query.state.data) ? 1000 : false),
  });
}

function useVoiceMutation<T>(
  run: (value: T) => Promise<unknown>,
): UseMutationResult<unknown, Error, T> {
  const client = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSettled: async () => {
      await client.invalidateQueries({ queryKey: KEY });
    },
  });
}

export function useInstallVoicePack(): UseMutationResult<unknown, Error, string> {
  return useVoiceMutation((packId: string) => api.post(`${ROOT}/${segment(packId)}`));
}

export function useRemoveVoicePack(): UseMutationResult<unknown, Error, string> {
  return useVoiceMutation((packId: string) => api.delete(`${ROOT}/${segment(packId)}`));
}

export function useInstallVoice(): UseMutationResult<unknown, Error, VoiceRef> {
  return useVoiceMutation(({ packId, voiceId }: VoiceRef) =>
    api.post(`${ROOT}/${segment(packId)}/${segment(voiceId)}`),
  );
}

export function useRemoveVoice(): UseMutationResult<unknown, Error, VoiceRef> {
  return useVoiceMutation(({ packId, voiceId }: VoiceRef) =>
    api.delete(`${ROOT}/${segment(packId)}/${segment(voiceId)}`),
  );
}

export function useSetDefaultVoice(): UseMutationResult<unknown, Error, string | null> {
  return useVoiceMutation((voice: string | null) => api.put(`${ROOT}/default`, { voice }));
}
