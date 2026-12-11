import { useNavigate, useSearchParams } from 'react-router'
import { toast } from 'sonner'
import { useSaveScenario } from '@/features/scenarios/api/useSaveScenario'
import { takePendingSave } from './pendingSave'

/** Безпечна адреса повернення: лише внутрішні шляхи, а не `//evil.com`. */
export function safeNext(next: string | null) {
  return next && next.startsWith('/') && !next.startsWith('//') ? next : '/'
}

/**
 * Що робити після успішного входу чи реєстрації: якщо гість хотів зберегти сценарій — зберегти його й відкрити
 * (G-15), інакше повернутися на сторінку з параметра `next`.
 */
export function useAfterAuth() {
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const save = useSaveScenario()

  return async () => {
    const pending = takePendingSave()
    if (pending) {
      try {
        await save.mutateAsync(pending)
        toast.success('Сценарій збережено в «Мої сценарії»')
        navigate(`/scenarios/${pending}`, { replace: true })
        return
      } catch {
        toast.error('Не вдалося зберегти сценарій: можливо, він уже застарів (гостьові зберігаються 24 год)')
      }
    }
    navigate(safeNext(params.get('next')), { replace: true })
  }
}
