import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type {
  AdminLocation,
  AdminLocationsPage,
  LocationFormRequest,
  LocationStatus,
  SuggestTagsResponse,
} from '@/shared/api/types'

/** Параметри списку локацій в адмінці. */
export interface AdminLocationsFilter {
  status: LocationStatus | 'all'
  query: string
  page: number
}

/** Локації за статусом з пошуком і лічильниками (spec §4.4d). */
export function useAdminLocations({ status, query, page }: AdminLocationsFilter) {
  const params = new URLSearchParams({ page: String(page) })
  if (status !== 'all') params.set('status', status)
  if (query) params.set('query', query)
  return useQuery({
    queryKey: ['admin', 'locations', status, query, page],
    queryFn: () => apiFetch<AdminLocationsPage>(`/admin/locations?${params}`),
    placeholderData: keepPreviousData,
  })
}

/** Повна картка локації для форми редагування (A-09). */
export function useAdminLocation(id: string | undefined) {
  return useQuery({
    queryKey: ['admin', 'location', id],
    queryFn: () => apiFetch<AdminLocation>(`/admin/locations/${id}`),
    enabled: !!id,
  })
}

/** Після змін локації оновлюємо адмінські списки й публічну картку. */
function useInvalidateLocations() {
  const queryClient = useQueryClient()
  return (updated?: AdminLocation) => {
    if (updated) queryClient.setQueryData(['admin', 'location', updated.id], updated)
    void queryClient.invalidateQueries({ queryKey: ['admin', 'locations'] })
    void queryClient.invalidateQueries({ queryKey: ['location'] })
  }
}

/** Створення (без id) або редагування картки локації (A-09, A-10). */
export function useSaveLocation(id: string | undefined) {
  const invalidate = useInvalidateLocations()
  return useMutation({
    mutationFn: (body: LocationFormRequest) =>
      apiFetch<AdminLocation>(id ? `/admin/locations/${id}` : '/admin/locations', { method: id ? 'PUT' : 'POST', body: { ...body } }),
    onSuccess: invalidate,
  })
}

/** Ручна зміна статусу однієї локації. */
export function useSetLocationStatus() {
  const invalidate = useInvalidateLocations()
  return useMutation({
    mutationFn: ({ id, status }: { id: string; status: LocationStatus }) =>
      apiFetch<void>(`/admin/locations/${id}/status`, { method: 'PUT', body: { status } }),
    onSuccess: () => invalidate(),
  })
}

/** Масова дія «Опублікувати вибрані». */
export function usePublishLocations() {
  const invalidate = useInvalidateLocations()
  return useMutation({
    mutationFn: (ids: string[]) => apiFetch<{ published: number }>('/admin/locations/publish', { method: 'POST', body: { ids } }),
    onSuccess: () => invalidate(),
  })
}

/** Кнопка «Запропонувати»: теги атмосфери від Haiku за полями форми. */
export function useSuggestTags() {
  return useMutation({
    mutationFn: (body: { name: string; categoryCode: string; description: string | null; openingHours: string | null }) =>
      apiFetch<SuggestTagsResponse>('/admin/locations/suggest-tags', { method: 'POST', body }),
  })
}

function uploadPhoto(id: string, file: File) {
  const form = new FormData()
  form.append('file', file)
  return apiFetch<AdminLocation>(`/admin/locations/${id}/photos`, { method: 'POST', body: form })
}

/** Завантаження фото в локацію, id якої відомий лише в момент виклику (щойно створене місце). */
export function useUploadPhoto() {
  const invalidate = useInvalidateLocations()
  return useMutation({ mutationFn: ({ id, file }: { id: string; file: File }) => uploadPhoto(id, file), onSuccess: invalidate })
}

/** Фото локації: завантаження (в кінець), видалення за індексом і новий порядок. */
export function useLocationPhotos(id: string) {
  const invalidate = useInvalidateLocations()
  return {
    upload: useMutation({ mutationFn: (file: File) => uploadPhoto(id, file), onSuccess: invalidate }),
    remove: useMutation({
      mutationFn: (index: number) => apiFetch<AdminLocation>(`/admin/locations/${id}/photos/${index}`, { method: 'DELETE' }),
      onSuccess: invalidate,
    }),
    reorder: useMutation({
      mutationFn: (paths: string[]) => apiFetch<AdminLocation>(`/admin/locations/${id}/photos/order`, { method: 'PUT', body: { paths } }),
      onSuccess: invalidate,
    }),
  }
}
