import { useMutation } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'

/** URL маршруту в Google Maps з усіма точками як проміжними (U-13); лише для зареєстрованих. */
export function useExportGoogleMaps() {
  return useMutation({
    mutationFn: (id: string) => apiFetch<{ url: string }>(`/scenarios/${id}/export/google-maps`).then((r) => r.url),
  })
}
