import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it } from 'vitest'
import { routes } from '@/app/routes'

function renderAt(path: string) {
  const router = createMemoryRouter(routes, { initialEntries: [path] })
  render(
    <QueryClientProvider client={new QueryClient()}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  )
}

describe('AppLayout', () => {
  it('показує шапку з пунктами меню UI-01 і стартову сторінку', () => {
    renderAt('/')

    const nav = screen.getByRole('navigation', { name: 'Головне меню' })
    expect(nav).toHaveTextContent('Створити сценарій')
    expect(nav).toHaveTextContent('Каталог')
    expect(nav).toHaveTextContent('Опубліковані сценарії')
    expect(screen.getByRole('link', { name: 'Увійти' })).toHaveAttribute('href', '/login')
    expect(screen.getByRole('heading', { level: 1 })).toBeInTheDocument()
  })

  it('відкриває мобільне меню', async () => {
    renderAt('/')

    await userEvent.click(screen.getByRole('button', { name: 'Відкрити меню' }))

    expect(screen.getByRole('navigation', { name: 'Мобільне меню' })).toBeInTheDocument()
  })

  it('показує 404 для невідомого маршруту', () => {
    renderAt('/no-such-page')

    expect(screen.getByRole('heading', { name: 'Сторінку не знайдено' })).toBeInTheDocument()
  })
})
