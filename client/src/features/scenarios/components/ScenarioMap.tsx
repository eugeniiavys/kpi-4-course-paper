import { useEffect } from 'react'
import { Marker, Polyline, Tooltip, useMap } from 'react-leaflet'
import { latLngBounds, type LatLngTuple } from 'leaflet'
import type { Scenario } from '@/shared/api/types'
import { BaseMap } from '@/shared/map/BaseMap'
import { numberedIcon, startIcon } from '@/shared/map/markers'

/**
 * Карта маршруту сценарію (UI-10): старт, номеровані точки кольору акценту й піша лінія.
 * Координати з API — [lng, lat] (GeoJSON), Leaflet чекає [lat, lng].
 */
export default function ScenarioMap({
  scenario,
  activePosition,
  className,
}: {
  scenario: Scenario
  activePosition?: number | null
  className?: string
}) {
  const line: LatLngTuple[] = scenario.route.map(([lng, lat]) => [lat, lng])
  const points: LatLngTuple[] = scenario.points.map((p) => [p.place.point.lat, p.place.point.lng])
  const start: LatLngTuple = [scenario.start.lat, scenario.start.lng]
  const bounds: LatLngTuple[] = [start, ...points, ...line]

  return (
    <BaseMap bounds={bounds} className={className}>
      <FitRoute bounds={bounds} />
      <Polyline
        positions={line.length > 1 ? line : [start, ...points]}
        pathOptions={{ className: 'route-line', weight: 4, opacity: 0.85, dashArray: scenario.routingIsApproximate ? '6 8' : undefined }}
      />
      <Marker position={start} icon={startIcon}>
        <Tooltip>Старт</Tooltip>
      </Marker>
      {scenario.points.map((p, i) => (
        <Marker key={p.id} position={points[i]} icon={numberedIcon(i + 1, activePosition === p.position)}>
          <Tooltip>{p.place.name}</Tooltip>
        </Marker>
      ))}
    </BaseMap>
  )
}

/**
 * Підганяє карту під маршрут після монтування, при зміні точок і при зміні розміру контейнера:
 * `bounds` у MapContainer застосовується лише раз під час створення, коли на мобільному розмір ще не остаточний.
 */
function FitRoute({ bounds }: { bounds: LatLngTuple[] }) {
  const map = useMap()
  const key = JSON.stringify(bounds)

  useEffect(() => {
    const fit = () => {
      map.invalidateSize()
      map.fitBounds(latLngBounds(bounds), { padding: [32, 32] })
    }
    fit()
    if (typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(fit)
    observer.observe(map.getContainer())
    return () => observer.disconnect()
    // bounds порівнюємо за значенням (key), щоб не перепідганяти на кожен рендер
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [map, key])

  return null
}
