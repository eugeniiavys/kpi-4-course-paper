import type { FieldValues, Path, UseFormSetError } from 'react-hook-form'
import { ApiError } from '@/shared/api/apiFetch'

/**
 * Переносить помилки полів із ProblemDetails сервера у react-hook-form, щоб показати їх поруч із полями
 * (валідація — на сервері, NFR-05). Повертає загальне повідомлення, якщо помилка не стосується відомих полів.
 */
export function applyServerErrors<T extends FieldValues>(error: unknown, fields: readonly Path<T>[], setError: UseFormSetError<T>) {
  if (!(error instanceof ApiError)) return 'Не вдалося з’єднатися із сервером. Спробуйте ще раз.'
  let rest: string | null = null
  for (const e of error.errors) {
    if ((fields as readonly string[]).includes(e.field)) setError(e.field as Path<T>, { type: 'server', message: e.message })
    else rest ??= e.message
  }
  return error.errors.length === 0 ? error.message : rest
}
