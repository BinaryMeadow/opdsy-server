import { useQuery } from '@tanstack/react-query';
import type { UseQueryResult } from '@tanstack/react-query';
import { api, ApiError, antiforgeryHeader } from '../../api/client';

export const NATURAL_PREFIX = 'natural:';

export interface ReaderVoice {
  key: string;
  pack: string;
  id: string;
  name: string | null;
  gender: 'female' | 'male';
  accent: string | null;
}

export interface ReaderVoices {
  voices: ReaderVoice[];
  defaultVoice: string | null;
}

export function useReaderVoices(): UseQueryResult<ReaderVoices> {
  return useQuery({
    queryKey: ['library', 'speech'],
    queryFn: () => api.get<ReaderVoices>('/api/library/speech'),
    staleTime: 5 * 60 * 1000,
  });
}

export async function fetchSpeech(text: string, voice: string, signal: AbortSignal): Promise<Blob> {
  const response = await fetch('/api/library/speech', {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      Accept: 'audio/wav',
      ...(await antiforgeryHeader()),
    },
    body: JSON.stringify({ text, voice }),
    credentials: 'same-origin',
    cache: 'no-store',
    signal,
  });
  if (!response.ok) {
    throw new ApiError(response.status);
  }
  return response.blob();
}
