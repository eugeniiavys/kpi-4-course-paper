import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { PublishResult, Scenario } from '@/shared/api/types'

/** Публікація за посиланням і, за бажанням, у каталозі (U-12); повторний виклик змінює лише прапорець каталогу. */
export function usePublishScenario(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (inCatalog: boolean) =>
      apiFetch<PublishResult>(`/scenarios/${id}/publish`, { method: 'POST', body: { inCatalog } }),
    onSuccess: (result) => {
      queryClient.setQueryData<Scenario>(['scenario', id], (s) =>
        s ? { ...s, publicSlug: result.slug, isInCatalog: result.inCatalog } : s,
      )
      void queryClient.invalidateQueries({ queryKey: ['scenarios'] })
    },
  })
}

/** Зняти з публікації: посилання перестає працювати, сценарій зникає з каталогу. */
export function useUnpublishScenario(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => apiFetch<void>(`/scenarios/${id}/unpublish`, { method: 'POST' }),
    onSuccess: () => {
      queryClient.setQueryData<Scenario>(['scenario', id], (s) => (s ? { ...s, publicSlug: null, isInCatalog: false } : s))
      void queryClient.invalidateQueries({ queryKey: ['scenarios'] })
    },
  })
}
