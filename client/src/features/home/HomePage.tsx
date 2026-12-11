import { Link } from 'react-router'
import { motion } from 'motion/react'
import { CalendarHeart, Footprints, Sparkles } from 'lucide-react'
import { Button } from '@/shared/ui/button'
import { GradientBlobs } from '@/shared/ui/GradientBlobs'
import { HeroRoutePreviewCard } from './HeroRoutePreviewCard'

const FEATURES = [
  {
    icon: Sparkles,
    title: 'Анкета за хвилину',
    text: 'Компанія, інтереси, настрій, бюджет і час — шість простих кроків замість годин пошуку.',
  },
  {
    icon: Footprints,
    title: 'Три піші сценарії',
    text: 'Часова лінія й маршрут на карті: місця поруч одне з одним, переходи до 20 хвилин.',
  },
  {
    icon: CalendarHeart,
    title: 'Місця й події',
    text: 'Локації з OpenStreetMap і події з квиткових сервісів та Telegram-каналів Києва.',
  },
] as const

/**
 * Стартова сторінка (UI-01): призначення CityScript, можливості й заклик створити сценарій.
 */
export function HomePage() {
  return (
    <>
      <section className="relative isolate overflow-x-clip">
        <GradientBlobs />
        <div className="mx-auto grid max-w-[1200px] items-center gap-12 px-4 py-16 sm:px-6 md:py-24 lg:grid-cols-[minmax(0,1fr)_minmax(0,460px)] lg:gap-16">
          <motion.div
            initial={{ opacity: 0, y: 16 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.4 }}
            className="max-w-3xl"
          >
            <p className="mb-4 text-xs font-semibold tracking-widest text-muted-foreground uppercase">
              Дозвілля в Києві
            </p>
            <h1 className="text-4xl leading-[1.05] sm:text-5xl md:text-6xl">
              Готовий план прогулянки — за хвилину
            </h1>
            <p className="mt-6 max-w-2xl text-lg text-muted-foreground">
              Відповідайте на кілька запитань — і CityScript складе три піші сценарії з кавʼярнями, музеями, парками
              та подіями поруч, з часом і маршрутом на карті.
            </p>
            <div className="mt-8 flex flex-wrap gap-3">
              <Button asChild variant="cta" size="lg" className="rounded-full">
                <Link to="/plan">Створити сценарій</Link>
              </Button>
              <Button asChild variant="outline" size="lg" className="rounded-full">
                <Link to="/catalog">Переглянути каталог</Link>
              </Button>
            </div>
          </motion.div>
          <motion.div
            initial={{ opacity: 0, y: 16 }}
            animate={{ opacity: 1, y: 0 }}
            transition={{ duration: 0.5, delay: 0.1 }}
          >
            <HeroRoutePreviewCard />
          </motion.div>
        </div>
      </section>

      <section className="mx-auto max-w-[1200px] px-4 pb-16 sm:px-6 md:pb-24">
        <div className="grid gap-4 md:grid-cols-3 md:gap-6">
          {FEATURES.map(({ icon: Icon, title, text }) => (
            <article
              key={title}
              className="rounded-card border border-border bg-card p-6 shadow-soft transition hover:-translate-y-0.5 hover:shadow-soft-hover"
            >
              <span className="mb-4 grid size-11 place-items-center rounded-full bg-accent text-cta">
                <Icon className="size-5" aria-hidden />
              </span>
              <h2 className="text-xl">{title}</h2>
              <p className="mt-2 text-muted-foreground">{text}</p>
            </article>
          ))}
        </div>
      </section>
    </>
  )
}
