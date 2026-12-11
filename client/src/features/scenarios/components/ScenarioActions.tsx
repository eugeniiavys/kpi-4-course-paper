import { useState } from 'react'
import { useNavigate } from 'react-router'
import { Bookmark, ClipboardList, Map as MapIcon, Pencil, Share2, Trash2 } from 'lucide-react'
import { toast } from 'sonner'
import { rememberPendingSave } from '@/features/auth/pendingSave'
import { useAuthToken } from '@/shared/api/authToken'
import type { Scenario } from '@/shared/api/types'
import { copyText } from '@/shared/lib/clipboard'
import { Button } from '@/shared/ui/button'
import { ConfirmDialog } from '@/shared/ui/ConfirmDialog'
import { useDeleteScenario } from '../api/useDeleteScenario'
import { useSaveScenario } from '../api/useSaveScenario'
import { addressList } from '../lib/scenarioText'
import { PublishDialog } from './PublishDialog'
import { useOpenInMaps } from '../hooks/useOpenInMaps'

/**
 * Панель дій сценарію (UI-11): «Зберегти» для чужого/гостьового; для власного — «Редагувати», «Поділитись»,
 * «Відкрити в картах», копіювання адрес і видалення з підтвердженням.
 */
export function ScenarioActions({
  scenario,
  editing,
  onToggleEdit,
}: {
  scenario: Scenario
  editing: boolean
  onToggleEdit: () => void
}) {
  const token = useAuthToken()
  const navigate = useNavigate()
  const save = useSaveScenario()
  const remove = useDeleteScenario()
  const openInMaps = useOpenInMaps()
  const [sharing, setSharing] = useState(false)
  const [deleting, setDeleting] = useState(false)

  const onSave = () => {
    if (!token) {
      // G-15: після реєстрації/входу сценарій збережеться автоматично.
      rememberPendingSave(scenario.id)
      navigate(`/register?reason=save&next=${encodeURIComponent(`/scenarios/${scenario.id}`)}`)
      return
    }
    save.mutate(scenario.id, {
      onSuccess: () => toast.success('Сценарій збережено в «Мої сценарії»'),
      onError: () => toast.error('Не вдалося зберегти: гостьові сценарії зберігаються 24 години'),
    })
  }

  const copyAddresses = () => copyText(addressList(scenario), 'Адреси скопійовано')

  if (!scenario.isMine) {
    return (
      <div className="flex flex-wrap gap-2">
        <Button variant="cta" className="rounded-full" onClick={onSave} disabled={save.isPending}>
          <Bookmark /> Зберегти
        </Button>
        <Button variant="outline" className="rounded-full" onClick={copyAddresses}>
          <ClipboardList /> Копіювати адреси
        </Button>
      </div>
    )
  }

  return (
    <div className="flex flex-wrap gap-2">
      <Button variant={editing ? 'default' : 'outline'} className="rounded-full" onClick={onToggleEdit} aria-pressed={editing}>
        <Pencil /> {editing ? 'Готово' : 'Редагувати'}
      </Button>
      <Button variant="cta" className="rounded-full" onClick={() => setSharing(true)}>
        <Share2 /> {scenario.publicSlug ? 'Опубліковано' : 'Поділитись'}
      </Button>
      <Button variant="outline" className="rounded-full" onClick={() => openInMaps(scenario.id)}>
        <MapIcon /> Відкрити в картах
      </Button>
      <Button variant="outline" className="rounded-full" onClick={copyAddresses}>
        <ClipboardList /> Копіювати адреси
      </Button>
      <Button variant="ghost" className="rounded-full text-destructive" onClick={() => setDeleting(true)}>
        <Trash2 /> Видалити
      </Button>

      <PublishDialog key={String(sharing)} scenario={scenario} open={sharing} onClose={() => setSharing(false)} />
      <ConfirmDialog
        open={deleting}
        title="Видалити сценарій?"
        description={`«${scenario.title}» буде видалено назавжди${scenario.publicSlug ? ', а публічне посилання перестане працювати' : ''}.`}
        confirmLabel="Видалити"
        busy={remove.isPending}
        onClose={() => setDeleting(false)}
        onConfirm={() =>
          remove.mutate(scenario.id, {
            onSuccess: () => {
              toast.success('Сценарій видалено')
              navigate('/me/scenarios', { replace: true })
            },
            onError: () => toast.error('Не вдалося видалити сценарій'),
          })
        }
      />
    </div>
  )
}
