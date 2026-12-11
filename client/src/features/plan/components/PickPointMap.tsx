import { Marker, useMapEvents } from 'react-leaflet'
import { BaseMap } from '@/shared/map/BaseMap'
import { startIcon } from '@/shared/map/markers'

function ClickHandler({ onPick }: { onPick: (lat: number, lng: number) => void }) {
  useMapEvents({ click: (e) => onPick(e.latlng.lat, e.latlng.lng) })
  return null
}

/** Карта вибору точки старту кліком (окремий чанк — Leaflet вантажиться лише за потреби). */
export default function PickPointMap({
  point,
  onPick,
}: {
  point: { lat: number; lng: number } | null
  onPick: (lat: number, lng: number) => void
}) {
  return (
    <div className="flex flex-col gap-2">
      <BaseMap className="h-80 w-full">
        <ClickHandler onPick={onPick} />
        {point && <Marker position={[point.lat, point.lng]} icon={startIcon} />}
      </BaseMap>
      <p className="text-center text-sm text-muted-foreground">
        {point ? 'Точку обрано — можна клікнути ще раз, щоб змінити' : 'Клікніть на карті, звідки починаєте'}
      </p>
    </div>
  )
}
