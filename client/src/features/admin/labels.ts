import type { EventStatus, LocationStatus, ModerationReason, SourceRun } from '@/shared/api/types'

/** Підписи причин потрапляння в чергу модерації (S-06). */
export const REASON_LABELS: Record<ModerationReason, string> = {
  LowConfidence: 'Низька впевненість',
  NoVenueMatch: 'Майданчик не знайдено',
  PossibleDuplicate: 'Можливий дублікат',
  MissingDate: 'Немає дати',
}

/** Підписи станів запуску джерела. */
export const RUN_STATUS_LABELS: Record<SourceRun['status'], string> = {
  Queued: 'У черзі',
  Running: 'Виконується',
  Succeeded: 'Успішно',
  Failed: 'Помилка',
}

/** Підписи типів джерел. */
export const SOURCE_KIND_LABELS: Record<string, string> = {
  Osm: 'OpenStreetMap',
  Telegram: 'Telegram-канал',
  TicketSite: 'Квитковий сервіс',
}

/** Підписи статусів локації (spec §4.4d). */
export const LOCATION_STATUS_LABELS: Record<LocationStatus, string> = {
  Pending: 'На перевірці',
  Published: 'Опубліковано',
  Rejected: 'Відхилено',
}

/** Підписи статусів події. */
export const EVENT_STATUS_LABELS: Record<EventStatus, string> = {
  Published: 'Опубліковано',
  Hidden: 'Приховано',
  Cancelled: 'Скасовано',
}

/** Рівні ціни: 0 — безкоштовно, 3 — дорого. */
export const PRICE_LEVEL_LABELS = ['Безкоштовно', '₴', '₴₴', '₴₴₴'] as const
