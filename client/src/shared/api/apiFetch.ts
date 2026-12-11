import { getToken, setToken } from './authToken'

/** Помилка конкретного поля з ProblemDetails сервера (spec §5). */
export interface FieldError {
  field: string
  code: string
  message: string
}

/** Тіло помилки `application/problem+json`, яке повертає сервер. */
export interface ProblemDetails {
  type?: string
  title?: string
  status?: number
  traceId?: string
  errors?: FieldError[]
}

/**
 * Помилка виклику API. Містить статус, тип проблеми й помилки полів —
 * їх форми показують поруч з полями (NFR-07).
 */
export class ApiError extends Error {
  readonly status: number
  readonly type: string
  readonly errors: FieldError[]
  readonly traceId?: string

  constructor(status: number, problem: ProblemDetails) {
    super(problem.title ?? 'Не вдалося виконати запит')
    this.name = 'ApiError'
    this.status = status
    this.type = problem.type ?? 'error'
    this.errors = problem.errors ?? []
    this.traceId = problem.traceId
  }
}

/** Базовий префікс API; у dev Vite проксіює його на сервер, у Docker — nginx. */
export const API_BASE = '/api'

type JsonBody = Record<string, unknown> | unknown[]

/** Параметри запиту: як у `fetch`, але `body` можна передати обʼєктом — його буде серіалізовано в JSON. */
export interface ApiFetchOptions extends Omit<RequestInit, 'body'> {
  body?: JsonBody | FormData
  /** `blob` — для завантаження файлів (напр. CSV), за замовчуванням — JSON. */
  responseType?: 'json' | 'blob'
}

/**
 * Єдина точка HTTP-викликів клієнта; додає `Authorization: Bearer`, якщо користувач увійшов. Використовується лише в TanStack Query хуках
 * (`features/<область>/api/`), а не напряму в компонентах.
 * @throws {ApiError} якщо сервер повернув статус ≥ 400
 */
export async function apiFetch<T>(path: string, options: ApiFetchOptions = {}): Promise<T> {
  const { body, headers, responseType = 'json', ...rest } = options
  const isForm = body instanceof FormData
  const token = getToken()

  const response = await fetch(`${API_BASE}${path}`, {
    ...rest,
    headers: {
      Accept: 'application/json',
      ...(body && !isForm ? { 'Content-Type': 'application/json' } : {}),
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...headers,
    },
    body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
  })

  if (!response.ok) {
    // Токен прострочений або відкликаний (вихід на іншому пристрої) — далі працюємо як гість.
    if (response.status === 401 && token) setToken(null)
    let problem: ProblemDetails = {}
    try {
      problem = (await response.json()) as ProblemDetails
    } catch {
      // Тіло не JSON (напр. 502 від проксі) — лишаємо типове повідомлення.
    }
    throw new ApiError(response.status, problem)
  }

  if (response.status === 204) {
    return undefined as T
  }

  return (responseType === 'blob' ? await response.blob() : await response.json()) as T
}
