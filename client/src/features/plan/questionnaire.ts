import { z } from 'zod'
import type { GenerateRequest } from '@/shared/api/types'

/** Скільки інтересів можна обрати на кроці 2 (як `GenerateScenarios.MaxInterests` на сервері). */
export const MAX_INTERESTS = 3

/** Спосіб задати старт (крок 6 анкети). */
export type StartMode = 'geo' | 'map' | 'district'

const answersSchema = z
  .object({
    company: z.enum(['Solo', 'Couple', 'Friends', 'Family']),
    interests: z.array(z.enum(['History', 'Culture', 'Architecture', 'Food', 'Nature', 'Nightlife'])).min(1).max(MAX_INTERESTS),
    atmosphere: z.enum(['Romantic', 'Introvert', 'Instagrammable', 'HiddenGem']),
    // undefined — ще не обрано; null — картка «без обмежень».
    budgetPerPerson: z.number().int().min(0).max(20000).nullable(),
    durationHours: z.number().int().min(1).max(12),
    wantEvent: z.enum(['Yes', 'Any', 'No']),
    startAt: z.string().nullable(),
    startMode: z.enum(['geo', 'map', 'district']),
    point: z.object({ lat: z.number(), lng: z.number() }).nullable(),
    districtCode: z.string().nullable(),
  })
  .refine((a) => (a.startMode === 'district' ? !!a.districtCode : !!a.point), {
    path: ['start'],
    message: 'Оберіть, звідки починаємо',
  })

/** Відповіді анкети; поки крок не пройдено, значення відсутнє. */
export type Answers = Partial<z.input<typeof answersSchema>>

/** Кроки майстра: ключ відповіді й заголовок (UI-09). */
export const STEPS = [
  { key: 'company', title: 'З ким ви йдете?' },
  { key: 'interests', title: 'Що вас цікавить?' },
  { key: 'atmosphere', title: 'Який настрій прогулянки?' },
  { key: 'budgetPerPerson', title: 'Бюджет на людину' },
  { key: 'durationHours', title: 'Скільки маєте часу?' },
  { key: 'start', title: 'Звідки починаємо?' },
] as const

/** Чи має крок відповідь (на останньому кроці — коректний старт). */
export function isStepAnswered(step: number, a: Answers): boolean {
  const key = STEPS[step].key
  if (key === 'start') {
    return a.startMode === 'district' ? !!a.districtCode : !!a.point
  }
  if (key === 'interests') {
    return (a.interests?.length ?? 0) > 0
  }
  return a[key] !== undefined
}

/** Перевіряє відповіді (дублює серверну валідацію для підказок) і будує тіло `POST /scenarios/generate`. */
export function toRequest(a: Answers): GenerateRequest | null {
  const parsed = answersSchema.safeParse({ wantEvent: 'Any', startAt: null, point: null, districtCode: null, ...a })
  if (!parsed.success) {
    return null
  }
  const v = parsed.data
  return {
    company: v.company,
    interests: v.interests,
    atmosphere: v.atmosphere,
    budgetPerPerson: v.budgetPerPerson,
    durationHours: v.durationHours,
    wantEvent: v.wantEvent,
    startAt: v.startAt,
    start:
      v.startMode === 'district'
        ? { districtCode: v.districtCode, lat: null, lng: null }
        : { lat: v.point!.lat, lng: v.point!.lng, districtCode: null },
  }
}
