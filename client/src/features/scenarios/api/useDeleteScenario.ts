import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'

/** Видалення власного сценарію (U-11); підтвердження — у модальному вікні (NFR-08). */
export function useDeleteScenario() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/scenarios/${id}`, { method: 'DELETE' }),
    onSuccess: (_, id) => {
      queryClient.removeQueries({ queryKey: ['scenario', id] })
      void queryClient.invalidateQueries({ queryKey: ['scenarios'] })
    },
  })
}
