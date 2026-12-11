import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { Scenario, UpdateScenarioRequest } from '@/shared/api/types'

/**
 * Редагування власного сценарію (U-11): назва, час старту, новий порядок/склад точок.
 * Сервер перераховує часову лінію; відповідь одразу кладеться в кеш.
 */
export function useUpdateScenario(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: UpdateScenarioRequest) => apiFetch<Scenario>(`/scenarios/${id}`, { method: 'PATCH', body }),
    onSuccess: (scenario) => {
      queryClient.setQueryData(['scenario', id], scenario)
      void queryClient.invalidateQueries({ queryKey: ['scenarios', 'mine'] })
    },
  })
}
