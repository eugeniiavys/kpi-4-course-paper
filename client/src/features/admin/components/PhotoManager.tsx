import { useRef, useState } from 'react'
import { ArrowLeft, ArrowRight, ImagePlus, Trash2 } from 'lucide-react'
import { toast } from 'sonner'
import type { AdminPhoto } from '@/shared/api/types'
import { Button } from '@/shared/ui/button'
import { ConfirmDialog } from '@/shared/ui/ConfirmDialog'
import { useLocationPhotos } from '../api/useAdminLocations'
import { acceptablePhotos, PHOTO_TYPES } from '../lib/photos'

/**
 * Фото збереженої локації (A-09): завантаження (додається в кінець `photo_paths`), зміна порядку стрілками
 * (перше — головне) і видалення з підтвердженням.
 */
export function PhotoManager({ locationId, photos }: { locationId: string; photos: AdminPhoto[] }) {
  const { upload, remove, reorder } = useLocationPhotos(locationId)
  const input = useRef<HTMLInputElement>(null)
  const [uploading, setUploading] = useState(0)
  const [toDelete, setToDelete] = useState<number | null>(null)
  const busy = uploading > 0 || remove.isPending || reorder.isPending

  const onFiles = async (files: FileList | null) => {
    const list = acceptablePhotos(files)
    setUploading(list.length)
    for (const file of list) {
      try {
        await upload.mutateAsync(file)
      } catch (error) {
        toast.error(error instanceof Error ? error.message : 'Не вдалося завантажити фото')
      }
      setUploading((n) => n - 1)
    }
    if (input.current) input.current.value = ''
    if (list.length > 0) toast.success('Фото оновлено')
  }

  const move = (from: number, to: number) => {
    const paths = photos.map((p) => p.path)
    const [moved] = paths.splice(from, 1)
    paths.splice(to, 0, moved)
    reorder.mutate(paths, { onError: (error) => toast.error(error.message) })
  }

  return (
    <div className="flex flex-col gap-3">
      <ul className="grid grid-cols-2 gap-3 sm:grid-cols-3">
        {photos.map((photo, i) => (
          <li key={photo.path} className="relative overflow-hidden rounded-control bg-secondary">
            <img src={photo.url} alt={`Фото ${i + 1}`} className="aspect-[4/3] w-full object-cover" loading="lazy" />
            {i === 0 && <span className="absolute top-2 left-2 rounded-full bg-cta px-2.5 py-0.5 text-xs font-medium text-cta-foreground">Головне</span>}
            <div className="absolute inset-x-2 bottom-2 flex justify-between gap-1">
              <div className="flex gap-1">
                <Button type="button" size="icon" variant="secondary" className="size-8 rounded-full" aria-label="Перемістити ліворуч" disabled={busy || i === 0} onClick={() => move(i, i - 1)}>
                  <ArrowLeft />
                </Button>
                <Button type="button" size="icon" variant="secondary" className="size-8 rounded-full" aria-label="Перемістити праворуч" disabled={busy || i === photos.length - 1} onClick={() => move(i, i + 1)}>
                  <ArrowRight />
                </Button>
              </div>
              <Button type="button" size="icon" variant="secondary" className="size-8 rounded-full" aria-label={`Видалити фото ${i + 1}`} disabled={busy} onClick={() => setToDelete(i)}>
                <Trash2 />
              </Button>
            </div>
          </li>
        ))}
        <li>
          <button
            type="button"
            disabled={busy}
            onClick={() => input.current?.click()}
            className="flex aspect-[4/3] w-full flex-col items-center justify-center gap-1 rounded-control border-2 border-dashed border-primary/20 text-sm text-muted-foreground transition hover:bg-accent disabled:opacity-50"
          >
            <ImagePlus className="size-5" aria-hidden />
            {uploading > 0 ? `Завантаження… (${uploading})` : 'Додати фото'}
          </button>
        </li>
      </ul>
      <p className="text-xs text-muted-foreground">JPEG або PNG до 10 МБ. Перше фото показується в картках і таймлайні.</p>
      <input ref={input} type="file" accept={PHOTO_TYPES} multiple hidden aria-label="Файли фото" onChange={(e) => void onFiles(e.target.files)} />
      <ConfirmDialog
        open={toDelete !== null}
        title="Видалити фото?"
        description="Фото зникне з картки локації."
        confirmLabel="Видалити"
        busy={remove.isPending}
        onConfirm={() =>
          remove.mutate(toDelete!, {
            onSuccess: () => {
              setToDelete(null)
              toast.success('Фото видалено')
            },
            onError: (error) => toast.error(error.message),
          })
        }
        onClose={() => setToDelete(null)}
      />
    </div>
  )
}
