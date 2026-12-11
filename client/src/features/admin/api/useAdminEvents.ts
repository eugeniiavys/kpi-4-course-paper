import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { AdminEventsPage, EventStatus } from '@/shared/api/types'

/** Майбутні події будь-якого статусу (A-11). */
export function useAdminEvents(query: string, status: EventStatus | 'all', page: number) {
  const params = new URLSearchParams({ page: String(page) })
  if (query) params.set('query', query)
  if (status !== 'all') params.set('status', status)
  return useQuery({
    queryKey: ['admin', 'events', query, status, page],
    queryFn: () => apiFetch<AdminEventsPage>(`/admin/events?${params}`),
    placeholderData: keepPreviousData,
  })
}

/** Приховати подію без видалення або повернути її. */
export function useEventVisibility() {
  const queryClient = useQueryClient()
  const onSuccess = () => void queryClient.invalidateQueries({ queryKey: ['admin', 'events'] })
  return {
    hide: useMutation({ mutationFn: (id: string) => apiFetch<void>(`/admin/events/${id}/hide`, { method: 'POST' }), onSuccess }),
    unhide: useMutation({ mutationFn: (id: string) => apiFetch<void>(`/admin/events/${id}/unhide`, { method: 'POST' }), onSuccess }),
  }
}
