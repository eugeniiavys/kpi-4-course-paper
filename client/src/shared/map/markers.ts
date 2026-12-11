import { divIcon } from 'leaflet'

/** Номерований маркер точки сценарію кольору акценту. */
export function numberedIcon(n: number, active = false) {
  return divIcon({
    className: '',
    html: `<span class="map-pin${active ? ' map-pin--active' : ''}">${n}</span>`,
    iconSize: [32, 32],
    iconAnchor: [16, 16],
  })
}

/** Маркер старту маршруту. */
export const startIcon = divIcon({
  className: '',
  html: '<span class="map-pin map-pin--start" aria-label="Старт"></span>',
  iconSize: [20, 20],
  iconAnchor: [10, 10],
})
