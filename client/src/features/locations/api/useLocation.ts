import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { LocationCard } from '@/shared/api/types'

/** Картка локації (`GET /locations/{id}`, G-11). */
export function useLocation(id: string) {
  return useQuery({
    queryKey: ['location', id],
    queryFn: () => apiFetch<LocationCard>(`/locations/${id}`),
  })
}
