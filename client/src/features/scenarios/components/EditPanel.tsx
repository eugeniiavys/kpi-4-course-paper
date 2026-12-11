import { useState } from 'react'
import { Check } from 'lucide-react'
import { toast } from 'sonner'
import type { Scenario } from '@/shared/api/types'
import { ApiError } from '@/shared/api/apiFetch'
import { fromKyivInput, toKyivInput } from '@/shared/lib/kyivTime'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/FormField'
import { Input } from '@/shared/ui/input'
import { useUpdateScenario } from '../api/useUpdateScenario'

/**
 * Перейменування й зміна часу старту (U-11). Кожна зміна зберігається одразу окремою кнопкою, тож незбережених
 * змін не буває; після зміни старту сервер перераховує часову лінію.
 */
export function EditPanel({ scenario }: { scenario: Scenario }) {
  const update = useUpdateScenario(scenario.id)
  const [title, setTitle] = useState(scenario.title)
  const [startAt, setStartAt] = useState(toKyivInput(scenario.startAt))
  const [errors, setErrors] = useState<{ title?: string; startAt?: string }>({})

  const submit = (body: { title?: string; startAt?: string }, done: string) =>
    update.mutate(body, {
      onSuccess: () => {
        setErrors({})
        toast.success(done)
      },
      onError: (e) => {
        const fields = e instanceof ApiError ? e.errors : []
        setErrors(Object.fromEntries(fields.map((f) => [f.field, f.message])))
        if (fields.length === 0) toast.error('Не вдалося зберегти зміни')
      },
    })

  return (
    <div className="grid gap-4 rounded-card border border-border bg-card p-4 shadow-soft sm:grid-cols-2">
      <form
        className="flex flex-col gap-2"
        onSubmit={(e) => {
          e.preventDefault()
          if (!title.trim()) return setErrors({ title: 'Назва не може бути порожньою' })
          submit({ title }, 'Назву змінено')
        }}
      >
        <FormField id="scenario-title" label="Назва" error={errors.title}>
          <div className="flex gap-2">
            <Input id="scenario-title" value={title} maxLength={200} onChange={(e) => setTitle(e.target.value)} aria-invalid={!!errors.title} />
            <Button type="submit" size="icon" variant="outline" aria-label="Зберегти назву" disabled={update.isPending || title === scenario.title}>
              <Check />
            </Button>
          </div>
        </FormField>
      </form>
      <form
        className="flex flex-col gap-2"
        onSubmit={(e) => {
          e.preventDefault()
          if (startAt) submit({ startAt: fromKyivInput(startAt) }, 'Час старту змінено — розклад перераховано')
        }}
      >
        <FormField id="scenario-start" label="Початок (за Києвом)" error={errors.startAt}>
          <div className="flex gap-2">
            <Input id="scenario-start" type="datetime-local" value={startAt} onChange={(e) => setStartAt(e.target.value)} aria-invalid={!!errors.startAt} />
            <Button type="submit" size="icon" variant="outline" aria-label="Зберегти час старту"
              disabled={update.isPending || !startAt || startAt === toKyivInput(scenario.startAt)}>
              <Check />
            </Button>
          </div>
        </FormField>
      </form>
    </div>
  )
}
