import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { RateScenarioRequest, Scenario, ScenarioRating } from '@/shared/api/types'

/** Оцінка власного збереженого сценарію (`PUT /scenarios/{id}/rating`); повторний виклик змінює оцінку (U-26). */
export function useRateScenario(scenarioId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: RateScenarioRequest) =>
      apiFetch<ScenarioRating>(`/scenarios/${scenarioId}/rating`, { method: 'PUT', body: { ...body } }),
    onSuccess: (rating) => {
      queryClient.setQueryData<Scenario>(['scenario', scenarioId], (old) => (old ? { ...old, myRating: rating } : old))
    },
  })
}
