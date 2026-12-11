import { useState } from 'react'
import { Copy, Globe } from 'lucide-react'
import { toast } from 'sonner'
import type { Scenario } from '@/shared/api/types'
import { copyText } from '@/shared/lib/clipboard'
import { Button } from '@/shared/ui/button'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from '@/shared/ui/dialog'
import { Input } from '@/shared/ui/input'
import { usePublishScenario, useUnpublishScenario } from '../api/usePublishScenario'
import { publicUrl } from '../lib/scenarioText'

/**
 * «Поділитись» (U-12, U-14): публічне посилання `/p/:slug`, прапорець «показати в каталозі», копіювання посилання
 * й зняття з публікації.
 */
export function PublishDialog({ scenario, open, onClose }: { scenario: Scenario; open: boolean; onClose: () => void }) {
  const publish = usePublishScenario(scenario.id)
  const unpublish = useUnpublishScenario(scenario.id)
  const [inCatalog, setInCatalog] = useState(scenario.isInCatalog)
  const busy = publish.isPending || unpublish.isPending
  const slug = scenario.publicSlug

  const onPublish = (catalog: boolean) =>
    publish.mutate(catalog, {
      onSuccess: (r) => toast.success(r.inCatalog ? 'Сценарій опубліковано й показано в каталозі' : 'Посилання створено'),
      onError: () => toast.error('Не вдалося опублікувати сценарій'),
    })

  return (
    <Dialog open={open} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="max-w-lg">
        <DialogTitle className="pr-10 text-2xl">Поділитись сценарієм</DialogTitle>
        <DialogDescription className="mt-1 text-muted-foreground">
          За посиланням сценарій відкриється без реєстрації. Редагувати його зможете лише ви.
        </DialogDescription>

        <label className="mt-5 flex cursor-pointer items-start gap-3 rounded-card border border-border p-4">
          <input
            type="checkbox"
            className="mt-1 size-4 accent-[var(--ink)]"
            checked={inCatalog}
            disabled={busy}
            onChange={(e) => {
              setInCatalog(e.target.checked)
              if (slug) onPublish(e.target.checked)
            }}
          />
          <span>
            <span className="font-medium">Показати в каталозі сценаріїв</span>
            <span className="block text-sm text-muted-foreground">Інші зможуть знайти його в «Опублікованих сценаріях» і скопіювати собі.</span>
          </span>
        </label>

        {slug ? (
          <div className="mt-5 flex flex-col gap-3">
            <div className="flex gap-2">
              <Input readOnly value={publicUrl(slug)} aria-label="Публічне посилання" onFocus={(e) => e.target.select()} />
              <Button variant="cta" className="rounded-full" onClick={() => copyText(publicUrl(slug), 'Посилання скопійовано')}>
                <Copy /> Копіювати
              </Button>
            </div>
            <Button
              variant="ghost"
              className="self-start rounded-full text-destructive"
              disabled={busy}
              onClick={() =>
                unpublish.mutate(undefined, {
                  onSuccess: () => {
                    setInCatalog(false)
                    toast.success('Сценарій знято з публікації')
                  },
                  onError: () => toast.error('Не вдалося зняти з публікації'),
                })
              }
            >
              Зняти з публікації
            </Button>
          </div>
        ) : (
          <Button variant="cta" size="lg" className="mt-5 rounded-full" disabled={busy} onClick={() => onPublish(inCatalog)}>
            <Globe /> Створити публічне посилання
          </Button>
        )}
      </DialogContent>
    </Dialog>
  )
}
