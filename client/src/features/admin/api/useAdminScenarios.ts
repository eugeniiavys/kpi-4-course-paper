import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { AdminScenariosPage } from '@/shared/api/types'

/** Опубліковані сценарії, зокрема приховані (A-07). */
export function useAdminScenarios(query: string, hidden: 'all' | 'visible' | 'hidden', page: number) {
  const params = new URLSearchParams({ page: String(page) })
  if (query) params.set('query', query)
  if (hidden !== 'all') params.set('hidden', String(hidden === 'hidden'))
  return useQuery({
    queryKey: ['admin', 'scenarios', query, hidden, page],
    queryFn: () => apiFetch<AdminScenariosPage>(`/admin/scenarios?${params}`),
    placeholderData: keepPreviousData,
  })
}

/** Приховати сценарій з причиною або повернути його. */
export function useScenarioVisibility() {
  const queryClient = useQueryClient()
  const onSuccess = () => {
    void queryClient.invalidateQueries({ queryKey: ['admin', 'scenarios'] })
    void queryClient.invalidateQueries({ queryKey: ['scenarios'] })
  }
  return {
    hide: useMutation({
      mutationFn: ({ id, reason }: { id: string; reason: string }) =>
        apiFetch<void>(`/admin/scenarios/${id}/hide`, { method: 'POST', body: { reason } }),
      onSuccess,
    }),
    unhide: useMutation({
      mutationFn: (id: string) => apiFetch<void>(`/admin/scenarios/${id}/unhide`, { method: 'POST' }),
      onSuccess,
    }),
  }
}
