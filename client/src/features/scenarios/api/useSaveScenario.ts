import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { Scenario } from '@/shared/api/types'

/** Зберегти згенерований сценарій собі (U-08); для гостя викликається після входу (G-15). */
export function useSaveScenario() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiFetch<Scenario>(`/scenarios/${id}/save`, { method: 'POST' }),
    onSuccess: (scenario) => {
      queryClient.setQueryData(['scenario', scenario.id], scenario)
      void queryClient.invalidateQueries({ queryKey: ['scenarios', 'mine'] })
    },
  })
}
