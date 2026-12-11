import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { HeroRoutePreviewCard } from './HeroRoutePreviewCard'

describe('HeroRoutePreviewCard', () => {
  it('для скрінрідерів — одне зображення з підписом, плашки маршруту на місці', () => {
    const { container } = render(<HeroRoutePreviewCard />)

    expect(screen.getByRole('img', { name: /Андріївський узвіз/ })).toBeInTheDocument()
    expect(screen.getByText('Прогулянка Києвом')).toBeInTheDocument()
    expect(screen.getByText('12 хв')).toBeInTheDocument()
    expect(screen.getByText('5 місць · 7 годин')).toBeInTheDocument()
    expect(container.querySelector('path[stroke-dasharray="6 7"]')).not.toBeNull()
  })
})
