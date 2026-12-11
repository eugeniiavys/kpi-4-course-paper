import type { LatLngExpression } from 'leaflet'

/** Центр Києва (Leaflet: [lat, lng]). */
export const KYIV_CENTER: LatLngExpression = [50.4501, 30.5234]

/** Той самий прямокутник, що й серверна валідація (KyivGeo). */
export const KYIV_BOUNDS = { minLat: 50.21, maxLat: 50.59, minLng: 30.24, maxLng: 30.83 }

/** Чи потрапляє точка в прямокутник Києва. */
export function isInKyiv(lat: number, lng: number): boolean {
  return lat >= KYIV_BOUNDS.minLat && lat <= KYIV_BOUNDS.maxLat && lng >= KYIV_BOUNDS.minLng && lng <= KYIV_BOUNDS.maxLng
}
