import { useQuery, useQueries } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { Scenario } from '@/shared/api/types'

const scenarioQuery = (id: string) => ({
  queryKey: ['scenario', id],
  queryFn: () => apiFetch<Scenario>(`/scenarios/${id}`),
})

/** Один сценарій за id (`GET /scenarios/{id}`). */
export function useScenario(id: string) {
  return useQuery(scenarioQuery(id))
}

/** Кілька сценаріїв (сторінка результатів після перезавантаження). */
export function useScenarios(ids: string[]) {
  return useQueries({ queries: ids.map(scenarioQuery) })
}
