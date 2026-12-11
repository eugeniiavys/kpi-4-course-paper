import { Marker, useMapEvents } from 'react-leaflet'
import { BaseMap } from '@/shared/map/BaseMap'
import { numberedIcon } from '@/shared/map/markers'

function ClickHandler({ onPick }: { onPick: (lat: number, lng: number) => void }) {
  useMapEvents({ click: (e) => onPick(e.latlng.lat, e.latlng.lng) })
  return null
}

/** Карта вибору точки локації кліком (окремий чанк — Leaflet вантажиться лише у формі). Leaflet: [lat, lng]. */
export default function PickLocationMap({
  point,
  onPick,
}: {
  point: { lat: number; lng: number } | null
  onPick: (lat: number, lng: number) => void
}) {
  return (
    <BaseMap className="h-72 w-full md:h-80" center={point ? [point.lat, point.lng] : undefined} zoom={point ? 16 : 13}>
      <ClickHandler onPick={onPick} />
      {point && <Marker position={[point.lat, point.lng]} icon={numberedIcon(1, true)} />}
    </BaseMap>
  )
}
