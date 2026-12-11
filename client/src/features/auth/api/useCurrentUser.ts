import { useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import { useAuthToken } from '@/shared/api/authToken'
import type { User } from '@/shared/api/types'

export const currentUserKey = ['auth', 'me'] as const

/**
 * Поточний користувач (`GET /auth/me`). Без токена запит не виконується і `data` — `undefined`;
 * відкликаний токен apiFetch забуде сам (401).
 */
export function useCurrentUser() {
  const token = useAuthToken()
  const query = useQuery({
    queryKey: [...currentUserKey, token],
    queryFn: () => apiFetch<User>('/auth/me'),
    enabled: token !== null,
    staleTime: 5 * 60_000,
  })
  return { user: token ? query.data : undefined, isLoggedIn: token !== null, isPending: token !== null && query.isPending }
}
