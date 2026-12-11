import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { Alternative } from '@/shared/api/types'

/** До 5 альтернатив для точки сценарію (G-14); запит лише коли відкрито вікно заміни. */
export function useAlternatives(scenarioId: string, position: number | null) {
  return useQuery({
    queryKey: ['scenario', scenarioId, 'alternatives', position],
    queryFn: () => apiFetch<Alternative[]>(`/scenarios/${scenarioId}/points/${position}/alternatives`),
    enabled: position !== null,
    staleTime: 0,
  })
}
