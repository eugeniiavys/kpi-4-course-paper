import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { ApproveModerationRequest, ModerationItem } from '@/shared/api/types'

/** Черга модерації подій (A-19, A-20): елементи, що очікують рішення. */
export function useModerationQueue() {
  return useQuery({ queryKey: ['admin', 'moderation'], queryFn: () => apiFetch<ModerationItem[]>('/admin/moderation') })
}

/** Схвалити подію з (за потреби) відредагованими полями (A-21…A-23). */
export function useApproveModeration() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: ApproveModerationRequest }) =>
      apiFetch<{ eventId: string }>(`/admin/moderation/${id}/approve`, { method: 'POST', body }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['admin'] }),
  })
}

/** Відхилити подію (A-24). */
export function useRejectModeration() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiFetch<void>(`/admin/moderation/${id}/reject`, { method: 'POST' }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['admin'] }),
  })
}
