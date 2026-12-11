import type { ReactNode } from 'react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render } from '@testing-library/react'
import { createMemoryRouter, RouterProvider, type RouteObject } from 'react-router'
import type { Meta } from '@/shared/api/types'
import meta from './fixtures/meta.json'

/** Рендер маршрутів у памʼяті з TanStack Query; `/meta` вже в кеші, щоб тести не ходили в мережу. */
export function renderWithProviders(routes: RouteObject[], path: string, seed?: (client: QueryClient) => void) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
  client.setQueryData(['meta'], meta as unknown as Meta)
  seed?.(client)
  const router = createMemoryRouter(routes, { initialEntries: [path] })
  const wrap = (node: ReactNode) => <QueryClientProvider client={client}>{node}</QueryClientProvider>
  return { client, router, ...render(wrap(<RouterProvider router={router} />)) }
}
