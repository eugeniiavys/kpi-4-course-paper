import { useState, type ReactNode } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { toast } from 'sonner'
import type { User } from '@/shared/api/types'
import { applyServerErrors } from '@/shared/lib/serverErrors'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/FormField'
import { Input } from '@/shared/ui/input'
import { Skeleton } from '@/shared/ui/skeleton'
import { useChangePassword, useProfile, useUpdateProfile } from './api/useProfile'
import { passwordSchema, profileSchema, type PasswordValues, type ProfileValues } from './schemas'

const PASSWORD_FIELDS = ['currentPassword', 'newPassword', 'confirmPassword'] as const

/**
 * Сторінка профілю (`/profile`, U-03 у звуженому обсязі): відображуване ім'я та зміна пароля.
 * На мобільному секції йдуть одна під одною, на широкому екрані — поруч.
 */
export function ProfilePage() {
  const profile = useProfile()

  return (
    <section className="mx-auto flex max-w-[1000px] flex-col gap-8 px-4 py-10 sm:px-6">
      <header className="flex flex-col gap-2">
        <h1 className="text-3xl md:text-4xl">Профіль</h1>
        <p className="text-muted-foreground">Ваші дані для входу й ім'я, яке бачать інші на опублікованих сценаріях.</p>
      </header>
      {profile.isPending ? (
        <div className="grid gap-6 lg:grid-cols-2">
          <Skeleton className="h-72 rounded-block" />
          <Skeleton className="h-72 rounded-block" />
        </div>
      ) : profile.isError ? (
        <p role="alert" className="text-destructive">
          Не вдалося завантажити профіль. Оновіть сторінку.
        </p>
      ) : (
        <div className="grid items-start gap-6 lg:grid-cols-2">
          <ProfileSection key={profile.data.displayName} user={profile.data} />
          <PasswordSection />
        </div>
      )}
    </section>
  )
}

function Panel({ title, description, children }: { title: string; description: string; children: ReactNode }) {
  return (
    <div className="flex min-w-0 flex-col gap-5 rounded-block bg-surface p-5 sm:p-6">
      <div className="flex flex-col gap-1">
        <h2 className="text-xl">{title}</h2>
        <p className="text-sm text-muted-foreground">{description}</p>
      </div>
      {children}
    </div>
  )
}

function ProfileSection({ user }: { user: User }) {
  const update = useUpdateProfile()
  const [formError, setFormError] = useState<string | null>(null)
  const form = useForm<ProfileValues>({ resolver: zodResolver(profileSchema), defaultValues: { displayName: user.displayName } })
  const error = form.formState.errors.displayName

  const onSubmit = form.handleSubmit(async (values) => {
    setFormError(null)
    try {
      await update.mutateAsync({ displayName: values.displayName })
      toast.success('Профіль збережено')
    } catch (e) {
      setFormError(applyServerErrors(e, ['displayName'], form.setError))
    }
  })

  return (
    <Panel title="Основні дані" description="Ім'я показується в шапці та як автор опублікованих сценаріїв.">
      <form noValidate onSubmit={onSubmit} className="flex flex-col gap-4">
        <FormField id="displayName" label="Відображуване ім'я" error={error?.message}>
          <Input id="displayName" autoComplete="nickname" maxLength={100} aria-invalid={!!error}
            aria-describedby={error ? 'displayName-error' : undefined} {...form.register('displayName')} />
        </FormField>
        <FormField id="email" label="Електронна пошта">
          <Input id="email" type="email" value={user.email} readOnly aria-readonly className="bg-muted text-muted-foreground" />
        </FormField>
        {formError && <p role="alert" className="text-sm text-destructive">{formError}</p>}
        <Button type="submit" variant="cta" className="self-start rounded-full" disabled={form.formState.isSubmitting}>
          {form.formState.isSubmitting ? 'Зберігаємо…' : 'Зберегти'}
        </Button>
      </form>
    </Panel>
  )
}

function PasswordSection() {
  const change = useChangePassword()
  const [formError, setFormError] = useState<string | null>(null)
  const [done, setDone] = useState(false)
  const form = useForm<PasswordValues>({
    resolver: zodResolver(passwordSchema),
    defaultValues: { currentPassword: '', newPassword: '', confirmPassword: '' },
  })
  const { errors } = form.formState

  const onSubmit = form.handleSubmit(async (values) => {
    setFormError(null)
    setDone(false)
    try {
      await change.mutateAsync(values)
      form.reset()
      setDone(true)
      toast.success('Пароль оновлено')
    } catch (e) {
      setFormError(applyServerErrors(e, PASSWORD_FIELDS, form.setError))
    }
  })

  const field = (name: (typeof PASSWORD_FIELDS)[number], label: string, autoComplete: string) => (
    <FormField id={name} label={label} error={errors[name]?.message}>
      <Input id={name} type="password" autoComplete={autoComplete} aria-invalid={!!errors[name]}
        aria-describedby={errors[name] ? `${name}-error` : undefined} {...form.register(name)} />
    </FormField>
  )

  return (
    <Panel title="Безпека" description="Після зміни пароля інші пристрої вийдуть з акаунта.">
      <form noValidate onSubmit={onSubmit} className="flex flex-col gap-4">
        {field('currentPassword', 'Чинний пароль', 'current-password')}
        {field('newPassword', 'Новий пароль', 'new-password')}
        <p className="-mt-2 text-xs text-muted-foreground">Щонайменше 8 символів, літера й цифра.</p>
        {field('confirmPassword', 'Підтвердження нового пароля', 'new-password')}
        {formError && <p role="alert" className="text-sm text-destructive">{formError}</p>}
        {done && <p role="status" className="text-sm text-success">Пароль оновлено.</p>}
        <Button type="submit" variant="cta" className="self-start rounded-full" disabled={form.formState.isSubmitting}>
          {form.formState.isSubmitting ? 'Оновлюємо…' : 'Оновити пароль'}
        </Button>
      </form>
    </Panel>
  )
}
