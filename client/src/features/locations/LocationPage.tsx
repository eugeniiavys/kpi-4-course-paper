import { useParams } from 'react-router'
import { Marker } from 'react-leaflet'
import { BaseMap } from '@/shared/map/BaseMap'
import { numberedIcon } from '@/shared/map/markers'
import { BackButton } from '@/shared/ui/BackButton'
import { LocationDetails } from './components/LocationDetails'

/** Сторінка локації `/locations/:id` (G-11): повний перегляд «Детальніше» і міні-карта з атрибуцією OSM. */
export function LocationPage() {
  const { id = '' } = useParams()
  return (
    <article className="mx-auto flex max-w-[900px] flex-col gap-6 px-4 py-10 sm:px-6">
      <BackButton />
      <LocationDetails
        id={id}
        aside={(l) => (
          <BaseMap center={[l.lat, l.lng]} zoom={16} className="h-72 w-full">
            <Marker position={[l.lat, l.lng]} icon={numberedIcon(1)} />
          </BaseMap>
        )}
      />
    </article>
  )
}
