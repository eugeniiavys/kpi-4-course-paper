import { lazy, Suspense, useState } from 'react'
import { useForm, useWatch } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { ImagePlus, Sparkles, X } from 'lucide-react'
import { toast } from 'sonner'
import { useMeta } from '@/features/meta/api/useMeta'
import type { AdminLocation, LocationFormRequest } from '@/shared/api/types'
import { isInKyiv } from '@/shared/map/kyiv'
import { applyServerErrors } from '@/shared/lib/serverErrors'
import { cn } from '@/shared/lib/utils'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/FormField'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'
import { useSuggestTags } from '../api/useAdminLocations'
import { PRICE_LEVEL_LABELS } from '../labels'
import { acceptablePhotos, PHOTO_TYPES } from '../lib/photos'

const PickLocationMap = lazy(() => import('./PickLocationMap'))

const optionalInt = (max: number, message: string) =>
  z.string().trim().regex(/^\d*$/, 'Ціле невід’ємне число').refine((v) => v === '' || Number(v) <= max, message)

// Лише підказки для форми — та сама валідація виконується на сервері.
const schema = z
  .object({
    name: z.string().trim().min(1, 'Вкажіть назву').max(300, 'Назва — до 300 символів'),
    description: z.string().max(4000, 'Опис — до 4000 символів'),
    categoryCode: z.string().min(1, 'Оберіть категорію'),
    address: z.string().max(300, 'Адреса — до 300 символів'),
    lat: z.number().nullable(),
    lng: z.number().nullable(),
    openingHours: z.string().max(500),
    priceLevel: z.string(),
    avgCheckUah: optionalInt(100_000, 'Середній чек — до 100 000 грн'),
    visitMinutes: optionalInt(600, 'Тривалість — до 600 хв').refine((v) => v === '' || Number(v) >= 10, 'Тривалість — від 10 хв'),
    tags: z.array(z.string()),
    isVenue: z.boolean(),
  })
  .refine((v) => v.lat !== null && v.lng !== null, { path: ['lat'], message: 'Клікніть на карті, де знаходиться місце' })
  .refine((v) => v.lat === null || v.lng === null || isInKyiv(v.lat, v.lng), { path: ['lat'], message: 'Точка має бути в межах Києва' })

type FormValues = z.infer<typeof schema>

const FIELDS = ['name', 'description', 'categoryCode', 'address', 'lat', 'openingHours', 'priceLevel', 'avgCheckUah', 'visitMinutes', 'tags'] as const

const HOURS_PRESETS = [
  { label: 'Цілодобово', value: '24/7' },
  { label: 'Щодня 09–21', value: 'Mo-Su 09:00-21:00' },
  { label: 'Пн–Пт 09–18', value: 'Mo-Fr 09:00-18:00' },
  { label: 'Вт–Нд 10–18', value: 'Tu-Su 10:00-18:00' },
] as const

const selectClass = 'h-11 w-full rounded-control border border-primary/20 bg-card px-3 text-base md:text-sm'

function toValues(location?: AdminLocation): FormValues {
  return {
    name: location?.name ?? '',
    description: location?.description ?? '',
    categoryCode: location?.categoryCode ?? '',
    address: location?.address ?? '',
    lat: location?.lat ?? null,
    lng: location?.lng ?? null,
    openingHours: location?.openingHours ?? '',
    priceLevel: location ? String(location.priceLevel) : '',
    avgCheckUah: location?.avgCheckUah?.toString() ?? '',
    visitMinutes: location ? String(location.visitMinutes) : '',
    tags: location?.tags ?? [],
    isVenue: location?.isVenue ?? false,
  }
}

function toRequest(v: FormValues): LocationFormRequest {
  const orNull = (s: string) => (s.trim() === '' ? null : s.trim())
  const intOrNull = (s: string) => (s.trim() === '' ? null : Number(s))
  return {
    name: v.name.trim(),
    description: orNull(v.description),
    categoryCode: v.categoryCode,
    address: orNull(v.address),
    lat: v.lat,
    lng: v.lng,
    openingHours: orNull(v.openingHours),
    priceLevel: intOrNull(v.priceLevel),
    avgCheckUah: intOrNull(v.avgCheckUah),
    visitMinutes: intOrNull(v.visitMinutes),
    tags: v.tags,
    isVenue: v.isVenue,
  }
}

/**
 * Форма картки локації (spec §4.4a, A-09, A-10): назва, опис, категорія, адреса, точка на карті, години роботи (формат OSM
 * із шаблонами), ціновий рівень і середній чек, тривалість візиту, теги атмосфери (вручну або «Запропонувати» через Haiku),
 * прапорець «майданчик для подій». Для нової локації можна одразу обрати фото — їх завантажить {@link onSubmit}.
 */
export function LocationForm({
  location,
  busy,
  onSubmit,
}: {
  location?: AdminLocation
  busy: boolean
  onSubmit: (body: LocationFormRequest, photos: File[], setServerErrors: (error: unknown) => void) => void
}) {
  const meta = useMeta()
  const suggest = useSuggestTags()
  const [photos, setPhotos] = useState<File[]>([])
  const form = useForm<FormValues>({ resolver: zodResolver(schema), defaultValues: toValues(location) })
  const { errors } = form.formState
  const [lat, lng, tags, categoryCode, priceLevel] = useWatch({ control: form.control, name: ['lat', 'lng', 'tags', 'categoryCode', 'priceLevel'] })
  const point = lat !== null && lng !== null ? { lat, lng } : null

  const setServerErrors = (error: unknown) => {
    const message = applyServerErrors(error, FIELDS, form.setError)
    if (message) toast.error(message)
  }

  const submit = form.handleSubmit((v) => onSubmit(toRequest(v), photos, setServerErrors))

  const toggleTag = (code: string) =>
    form.setValue('tags', tags.includes(code) ? tags.filter((t) => t !== code) : [...tags, code], { shouldDirty: true })

  const onSuggest = () => {
    const v = form.getValues()
    if (!v.name.trim() || !v.categoryCode) {
      toast.error('Спершу вкажіть назву й категорію')
      return
    }
    suggest.mutate(
      { name: v.name.trim(), categoryCode: v.categoryCode, description: v.description.trim() || null, openingHours: v.openingHours.trim() || null },
      {
        onSuccess: (r) => {
          form.setValue('tags', r.tags, { shouldDirty: true })
          toast.success(r.tags.length > 0 ? `Запропоновано тегів: ${r.tags.length}` : 'Модель не знайшла тегів, що явно підходять')
        },
        onError: (error) => toast.error(error.message),
      },
    )
  }

  if (meta.isPending) return <Skeleton className="h-96 rounded-card" />

  return (
    <form onSubmit={submit} className="flex flex-col gap-6" noValidate>
      <div className="grid gap-4 rounded-card bg-card p-5 shadow-soft md:grid-cols-2">
        <FormField id="loc-name" label="Назва" error={errors.name?.message}>
          <Input id="loc-name" aria-invalid={!!errors.name} {...form.register('name')} />
        </FormField>
        <FormField id="loc-category" label="Категорія" error={errors.categoryCode?.message}>
          <select id="loc-category" className={selectClass} aria-invalid={!!errors.categoryCode} {...form.register('categoryCode')}>
            <option value="">Оберіть категорію</option>
            {meta.data?.categories.map((c) => (
              <option key={c.code} value={c.code}>
                {c.name}
              </option>
            ))}
          </select>
        </FormField>
        <div className="md:col-span-2">
          <FormField id="loc-description" label="Опис" error={errors.description?.message}>
            <textarea
              id="loc-description"
              rows={3}
              className="w-full rounded-control border border-primary/20 bg-card px-3 py-2 text-base outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50 md:text-sm"
              {...form.register('description')}
            />
          </FormField>
        </div>
        <div className="md:col-span-2">
          <FormField id="loc-address" label="Адреса" error={errors.address?.message}>
            <Input id="loc-address" placeholder="вул. Сагайдачного, 1" aria-invalid={!!errors.address} {...form.register('address')} />
          </FormField>
        </div>
      </div>

      <div className="flex flex-col gap-2 rounded-card bg-card p-5 shadow-soft">
        <h2 className="text-lg">Точка на карті</h2>
        <Suspense fallback={<Skeleton className="h-72 rounded-block md:h-80" />}>
          <PickLocationMap
            point={point}
            onPick={(la, ln) => {
              form.setValue('lat', Number(la.toFixed(6)))
              form.setValue('lng', Number(ln.toFixed(6)), { shouldValidate: form.formState.isSubmitted })
              form.clearErrors('lat')
            }}
          />
        </Suspense>
        <p className="text-sm text-muted-foreground">
          {point ? `Обрано: ${point.lat.toFixed(5)}, ${point.lng.toFixed(5)}. Район визначиться автоматично.` : 'Клікніть на карті, де знаходиться місце.'}
        </p>
        {errors.lat && (
          <p role="alert" className="text-sm text-destructive">
            {errors.lat.message}
          </p>
        )}
      </div>

      <div className="grid gap-4 rounded-card bg-card p-5 shadow-soft md:grid-cols-2">
        <div className="flex flex-col gap-2 md:col-span-2">
          <FormField id="loc-hours" label="Години роботи (формат OpenStreetMap)" error={errors.openingHours?.message}>
            <Input id="loc-hours" placeholder="Mo-Fr 09:00-18:00; Sa 10:00-16:00" aria-invalid={!!errors.openingHours} {...form.register('openingHours')} />
          </FormField>
          <div className="flex flex-wrap gap-2">
            {HOURS_PRESETS.map((p) => (
              <button
                key={p.value}
                type="button"
                className="rounded-full border border-border px-3 py-1 text-xs font-medium hover:bg-accent"
                onClick={() => form.setValue('openingHours', p.value, { shouldDirty: true })}
              >
                {p.label}
              </button>
            ))}
            <button type="button" className="rounded-full px-3 py-1 text-xs text-muted-foreground hover:bg-accent" onClick={() => form.setValue('openingHours', '')}>
              Невідомо
            </button>
          </div>
        </div>
        <fieldset className="flex flex-col gap-1.5 md:col-span-2">
          <legend className="mb-1.5 text-sm font-medium">Ціновий рівень</legend>
          <div className="flex flex-wrap gap-2">
            {[{ value: '', label: 'Типовий для категорії' }, ...PRICE_LEVEL_LABELS.map((label, i) => ({ value: String(i), label }))].map((o) => (
              <button
                key={o.value}
                type="button"
                aria-pressed={priceLevel === o.value}
                className={cn(
                  'rounded-full border border-border px-4 py-1.5 text-sm font-medium transition',
                  priceLevel === o.value ? 'bg-primary text-primary-foreground' : 'bg-card hover:bg-accent',
                )}
                onClick={() => form.setValue('priceLevel', o.value, { shouldDirty: true })}
              >
                {o.label}
              </button>
            ))}
          </div>
          {errors.priceLevel && <p className="text-sm text-destructive">{errors.priceLevel.message}</p>}
        </fieldset>
        <FormField id="loc-check" label="Середній чек, грн (необов'язково)" error={errors.avgCheckUah?.message}>
          <Input id="loc-check" inputMode="numeric" aria-invalid={!!errors.avgCheckUah} {...form.register('avgCheckUah')} />
        </FormField>
        <FormField id="loc-visit" label="Тривалість візиту, хв" error={errors.visitMinutes?.message}>
          <Input id="loc-visit" inputMode="numeric" placeholder="типова для категорії" aria-invalid={!!errors.visitMinutes} {...form.register('visitMinutes')} />
        </FormField>
      </div>

      <div className="flex flex-col gap-3 rounded-card bg-card p-5 shadow-soft">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="text-lg">Теги атмосфери</h2>
          <Button type="button" variant="outline" className="rounded-full" disabled={suggest.isPending || !categoryCode} onClick={onSuggest}>
            <Sparkles /> {suggest.isPending ? 'Думаю…' : 'Запропонувати'}
          </Button>
        </div>
        <div role="group" aria-label="Теги атмосфери" className="flex flex-wrap gap-2">
          {meta.data?.atmosphereTags.map((t) => (
            <button
              key={t.code}
              type="button"
              aria-pressed={tags.includes(t.code)}
              className={cn(
                'rounded-full border border-border px-4 py-1.5 text-sm font-medium transition',
                tags.includes(t.code) ? 'bg-primary text-primary-foreground' : 'bg-card hover:bg-accent',
              )}
              onClick={() => toggleTag(t.code)}
            >
              {t.name}
            </button>
          ))}
        </div>
        {errors.tags && <p className="text-sm text-destructive">{errors.tags.message}</p>}
        <label className="mt-2 flex items-center gap-2 text-sm">
          <input type="checkbox" className="size-4 accent-primary" {...form.register('isVenue')} />
          Майданчик для подій (потрапить у довідник майданчиків)
        </label>
      </div>

      {!location && (
        <div className="flex flex-col gap-3 rounded-card bg-card p-5 shadow-soft">
          <h2 className="text-lg">Фото</h2>
          <ul className="flex flex-wrap gap-2">
            {photos.map((f, i) => (
              <li key={`${f.name}-${i}`} className="flex items-center gap-1 rounded-full bg-secondary py-1 pr-1 pl-3 text-sm">
                {i === 0 && <span className="font-medium">Головне:</span>} {f.name}
                <button
                  type="button"
                  aria-label={`Прибрати «${f.name}»`}
                  className="grid size-6 place-items-center rounded-full hover:bg-card"
                  onClick={() => setPhotos((prev) => prev.filter((_, j) => j !== i))}
                >
                  <X className="size-3.5" />
                </button>
              </li>
            ))}
          </ul>
          <label className="inline-flex w-fit cursor-pointer items-center gap-2 rounded-full border border-border px-4 py-2 text-sm font-medium hover:bg-accent">
            <ImagePlus className="size-4" aria-hidden /> Обрати фото
            <input
              type="file"
              accept={PHOTO_TYPES}
              multiple
              hidden
              onChange={(e) => {
                const ok = acceptablePhotos(e.target.files)
                setPhotos((prev) => [...prev, ...ok])
                e.target.value = ''
              }}
            />
          </label>
          <p className="text-xs text-muted-foreground">JPEG або PNG до 10 МБ; завантажаться після збереження місця.</p>
        </div>
      )}

      <div className="flex justify-end">
        <Button type="submit" size="lg" className="rounded-full bg-cta text-cta-foreground hover:bg-cta/90" disabled={busy}>
          {busy ? 'Збереження…' : location ? 'Зберегти зміни' : 'Додати місце'}
        </Button>
      </div>
    </form>
  )
}
