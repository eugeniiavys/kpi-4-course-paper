import { Link } from 'react-router'
import { ArrowUpRight } from 'lucide-react'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/shared/ui/dialog'
import { LocationDetails } from './LocationDetails'

/**
 * Модалка «Детальніше» для точки сценарію: той самий перегляд, що й на `/locations/:id`,
 * щоб користувач не залишав згенерований сценарій. Посилання веде на окрему сторінку.
 */
export function LocationDetailsDialog({ id, name, onClose }: { id: string | null; name?: string; onClose: () => void }) {
  return (
    <Dialog open={id !== null} onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-w-2xl gap-4 overflow-y-auto p-4 sm:p-6">
        <DialogTitle className="sr-only">Детальніше{name ? `: ${name}` : ' про місце'}</DialogTitle>
        <DialogDescription className="sr-only">Фото, посилання й інформація про місце</DialogDescription>
        {id && (
          <>
            <LocationDetails id={id} heading="h2" />
            <Link to={`/locations/${id}`} className="flex items-center gap-1 self-start text-sm font-medium text-cta underline-offset-4 hover:underline">
              Відкрити на окремій сторінці <ArrowUpRight className="size-4" aria-hidden />
            </Link>
          </>
        )}
      </DialogContent>
    </Dialog>
  )
}
