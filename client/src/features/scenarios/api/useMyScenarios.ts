import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { ScenarioCard } from '@/shared/api/types'

export interface MyScenariosFilter {
  search: string
  published: 'all' | 'published' | 'drafts'
  sort: 'newest' | 'oldest'
}

/** «Мої сценарії» (U-09, U-10): пошук за назвою, фільтр за публікацією, сортування за датою. */
export function useMyScenarios(filter: MyScenariosFilter) {
  const params = new URLSearchParams({ sort: filter.sort })
  if (filter.search.trim()) params.set('search', filter.search.trim())
  if (filter.published !== 'all') params.set('published', String(filter.published === 'published'))
  return useQuery({
    queryKey: ['scenarios', 'mine', filter],
    queryFn: () => apiFetch<ScenarioCard[]>(`/scenarios/mine?${params}`),
    placeholderData: keepPreviousData,
  })
}
