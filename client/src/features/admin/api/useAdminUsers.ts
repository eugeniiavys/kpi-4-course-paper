import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { AdminUserCard, AdminUsersPage } from '@/shared/api/types'

/** Список користувачів з пошуком і фільтром за роллю (A-02, A-03) — лише перегляд. */
export function useAdminUsers(query: string, role: 'all' | 'User' | 'Admin', page: number) {
  const params = new URLSearchParams({ page: String(page) })
  if (query) params.set('query', query)
  if (role !== 'all') params.set('role', role)
  return useQuery({
    queryKey: ['admin', 'users', query, role, page],
    queryFn: () => apiFetch<AdminUsersPage>(`/admin/users?${params}`),
    placeholderData: keepPreviousData,
  })
}

/** Картка облікового запису (A-04). */
export function useAdminUser(id: string | null) {
  return useQuery({
    queryKey: ['admin', 'user', id],
    queryFn: () => apiFetch<AdminUserCard>(`/admin/users/${id}`),
    enabled: !!id,
  })
}
