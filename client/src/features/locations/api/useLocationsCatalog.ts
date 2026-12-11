import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { LocationSearchPage } from '@/shared/api/types'
import { toQueryString } from '@/shared/lib/queryString'

/** Фільтри каталогу локацій (U-19); масиви — будь-яке з обраних, теги — усі обрані. */
export interface LocationFilters {
  query?: string
  categories?: string[]
  districts?: string[]
  tags?: string[]
  price?: string[]
  sort?: 'recommended' | 'name'
  page?: number
}

/** Сторінка каталогу опублікованих локацій (`GET /locations`, U-16…U-19). */
export function useLocationsCatalog(filters: LocationFilters) {
  const qs = toQueryString({ ...filters })
  return useQuery({
    queryKey: ['locations', 'catalog', qs],
    queryFn: () => apiFetch<LocationSearchPage>(`/locations${qs}`),
    placeholderData: keepPreviousData,
  })
}
