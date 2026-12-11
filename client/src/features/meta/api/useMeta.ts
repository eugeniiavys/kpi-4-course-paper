import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { Meta } from '@/shared/api/types'

/** Довідники й варіанти анкети (`GET /meta`); змінюються рідко, тож кешуються надовго. */
export function useMeta() {
  return useQuery({
    queryKey: ['meta'],
    queryFn: () => apiFetch<Meta>('/meta'),
    staleTime: 60 * 60 * 1000,
  })
}
