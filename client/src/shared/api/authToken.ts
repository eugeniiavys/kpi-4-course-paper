import { useSyncExternalStore } from 'react'

const KEY = 'cityscript.accessToken'
const listeners = new Set<() => void>()

/** Поточний access token (JWT) або null для гостя. */
export function getToken(): string | null {
  return localStorage.getItem(KEY)
}

/** Зберігає токен після входу/реєстрації або видаляє його (`null`) після виходу. */
export function setToken(token: string | null) {
  if (token) localStorage.setItem(KEY, token)
  else localStorage.removeItem(KEY)
  listeners.forEach((l) => l())
}

function subscribe(listener: () => void) {
  listeners.add(listener)
  // Вихід/вхід в іншій вкладці.
  const onStorage = (e: StorageEvent) => e.key === KEY && listener()
  window.addEventListener('storage', onStorage)
  return () => {
    listeners.delete(listener)
    window.removeEventListener('storage', onStorage)
  }
}

/** Хук: токен з підпискою на зміни (перемальовує шапку й сторінки після входу/виходу). */
export function useAuthToken(): string | null {
  return useSyncExternalStore(subscribe, getToken, () => null)
}
