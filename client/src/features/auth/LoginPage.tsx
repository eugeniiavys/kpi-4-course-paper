import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Link, useSearchParams } from 'react-router'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/FormField'
import { Input } from '@/shared/ui/input'
import { applyServerErrors } from '@/shared/lib/serverErrors'
import { useLogin } from './api/useAuthMutations'
import { AuthCard } from './components/AuthCard'
import { loginSchema, type LoginValues } from './schemas'
import { useAfterAuth } from './useAfterAuth'

/** Форма входу (UI-02): email, пароль, помилки поруч із полями; після входу — повернення або збереження сценарію. */
export function LoginPage() {
  const [params] = useSearchParams()
  const login = useLogin()
  const afterAuth = useAfterAuth()
  const [formError, setFormError] = useState<string | null>(null)
  const form = useForm<LoginValues>({ resolver: zodResolver(loginSchema), defaultValues: { email: '', password: '' } })
  const { errors } = form.formState

  const onSubmit = form.handleSubmit(async (values) => {
    setFormError(null)
    try {
      await login.mutateAsync(values)
      await afterAuth()
    } catch (e) {
      setFormError(applyServerErrors(e, ['email', 'password'], form.setError))
    }
  })

  return (
    <AuthCard title="Вхід" subtitle="Щоб зберігати, редагувати й публікувати сценарії.">
      <form noValidate onSubmit={onSubmit} className="flex flex-col gap-4">
        <FormField id="email" label="Email" error={errors.email?.message}>
          <Input id="email" type="email" autoComplete="email" aria-invalid={!!errors.email}
            aria-describedby={errors.email ? 'email-error' : undefined} {...form.register('email')} />
        </FormField>
        <FormField id="password" label="Пароль" error={errors.password?.message}>
          <Input id="password" type="password" autoComplete="current-password" aria-invalid={!!errors.password}
            aria-describedby={errors.password ? 'password-error' : undefined} {...form.register('password')} />
        </FormField>
        {formError && <p role="alert" className="text-sm text-destructive">{formError}</p>}
        <Button type="submit" variant="cta" size="lg" className="rounded-full" disabled={form.formState.isSubmitting}>
          {form.formState.isSubmitting ? 'Входимо…' : 'Увійти'}
        </Button>
      </form>
      <p className="text-sm text-muted-foreground">
        Немає акаунта?{' '}
        <Link to={`/register?${params}`} className="font-medium text-foreground underline underline-offset-4">
          Зареєструватися
        </Link>
      </p>
    </AuthCard>
  )
}
