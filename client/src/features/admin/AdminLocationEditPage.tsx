import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ArrowLeft, ExternalLink } from 'lucide-react'
import { toast } from 'sonner'
import type { LocationStatus } from '@/shared/api/types'
import { Skeleton } from '@/shared/ui/skeleton'
import { useAdminLocation, useSaveLocation, useUploadPhoto } from './api/useAdminLocations'
import { AdminPageHeader } from './components/AdminPageHeader'
import { LocationForm } from './components/LocationForm'
import { PhotoManager } from './components/PhotoManager'
import { LOCATION_STATUS_LABELS } from './labels'

/**
 * Сторінка «Додати місце» (`/admin/locations/new`, A-10) і редагування (`/admin/locations/:id`, A-09).
 * Нове місце одразу опубліковане й бере участь у генерації; обрані фото завантажуються після створення.
 */
export function AdminLocationEditPage() {
  const { id } = useParams()
  const isNew = !id
  const location = useAdminLocation(id)
  const save = useSaveLocation(id)
  const navigate = useNavigate()
  const [uploading, setUploading] = useState(false)
  const uploadPhoto = useUploadPhoto()

  const title = isNew ? 'Нове місце' : (location.data?.name ?? 'Локація')

  return (
    <section>
      <Link to="/admin/locations" className="mb-4 inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
        <ArrowLeft className="size-4" aria-hidden /> Усі локації
      </Link>
      <AdminPageHeader
        title={title}
        description={
          isNew
            ? 'Місце з’явиться у сценаріях одразу після збереження; імпорт OSM його не змінює.'
            : location.data && `${LOCATION_STATUS_LABELS[location.data.status as LocationStatus]} · ${location.data.districtName} · ${location.data.source === 'Manual' ? 'додано вручну' : 'OpenStreetMap'}`
        }
        actions={
          location.data?.status === 'Published' && (
            <Link to={`/locations/${location.data.id}`} className="inline-flex items-center gap-1 text-sm font-medium text-cta hover:underline">
              Публічна картка <ExternalLink className="size-3.5" aria-hidden />
            </Link>
          )
        }
      />

      {!isNew && location.isPending && <Skeleton className="h-96 rounded-card" />}
      {!isNew && location.isError && <p className="text-muted-foreground">Локацію не знайдено.</p>}

      {!isNew && location.data && (
        <div className="mb-6 flex flex-col gap-3 rounded-card bg-card p-5 shadow-soft">
          <h2 className="text-lg">Фото</h2>
          <PhotoManager locationId={location.data.id} photos={location.data.photos} />
        </div>
      )}

      {(isNew || location.data) && (
        <LocationForm
          key={location.data?.id ?? 'new'}
          location={location.data}
          busy={save.isPending || uploading}
          onSubmit={(body, photos, setServerErrors) =>
            save.mutate(body, {
              onSuccess: async (saved) => {
                if (isNew && photos.length > 0) {
                  setUploading(true)
                  for (const file of photos) {
                    try {
                      await uploadPhoto.mutateAsync({ id: saved.id, file })
                    } catch {
                      toast.error(`Не вдалося завантажити «${file.name}» — додайте його на сторінці редагування`)
                    }
                  }
                  setUploading(false)
                }
                toast.success(isNew ? 'Місце додано' : 'Зміни збережено')
                if (isNew) navigate(`/admin/locations/${saved.id}`, { replace: true })
              },
              onError: setServerErrors,
            })
          }
        />
      )}
    </section>
  )
}
