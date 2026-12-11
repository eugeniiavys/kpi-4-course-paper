import { useMutation, useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { PublicScenario, Scenario } from '@/shared/api/types'

/** Опублікований сценарій за посиланням `/p/:slug` (C-09). */
export function usePublicScenario(slug: string) {
  return useQuery({
    queryKey: ['scenarios', 'public', slug],
    queryFn: () => apiFetch<PublicScenario>(`/p/${slug}`),
    staleTime: 60_000,
  })
}

/** «Скопіювати собі» (U-27): створює власний збережений сценарій. */
export function useCopyScenario() {
  return useMutation({
    mutationFn: (slug: string) => apiFetch<Scenario>(`/p/${slug}/copy`, { method: 'POST' }),
  })
}
