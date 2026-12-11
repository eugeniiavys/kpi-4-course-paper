import { useState } from 'react'
import { useNavigate } from 'react-router'
import { AnimatePresence, motion } from 'motion/react'
import { ArrowLeft, ArrowRight, Sparkles } from 'lucide-react'
import { toast } from 'sonner'
import { useMeta } from '@/features/meta/api/useMeta'
import { ApiError } from '@/shared/api/apiFetch'
import { Button } from '@/shared/ui/button'
import { GradientBlobs } from '@/shared/ui/GradientBlobs'
import { Skeleton } from '@/shared/ui/skeleton'
import { useGenerateScenarios } from './api/useGenerateScenarios'
import { OptionCard } from './components/OptionCard'
import { SegmentedSwitch } from './components/SegmentedSwitch'
import { StartStep } from './components/StartStep'
import { StartTimePicker, type TimeView } from './components/StartTimePicker'
import { isStepAnswered, MAX_INTERESTS, STEPS, toRequest, type Answers } from './questionnaire'

const GRID = 'grid grid-cols-2 gap-4 sm:grid-cols-3'

/**
 * Анкета (UI-09): 6 кроків з прогрес-баром; вибір картки одразу веде на наступний крок.
 * Після останнього кроку генерує сценарії й відкриває сторінку результатів.
 */
export function PlanPage() {
  const meta = useMeta()
  const generate = useGenerateScenarios()
  const navigate = useNavigate()
  const [step, setStep] = useState(0)
  const [answers, setAnswers] = useState<Answers>({ wantEvent: 'Any', interests: [] })
  const [timeView, setTimeView] = useState<TimeView>('main')

  const patch = (p: Answers) => setAnswers((a) => ({ ...a, ...p }))
  const choose = (p: Answers) => {
    patch(p)
    // Інтереси (мультивибір) і крок 5 (перемикач події, час) — далі лише кнопкою.
    if (step !== 1 && step < 4) setStep(step + 1)
  }
  const toggleInterest = (value: NonNullable<Answers['interests']>[number]) => {
    const current = answers.interests ?? []
    if (current.includes(value)) {
      patch({ interests: current.filter((x) => x !== value) })
    } else if (current.length < MAX_INTERESTS) {
      patch({ interests: [...current, value] })
    } else {
      toast.info(`Можна обрати до ${MAX_INTERESTS} інтересів`)
    }
  }

  const submit = () => {
    const request = toRequest(answers)
    if (!request) {
      toast.error('Заповніть усі кроки анкети')
      return
    }
    generate.mutate(request, {
      onSuccess: (r) => {
        const params = new URLSearchParams({ ids: r.variants.map((v) => v.id).join(',') })
        if (r.notice) params.set('notice', r.notice)
        navigate(`/plan/results?${params}`)
      },
      onError: (e) =>
        toast.error(
          e instanceof ApiError && e.status === 429
            ? 'Забагато запитів — спробуйте за хвилину'
            : e instanceof ApiError && e.errors.length > 0
              ? e.errors[0].message
              : 'Не вдалося скласти сценарії. Спробуйте ще раз',
        ),
    })
  }

  if (meta.isPending) {
    return (
      <div className="mx-auto max-w-3xl px-4 py-16">
        <Skeleton className="mb-8 h-10 w-2/3" />
        <div className={GRID}>
          {Array.from({ length: 6 }, (_, i) => (
            <Skeleton key={i} className="h-32 rounded-card" />
          ))}
        </div>
      </div>
    )
  }

  if (meta.isError) {
    return <p className="px-4 py-24 text-center text-muted-foreground">Не вдалося завантажити анкету. Оновіть сторінку.</p>
  }

  const q = meta.data.questionnaire
  const last = step === STEPS.length - 1

  if (generate.isPending) {
    return (
      <section className="relative isolate mx-auto flex max-w-3xl flex-col items-center gap-6 px-4 py-24 text-center">
        <GradientBlobs />
        <Sparkles className="size-10 animate-pulse text-cta" aria-hidden />
        <h1 className="text-3xl">Складаємо три сценарії…</h1>
        <p className="text-muted-foreground">Підбираємо місця поруч і рахуємо піші переходи — це займе кілька секунд.</p>
        <div className="grid w-full gap-4 sm:grid-cols-3">
          {[0, 1, 2].map((i) => (
            <Skeleton key={i} className="h-48 rounded-card" />
          ))}
        </div>
      </section>
    )
  }

  return (
    <section className="relative isolate">
      <GradientBlobs className="opacity-60" />
      <div
        className="sticky top-16 z-10 h-1 bg-muted"
        role="progressbar"
        aria-valuemin={1}
        aria-valuemax={STEPS.length}
        aria-valuenow={step + 1}
        aria-label="Прогрес анкети"
      >
        <motion.div className="h-full bg-cta" animate={{ width: `${((step + 1) / STEPS.length) * 100}%` }} />
      </div>

      <div className="mx-auto flex max-w-3xl flex-col gap-8 px-4 py-12 sm:px-6 md:py-16">
        <p className="text-center text-xs font-semibold tracking-widest text-muted-foreground uppercase">
          Крок {step + 1} / {STEPS.length}
        </p>

        <AnimatePresence mode="wait">
          <motion.div
            key={step}
            initial={{ opacity: 0, x: 24 }}
            animate={{ opacity: 1, x: 0 }}
            exit={{ opacity: 0, x: -24 }}
            transition={{ duration: 0.2 }}
            className="flex flex-col gap-8"
          >
            <h1 className="text-center text-3xl md:text-4xl">
              {step === 4 && timeView !== 'main' ? 'Коли починаємо?' : STEPS[step].title}
            </h1>

            {step === 0 && (
              <div role="radiogroup" className={GRID + ' sm:grid-cols-4'}>
                {q.companies.map((o) => (
                  <OptionCard key={o.value} {...o} selected={answers.company === o.value} onSelect={() => choose({ company: o.value })} />
                ))}
              </div>
            )}
            {step === 1 && (
              <>
                <p className="-mt-4 text-center text-muted-foreground">Можна обрати до {MAX_INTERESTS} — кожен буде в сценарії</p>
                <div role="group" aria-label="Інтереси" className={GRID}>
                  {q.interests.map((o) => (
                    <OptionCard
                      key={o.value}
                      {...o}
                      multiple
                      selected={answers.interests?.includes(o.value) ?? false}
                      onSelect={() => toggleInterest(o.value)}
                    />
                  ))}
                </div>
              </>
            )}
            {step === 2 && (
              <div role="radiogroup" className={GRID + ' sm:grid-cols-4'}>
                {q.atmospheres.map((o) => (
                  <OptionCard key={o.value} {...o} selected={answers.atmosphere === o.value} onSelect={() => choose({ atmosphere: o.value })} />
                ))}
              </div>
            )}
            {step === 3 && (
              <div role="radiogroup" className={GRID}>
                {q.budgets.map((o) => (
                  <OptionCard
                    key={o.label}
                    {...o}
                    selected={answers.budgetPerPerson !== undefined && answers.budgetPerPerson === o.value}
                    onSelect={() => choose({ budgetPerPerson: o.value })}
                  />
                ))}
              </div>
            )}
            {step === 4 && timeView !== 'main' && (
              <StartTimePicker
                value={answers.startAt ?? null}
                onChange={(startAt) => patch({ startAt })}
                view={timeView}
                onViewChange={setTimeView}
              />
            )}
            {step === 4 && timeView === 'main' && (
              <>
                <div role="radiogroup" className={GRID + ' sm:grid-cols-4'}>
                  {q.durations.map((o) => (
                    <OptionCard
                      key={o.label}
                      {...o}
                      selected={answers.durationHours === o.value}
                      onSelect={() => patch({ durationHours: o.value ?? undefined })}
                    />
                  ))}
                </div>
                <SegmentedSwitch
                  label="Хочете потрапити на подію?"
                  options={q.wantEvents.map((o) => ({ value: o.value, label: o.label }))}
                  value={answers.wantEvent ?? 'Any'}
                  onChange={(wantEvent) => patch({ wantEvent })}
                />
                <StartTimePicker
                  value={answers.startAt ?? null}
                  onChange={(startAt) => patch({ startAt })}
                  view="main"
                  onViewChange={setTimeView}
                />
              </>
            )}
            {step === 5 && <StartStep answers={answers} districts={meta.data.districts} onChange={patch} />}
          </motion.div>
        </AnimatePresence>

        {(step !== 4 || timeView === 'main') && (
          <div className="flex items-center justify-between gap-3">
            <Button variant="ghost" className="rounded-full" disabled={step === 0} onClick={() => setStep(step - 1)}>
              <ArrowLeft /> Назад
            </Button>
            {last ? (
              <Button variant="cta" size="lg" className="rounded-full" disabled={!isStepAnswered(step, answers)} onClick={submit}>
                <Sparkles /> Скласти сценарії
              </Button>
            ) : (
              <Button className="rounded-full" disabled={!isStepAnswered(step, answers)} onClick={() => setStep(step + 1)}>
                Далі <ArrowRight />
              </Button>
            )}
          </div>
        )}
      </div>
    </section>
  )
}
