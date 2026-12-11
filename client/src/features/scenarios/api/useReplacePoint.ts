import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { Scenario } from '@/shared/api/types'

/** Заміна точки сценарію (G-13): сервер перераховує час, вартість і маршрут. */
export function useReplacePoint(scenarioId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ position, locationId }: { position: number; locationId: string }) =>
      apiFetch<Scenario>(`/scenarios/${scenarioId}/points/${position}/replace`, {
        method: 'POST',
        body: { locationId },
      }),
    onSuccess: (scenario) => {
      queryClient.setQueryData(['scenario', scenarioId], scenario)
      void queryClient.invalidateQueries({ queryKey: ['scenario', scenarioId, 'alternatives'] })
    },
  })
}
