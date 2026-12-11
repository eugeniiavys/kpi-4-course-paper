import type { ReactNode } from 'react'
import { GradientBlobs } from '@/shared/ui/GradientBlobs'

/** Каркас сторінок входу й реєстрації: картка по центру на тлі градієнтних плям. */
export function AuthCard({ title, subtitle, children }: { title: string; subtitle?: string; children: ReactNode }) {
  return (
    <section className="relative isolate">
      <GradientBlobs />
      <div className="mx-auto flex max-w-md flex-col px-4 py-16 md:py-24">
        <div className="flex flex-col gap-6 rounded-block border border-border bg-surface p-6 shadow-soft backdrop-blur-md sm:p-8">
          <header className="flex flex-col gap-2">
            <h1 className="text-3xl">{title}</h1>
            {subtitle && <p className="text-muted-foreground">{subtitle}</p>}
          </header>
          {children}
        </div>
      </div>
    </section>
  )
}
