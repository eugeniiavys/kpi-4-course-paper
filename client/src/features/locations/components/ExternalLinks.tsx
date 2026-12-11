import type { ReactNode } from 'react'
import { Camera, ExternalLink, Globe, MapPin } from 'lucide-react'
import { Button } from '@/shared/ui/button'
import { googleMapsUrl } from '../lib/googleMaps'

/**
 * Кнопки зовнішніх посилань локації: Instagram і сайт — лише якщо посилання є, Google Maps — завжди (за координатами).
 * Усі відкриваються в новій вкладці без передачі `window.opener`.
 */
export function ExternalLinks({
  websiteUrl,
  instagramUrl,
  lat,
  lng,
}: {
  websiteUrl?: string | null
  instagramUrl?: string | null
  lat: number
  lng: number
}) {
  const links: { href: string; label: string; icon: ReactNode }[] = []
  if (instagramUrl) links.push({ href: instagramUrl, label: 'Instagram', icon: <Camera /> })
  if (websiteUrl) links.push({ href: websiteUrl, label: 'Сайт', icon: <Globe /> })
  links.push({ href: googleMapsUrl(lat, lng), label: 'Google Maps', icon: <MapPin /> })

  return (
    <ul className="flex flex-wrap gap-2" aria-label="Зовнішні посилання">
      {links.map((l) => (
        <li key={l.label}>
          <Button asChild variant="outline" size="sm" className="rounded-full">
            <a href={l.href} target="_blank" rel="noopener noreferrer">
              {l.icon} {l.label} <ExternalLink className="opacity-50" />
            </a>
          </Button>
        </li>
      ))}
    </ul>
  )
}
