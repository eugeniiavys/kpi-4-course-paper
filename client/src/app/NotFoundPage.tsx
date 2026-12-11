import { Link } from 'react-router'
import { Button } from '@/shared/ui/button'

/** Сторінка 404 для невідомих маршрутів. */
export function NotFoundPage() {
  return (
    <section className="mx-auto flex max-w-[1200px] flex-col items-start gap-4 px-4 py-24 sm:px-6">
      <p className="text-xs font-semibold tracking-widest text-muted-foreground uppercase">Помилка 404</p>
      <h1 className="text-4xl">Сторінку не знайдено</h1>
      <p className="text-muted-foreground">Можливо, її ще не створено або посилання застаріло.</p>
      <Button asChild variant="cta" className="rounded-full">
        <Link to="/">На головну</Link>
      </Button>
    </section>
  )
}
