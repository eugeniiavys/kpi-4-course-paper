import type { ReactNode } from 'react'
import { MapContainer, TileLayer } from 'react-leaflet'
import type { LatLngBoundsExpression, LatLngExpression } from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { cn } from '@/shared/lib/utils'
import { KYIV_BOUNDS, KYIV_CENTER } from './kyiv'

const MAX_BOUNDS: LatLngBoundsExpression = [
  [KYIV_BOUNDS.minLat - 0.05, KYIV_BOUNDS.minLng - 0.1],
  [KYIV_BOUNDS.maxLat + 0.05, KYIV_BOUNDS.maxLng + 0.1],
]

/**
 * Карта Leaflet зі стандартними тайлами OpenStreetMap (без ключа; приглушені стилем `.leaflet-tile-pane`) і обовʼязковою атрибуцією OpenStreetMap (NFR-25).
 * Вміст (маркери, лінії, обробники) передається дочірніми елементами.
 */
export function BaseMap({
  children,
  className,
  center = KYIV_CENTER,
  zoom = 13,
  bounds,
}: {
  children?: ReactNode
  className?: string
  center?: LatLngExpression
  zoom?: number
  bounds?: LatLngBoundsExpression
}) {
  return (
    <MapContainer
      center={center}
      zoom={zoom}
      bounds={bounds}
      boundsOptions={{ padding: [32, 32] }}
      maxBounds={MAX_BOUNDS}
      minZoom={10}
      scrollWheelZoom={false}
      className={cn('z-0 overflow-hidden rounded-block', className)}
    >
      <TileLayer
        attribution='&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
        url="https://tile.openstreetmap.org/{z}/{x}/{y}.png"
        maxZoom={19}
      />
      {children}
    </MapContainer>
  )
}
