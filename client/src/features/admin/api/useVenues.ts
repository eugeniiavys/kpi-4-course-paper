import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { VenueItem } from '@/shared/api/types'

/** Довідник майданчиків з альтернативними назвами (UI-15, A-26); пошук за назвою або аліасом. */
export function useVenues(query = '') {
  return useQuery({
    queryKey: ['admin', 'venues', query],
    queryFn: () => apiFetch<VenueItem[]>(`/admin/venues?query=${encodeURIComponent(query)}`),
    placeholderData: keepPreviousData,
  })
}

/** Мутації довідника: додати/видалити альтернативну назву, позначити локацію майданчиком чи прибрати з довідника. */
export function useVenueMutations() {
  const queryClient = useQueryClient()
  const onSuccess = () => void queryClient.invalidateQueries({ queryKey: ['admin', 'venues'] })
  return {
    addAlias: useMutation({
      mutationFn: ({ venueId, alias }: { venueId: string; alias: string }) =>
        apiFetch(`/admin/venues/${venueId}/aliases`, { method: 'POST', body: { alias } }),
      onSuccess,
    }),
    deleteAlias: useMutation({
      mutationFn: ({ venueId, aliasId }: { venueId: string; aliasId: string }) =>
        apiFetch<void>(`/admin/venues/${venueId}/aliases/${aliasId}`, { method: 'DELETE' }),
      onSuccess,
    }),
    mark: useMutation({
      mutationFn: (locationId: string) => apiFetch<void>('/admin/venues', { method: 'POST', body: { locationId } }),
      onSuccess,
    }),
    unmark: useMutation({
      mutationFn: (venueId: string) => apiFetch<void>(`/admin/venues/${venueId}`, { method: 'DELETE' }),
      onSuccess,
    }),
  }
}
