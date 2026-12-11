import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import { getToken, setToken } from '@/shared/api/authToken'
import type { AuthResponse, ChangePasswordRequest, UpdateProfileRequest, User } from '@/shared/api/types'
import { currentUserKey } from '@/features/auth/api/useCurrentUser'

export const profileKey = ['profile'] as const

/** Профіль поточного користувача (`GET /profile`): id, email, відображуване ім'я, роль. */
export function useProfile() {
  return useQuery({ queryKey: profileKey, queryFn: () => apiFetch<User>('/profile') })
}

/** Зміна відображуваного імені; нове ім'я одразу потрапляє і в кеш шапки (`/auth/me`). */
export function useUpdateProfile() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: UpdateProfileRequest) => apiFetch<User>('/profile', { method: 'PATCH', body: { ...body } }),
    onSuccess: (user) => {
      queryClient.setQueryData(profileKey, user)
      queryClient.setQueryData([...currentUserKey, getToken()], user)
    },
  })
}

/**
 * Зміна пароля. Сервер відкликає всі попередні токени й повертає новий — його одразу зберігаємо,
 * щоб поточна сесія не обірвалася.
 */
export function useChangePassword() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: ChangePasswordRequest) =>
      apiFetch<AuthResponse>('/profile/change-password', { method: 'POST', body: { ...body } }),
    onSuccess: (auth) => {
      queryClient.setQueryData([...currentUserKey, auth.accessToken], auth.user)
      setToken(auth.accessToken)
    },
  })
}
