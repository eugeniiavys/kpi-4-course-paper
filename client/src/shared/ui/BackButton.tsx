import { useNavigate } from 'react-router'
import { ArrowLeft } from 'lucide-react'
import { Button } from './button'

/** Кнопка «Назад» в історії браузера; якщо історії немає (відкрито за посиланням) — на головну. */
export function BackButton() {
  const navigate = useNavigate()
  return (
    <Button
      variant="ghost"
      size="sm"
      className="self-start rounded-full"
      onClick={() => (window.history.length > 1 ? navigate(-1) : navigate('/'))}
    >
      <ArrowLeft /> Назад
    </Button>
  )
}
