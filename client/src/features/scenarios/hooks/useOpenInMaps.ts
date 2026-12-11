import { useNavigate } from 'react-router'
import { toast } from 'sonner'
import { useAuthToken } from '@/shared/api/authToken'
import { useExportGoogleMaps } from '../api/useExportGoogleMaps'

/**
 * Відкриває маршрут у Google Maps (U-13). Вкладку відкриваємо одразу за кліком, а адресу підставляємо після
 * відповіді сервера — інакше Safari блокує вікно як спливне. Гостя переводить на вхід (NFR-04).
 */
export function useOpenInMaps() {
  const token = useAuthToken()
  const navigate = useNavigate()
  const exportUrl = useExportGoogleMaps()

  return (scenarioId: string, returnTo = window.location.pathname) => {
    if (!token) {
      toast.info('Експорт маршруту доступний після входу')
      navigate(`/login?next=${encodeURIComponent(returnTo)}`)
      return
    }
    const tab = window.open('', '_blank')
    exportUrl.mutate(scenarioId, {
      onSuccess: (url) => {
        if (tab) {
          tab.opener = null
          tab.location.href = url
        } else {
          window.location.assign(url)
        }
      },
      onError: () => {
        tab?.close()
        toast.error('Не вдалося побудувати посилання на маршрут')
      },
    })
  }
}
