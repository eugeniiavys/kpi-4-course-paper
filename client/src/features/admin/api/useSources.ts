import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { RunSourceResult, SourceItem, SourceRun } from '@/shared/api/types'

/** Джерела даних з останнім запуском (A-14). */
export function useSources() {
  return useQuery({ queryKey: ['admin', 'sources'], queryFn: () => apiFetch<SourceItem[]>('/admin/sources') })
}

/** Журнал запусків (A-18): останні 50 запусків усіх джерел. */
export function useRuns() {
  return useQuery({ queryKey: ['admin', 'runs'], queryFn: () => apiFetch<SourceRun[]>('/admin/runs') })
}

/** Ручний запуск джерела: сервер повертає `202 Accepted` + `runId`, сама робота йде у фоні (spec §4.10). */
export function useRunSource() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (sourceId: string) => apiFetch<RunSourceResult>(`/admin/sources/${sourceId}/run`, { method: 'POST' }),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ['admin'] }),
  })
}

/** Стан запуску; опитується раз на 3 с, доки запуск не завершиться. */
export function useRun(runId: string | null) {
  return useQuery({
    queryKey: ['admin', 'run', runId],
    queryFn: () => apiFetch<SourceRun>(`/admin/runs/${runId}`),
    enabled: runId !== null,
    refetchInterval: (query) => {
      const status = query.state.data?.status
      return status === 'Succeeded' || status === 'Failed' ? false : 3000
    },
  })
}
