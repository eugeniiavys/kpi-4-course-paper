import { useMutation, useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { MetricsResponse } from '@/shared/api/types'

/** Останній зріз показників якості (UI-16): сервер лише читає готові `metric_snapshots`, тож відповідь миттєва. */
export function useMetrics() {
  return useQuery({
    queryKey: ['admin', 'metrics'],
    queryFn: () => apiFetch<MetricsResponse>('/admin/metrics'),
    refetchInterval: 60_000,
  })
}

/** Експорт показників за період у CSV (A-28): завантажує файл з токеном і віддає його браузеру. */
export function useExportMetricsCsv() {
  return useMutation({
    mutationFn: async ({ from, to }: { from: string; to: string }) => {
      const blob = await apiFetch<Blob>(`/admin/metrics.csv?${new URLSearchParams({ from, to })}`, { responseType: 'blob' })
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = `metrics_${from}_${to}.csv`
      link.click()
      URL.revokeObjectURL(url)
    },
  })
}
