import { fireEvent, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { PhotoCarousel } from './PhotoCarousel'

const photos = ['/uploads/a/1.jpg', '/uploads/a/2.jpg', '/uploads/a/3.jpg']
const shown = () => screen.getByRole('img').getAttribute('src')

describe('PhotoCarousel', () => {
  it('одне фото — без стрілок, крапок і лічильника', () => {
    render(<PhotoCarousel photos={[photos[0]]} alt="Золоті ворота" icon="landmark" />)

    expect(shown()).toBe(photos[0])
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
    expect(screen.queryByText(/\d \/ \d/)).not.toBeInTheDocument()
  })

  it('без фото — заглушка без керування', () => {
    render(<PhotoCarousel photos={[]} alt="Сквер" icon="trees" />)

    expect(screen.getByRole('img', { name: 'Сквер' })).toBeInTheDocument()
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
  })

  it('три фото — гортає вперед і назад по колу, оновлює лічильник і крапки', async () => {
    const user = userEvent.setup()
    render(<PhotoCarousel photos={photos} alt="Володимирська гірка" icon="mountain" />)

    expect(shown()).toBe(photos[0])
    expect(screen.getByText('1 / 3')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Наступне фото' }))
    expect(shown()).toBe(photos[1])
    expect(screen.getByText('2 / 3')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Фото 2' })).toHaveAttribute('aria-current', 'true')

    await user.click(screen.getByRole('button', { name: 'Попереднє фото' }))
    await user.click(screen.getByRole('button', { name: 'Попереднє фото' }))
    expect(shown()).toBe(photos[2])

    await user.click(screen.getByRole('button', { name: 'Наступне фото' }))
    expect(shown()).toBe(photos[0])

    await user.click(screen.getByRole('button', { name: 'Фото 3' }))
    expect(screen.getByText('3 / 3')).toBeInTheDocument()
  })

  it('перемикається клавішами ← / → і свайпом', () => {
    render(<PhotoCarousel photos={photos} alt="Гірка" icon="mountain" />)
    const region = screen.getByRole('region', { name: 'Фото: Гірка' })

    fireEvent.keyDown(region, { key: 'ArrowRight' })
    expect(shown()).toBe(photos[1])
    fireEvent.keyDown(region, { key: 'ArrowLeft' })
    fireEvent.keyDown(region, { key: 'ArrowLeft' })
    expect(shown()).toBe(photos[2])

    fireEvent.touchStart(region, { touches: [{ clientX: 200 }] })
    fireEvent.touchEnd(region, { changedTouches: [{ clientX: 100 }] })
    expect(shown()).toBe(photos[0])

    fireEvent.touchStart(region, { touches: [{ clientX: 100 }] })
    fireEvent.touchEnd(region, { changedTouches: [{ clientX: 110 }] })
    expect(shown()).toBe(photos[0])
  })
})
