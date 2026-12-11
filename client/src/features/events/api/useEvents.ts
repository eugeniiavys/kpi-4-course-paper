import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { EventsPage, Interest } from '@/shared/api/types'
import { toQueryString } from '@/shared/lib/queryString'

/** Фільтри каталогу подій: період, інтерес, район, ціна й пошук. */
export interface EventFilters {
  query?: string
  when?: 'today' | 'weekend' | 'date'
  date?: string
  interest?: Interest
  district?: string
  price?: 'free' | 'paid'
  page?: number
}

/** Сторінка майбутніх опублікованих подій (`GET /events`, U-17). */
export function useEvents(filters: EventFilters) {
  const qs = toQueryString({ ...filters })
  return useQuery({
    queryKey: ['events', 'catalog', qs],
    queryFn: () => apiFetch<EventsPage>(`/events${qs}`),
    placeholderData: keepPreviousData,
  })
}
