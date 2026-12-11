import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { CatalogPage, Interest } from '@/shared/api/types'
import { toQueryString } from '@/shared/lib/queryString'

export type CatalogSort = 'date' | 'popular'

/** Фільтри каталогу сценаріїв: район старту, найбільший бюджет (₴), тривалість (год) та інтерес з анкети. */
export interface ScenarioCatalogFilters {
  district?: string
  maxBudget?: string
  duration?: string
  interest?: Interest
}

/** Каталог опублікованих сценаріїв (G-16) з фільтрами й пагінацією. */
export function useCatalog(sort: CatalogSort, page: number, filters: ScenarioCatalogFilters = {}) {
  const qs = toQueryString({ sort, page, ...filters })
  return useQuery({
    queryKey: ['scenarios', 'catalog', qs],
    queryFn: () => apiFetch<CatalogPage>(`/catalog/scenarios${qs}`),
    placeholderData: keepPreviousData,
  })
}
