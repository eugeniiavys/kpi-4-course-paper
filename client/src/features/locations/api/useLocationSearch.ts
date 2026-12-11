import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { LocationSearchPage } from '@/shared/api/types'

/** Пошук опублікованих локацій за назвою (U-18); `enabled` — щоб не шукати, поки вікно закрите. */
export function useLocationSearch(query: string, enabled = true) {
  return useQuery({
    queryKey: ['locations', 'search', query],
    queryFn: () => apiFetch<LocationSearchPage>(`/locations?query=${encodeURIComponent(query)}`),
    enabled,
    placeholderData: keepPreviousData,
  })
}
