import { useCallback } from 'react'
import { useSearchParams } from 'react-router'

type Update = Record<string, string | readonly string[] | null | undefined>

/**
 * Стан каталогу в query-параметрах URL: активна вкладка, фільтри й сторінка переживають оновлення сторінки
 * і ними можна поділитися. Будь-яка зміна фільтра повертає на першу сторінку.
 */
export function useCatalogParams() {
  const [params, setParams] = useSearchParams()

  const update = useCallback(
    (changes: Update) =>
      setParams(
        (prev) => {
          const next = new URLSearchParams(prev)
          for (const [key, value] of Object.entries(changes)) {
            next.delete(key)
            if (Array.isArray(value)) value.forEach((v) => next.append(key, v))
            else if (typeof value === 'string' && value !== '') next.set(key, value)
          }
          if (!('page' in changes)) next.delete('page')
          return next
        },
        { replace: true },
      ),
    [setParams],
  )

  const get = (key: string) => params.get(key) ?? undefined
  const getAll = (key: string) => params.getAll(key)
  const page = Math.max(1, Number(params.get('page')) || 1)

  /** Перемикає значення в багатозначному фільтрі. */
  const toggle = (key: string, value: string) => {
    const current = params.getAll(key)
    update({ [key]: current.includes(value) ? current.filter((v) => v !== value) : [...current, value] })
  }

  return { params, get, getAll, page, update, toggle, setParams }
}
