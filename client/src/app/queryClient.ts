import { QueryClient } from '@tanstack/react-query'
import { ApiError } from '@/shared/api/apiFetch'

/**
 * Створює QueryClient: помилки 4xx не повторюються (вони не зникнуть від повтору), решта — до 2 разів.
 */
export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        refetchOnWindowFocus: false,
        retry: (failureCount, error) =>
          !(error instanceof ApiError && error.status >= 400 && error.status < 500) && failureCount < 2,
      },
    },
  })
}
