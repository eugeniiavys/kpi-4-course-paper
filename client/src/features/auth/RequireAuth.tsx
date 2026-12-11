import type { ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router'
import { useAuthToken } from '@/shared/api/authToken'

/** Сторінки лише для зареєстрованих: гостя переводить на вхід із поверненням назад. Права перевіряє сервер. */
export function RequireAuth({ children }: { children: ReactNode }) {
  const token = useAuthToken()
  const location = useLocation()
  if (!token) {
    return <Navigate to={`/login?next=${encodeURIComponent(location.pathname + location.search)}`} replace />
  }
  return children
}
