import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { Check, ExternalLink, X } from 'lucide-react'
import { toast } from 'sonner'
import type { ModerationItem, VenueItem } from '@/shared/api/types'
import { formatDate, formatTime } from '@/shared/lib/format'
import { fromKyivInput, toKyivInput } from '@/shared/lib/kyivTime'
import { applyServerErrors } from '@/shared/lib/serverErrors'
import { Button } from '@/shared/ui/button'
import { ConfirmDialog } from '@/shared/ui/ConfirmDialog'
import { FormField } from '@/shared/ui/FormField'
import { Input } from '@/shared/ui/input'
import { useApproveModeration, useRejectModeration } from '../api/useModeration'
import { REASON_LABELS } from '../labels'

// Лише підказки для форми — та сама валідація виконується на сервері.
const schema = z
  .object({
    title: z.string().trim().min(1, 'Вкажіть назву події').max(300, 'Назва — до 300 символів'),
    startsAt: z.string().min(1, 'Вкажіть час початку'),
    endsAt: z.string(),
    venueId: z.string(),
    priceMin: z.string().regex(/^\d*$/, 'Ціна — ціле число'),
  })
  .refine((v) => !v.endsAt || v.endsAt > v.startsAt, { path: ['endsAt'], message: 'Кінець має бути пізніше за початок' })

type FormValues = z.infer<typeof schema>

const FIELDS = ['title', 'startsAt', 'endsAt', 'venueId', 'priceMin'] as const

/**
 * Картка елемента черги модерації (A-20…A-24): що вилучено з поста, причина, посилання на першоджерело
 * й форма редагування перед схваленням. Вибір майданчика вчить довідник нової назви.
 */
export function ModerationCard({ item, venues }: { item: ModerationItem; venues: VenueItem[] }) {
  const e = item.extracted
  const approve = useApproveModeration()
  const reject = useRejectModeration()
  const [confirmReject, setConfirmReject] = useState(false)
  const [showText, setShowText] = useState(false)

  const form = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: {
      title: e.title,
      startsAt: toKyivInput(e.startsAtUtc),
      endsAt: e.endsAtUtc ? toKyivInput(e.endsAtUtc) : '',
      venueId: item.suggestedVenue?.id ?? '',
      priceMin: e.priceMinUah?.toString() ?? '',
    },
  })
  const { errors } = form.formState

  const onApprove = form.handleSubmit((v) =>
    approve.mutate(
      {
        id: item.id,
        body: {
          title: v.title,
          startsAt: fromKyivInput(v.startsAt),
          endsAt: v.endsAt ? fromKyivInput(v.endsAt) : null,
          venueId: v.venueId || null,
          priceMin: v.priceMin === '' ? null : Number(v.priceMin),
          interest: null,
        },
      },
      {
        onSuccess: () => toast.success('Подію опубліковано'),
        onError: (error) => {
          const message = applyServerErrors(error, FIELDS, form.setError)
          if (message) toast.error(message)
        },
      },
    ),
  )

  const onReject = () =>
    reject.mutate(item.id, {
      onSuccess: () => {
        setConfirmReject(false)
        toast.success('Подію відхилено')
      },
      onError: (error) => toast.error(error.message),
    })

  const busy = approve.isPending || reject.isPending
  const link = item.postUrl ?? e.sourceUrl

  return (
    <article className="grid gap-5 rounded-card bg-card p-5 shadow-soft md:grid-cols-[minmax(0,1fr)_minmax(0,1.2fr)]">
      <div className="flex min-w-0 flex-col gap-3">
        {e.imageUrl && <img src={e.imageUrl} alt="" className="aspect-video w-full rounded-control object-cover" loading="lazy" />}
        <div className="flex flex-wrap items-center gap-2 text-xs">
          <span className="rounded-full bg-secondary px-2.5 py-1 font-medium">{REASON_LABELS[item.reason]}</span>
          <span className="rounded-full border border-border px-2.5 py-1">впевненість {Math.round(e.confidence * 100)}%</span>
          <span className="text-muted-foreground">{item.sourceName}</span>
        </div>
        <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-sm">
          <dt className="text-muted-foreground">Місце з джерела</dt>
          <dd>{[e.venueName, e.address].filter(Boolean).join(', ') || 'не вказано'}</dd>
          <dt className="text-muted-foreground">Дата</dt>
          <dd>
            {formatDate(e.startsAtUtc)}, {formatTime(e.startsAtUtc)}
          </dd>
          {item.suggestedDuplicate && (
            <>
              <dt className="text-muted-foreground">Схожа подія</dt>
              <dd>
                {item.suggestedDuplicate.title}, {formatDate(item.suggestedDuplicate.startsAt)} {formatTime(item.suggestedDuplicate.startsAt)}
              </dd>
            </>
          )}
        </dl>
        {link && (
          <a href={link} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1 text-sm font-medium text-cta hover:underline">
            Першоджерело <ExternalLink className="size-3.5" aria-hidden />
          </a>
        )}
        {item.postText && (
          <div className="text-sm">
            <button type="button" className="text-muted-foreground underline-offset-4 hover:underline" onClick={() => setShowText((v) => !v)}>
              {showText ? 'Сховати текст поста' : 'Показати текст поста'}
            </button>
            {showText && <p className="mt-2 max-h-64 overflow-y-auto rounded-control bg-background p-3 whitespace-pre-line">{item.postText}</p>}
          </div>
        )}
      </div>

      <form onSubmit={onApprove} className="flex flex-col gap-3" noValidate>
        <FormField id={`title-${item.id}`} label="Назва" error={errors.title?.message}>
          <Input id={`title-${item.id}`} aria-invalid={!!errors.title} {...form.register('title')} />
        </FormField>
        <div className="grid gap-3 sm:grid-cols-2">
          <FormField id={`starts-${item.id}`} label="Початок (Київ)" error={errors.startsAt?.message}>
            <Input id={`starts-${item.id}`} type="datetime-local" aria-invalid={!!errors.startsAt} {...form.register('startsAt')} />
          </FormField>
          <FormField id={`ends-${item.id}`} label="Кінець (необов'язково)" error={errors.endsAt?.message}>
            <Input id={`ends-${item.id}`} type="datetime-local" aria-invalid={!!errors.endsAt} {...form.register('endsAt')} />
          </FormField>
        </div>
        <div className="grid gap-3 sm:grid-cols-[minmax(0,1fr)_8rem]">
          <FormField id={`venue-${item.id}`} label="Майданчик" error={errors.venueId?.message}>
            <select
              id={`venue-${item.id}`}
              className="h-11 w-full rounded-control border border-primary/20 bg-card px-3 text-base md:text-sm"
              {...form.register('venueId')}
            >
              <option value="">Без майданчика (не потрапить у сценарії)</option>
              {venues.map((v) => (
                <option key={v.id} value={v.id}>
                  {v.name}
                </option>
              ))}
            </select>
          </FormField>
          <FormField id={`price-${item.id}`} label="Ціна від, грн" error={errors.priceMin?.message}>
            <Input id={`price-${item.id}`} inputMode="numeric" aria-invalid={!!errors.priceMin} {...form.register('priceMin')} />
          </FormField>
        </div>
        <div className="mt-auto flex flex-wrap justify-end gap-2 pt-2">
          <Button type="button" variant="outline" className="rounded-full" disabled={busy} onClick={() => setConfirmReject(true)}>
            <X /> Відхилити
          </Button>
          <Button type="submit" variant="cta" className="rounded-full" disabled={busy}>
            <Check /> Схвалити
          </Button>
        </div>
      </form>

      <ConfirmDialog
        open={confirmReject}
        title="Відхилити подію?"
        description={`«${e.title}» не буде опубліковано.`}
        confirmLabel="Відхилити"
        busy={reject.isPending}
        onConfirm={onReject}
        onClose={() => setConfirmReject(false)}
      />
    </article>
  )
}
