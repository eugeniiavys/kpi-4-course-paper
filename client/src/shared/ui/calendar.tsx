import type * as React from 'react'
import { ChevronLeft, ChevronRight } from 'lucide-react'
import { DayPicker } from 'react-day-picker'
import { uk } from 'react-day-picker/locale'
import { cn } from '@/shared/lib/utils'
import { buttonVariants } from './button'

/** Календар (shadcn/ui на react-day-picker), українська локаль, тиждень з понеділка. */
function Calendar({ className, classNames, ...props }: React.ComponentProps<typeof DayPicker>) {
  return (
    <DayPicker
      locale={uk}
      weekStartsOn={1}
      showOutsideDays
      className={cn('p-1', className)}
      classNames={{
        months: 'relative flex flex-col',
        month: 'flex w-full flex-col gap-3',
        month_caption: 'flex h-10 items-center justify-center font-heading font-bold capitalize',
        nav: 'absolute inset-x-0 top-0 flex items-center justify-between',
        button_previous: cn(buttonVariants({ variant: 'ghost', size: 'icon' }), 'rounded-full disabled:opacity-30'),
        button_next: cn(buttonVariants({ variant: 'ghost', size: 'icon' }), 'rounded-full disabled:opacity-30'),
        month_grid: 'w-full border-collapse',
        weekdays: 'flex',
        weekday: 'flex-1 pb-1 text-xs font-medium text-muted-foreground uppercase',
        week: 'mt-1 flex w-full',
        day: 'flex flex-1 justify-center p-0',
        day_button:
          'grid size-10 place-items-center rounded-full text-sm tabular-nums transition-colors hover:bg-accent disabled:pointer-events-none',
        selected: '[&>button]:bg-primary [&>button]:text-primary-foreground [&>button]:hover:bg-primary',
        today: '[&>button]:font-bold [&>button]:text-cta',
        outside: 'text-muted-foreground/50',
        disabled: 'text-muted-foreground/40',
        ...classNames,
      }}
      components={{
        Chevron: ({ orientation }) =>
          orientation === 'left' ? <ChevronLeft className="size-4" /> : <ChevronRight className="size-4" />,
      }}
      {...props}
    />
  )
}

export { Calendar }
