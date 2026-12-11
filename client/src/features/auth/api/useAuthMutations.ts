import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import { setToken } from '@/shared/api/authToken'
import type { AuthResponse, LoginRequest, RegisterRequest } from '@/shared/api/types'
import { currentUserKey } from './useCurrentUser'

/** Після входу/реєстрації: зберегти токен і скинути кеш (ознака «мій» у сценаріях залежить від користувача). */
function useOnAuthenticated() {
  const queryClient = useQueryClient()
  return (auth: AuthResponse) => {
    setToken(auth.accessToken)
    queryClient.removeQueries({ queryKey: ['scenario'] })
    queryClient.setQueryData([...currentUserKey, auth.accessToken], auth.user)
  }
}

/** Вхід за email і паролем (G-04). */
export function useLogin() {
  const onAuthenticated = useOnAuthenticated()
  return useMutation({
    mutationFn: (body: LoginRequest) => apiFetch<AuthResponse>('/auth/login', { method: 'POST', body: { ...body } }),
    onSuccess: onAuthenticated,
  })
}

/** Реєстрація (G-03): сервер одразу повертає токен. */
export function useRegister() {
  const onAuthenticated = useOnAuthenticated()
  return useMutation({
    mutationFn: (body: RegisterRequest) => apiFetch<AuthResponse>('/auth/register', { method: 'POST', body: { ...body } }),
    onSuccess: onAuthenticated,
  })
}

/** Вихід (U-01): сервер відкликає всі токени; локальний токен і кеш видаляються навіть при помилці мережі. */
export function useLogout() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => apiFetch<void>('/auth/logout', { method: 'POST' }),
    onSettled: () => {
      setToken(null)
      queryClient.clear()
    },
  })
}
