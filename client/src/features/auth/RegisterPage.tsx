import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { Link, useSearchParams } from 'react-router'
import { Button } from '@/shared/ui/button'
import { FormField } from '@/shared/ui/FormField'
import { Input } from '@/shared/ui/input'
import { applyServerErrors } from '@/shared/lib/serverErrors'
import { useRegister } from './api/useAuthMutations'
import { AuthCard } from './components/AuthCard'
import { registerSchema, type RegisterValues } from './schemas'
import { useAfterAuth } from './useAfterAuth'

const FIELDS = ['email', 'password', 'confirmPassword'] as const

/** Форма реєстрації (UI-03): email, пароль, підтвердження; одразу входить і, якщо треба, зберігає сценарій (G-15). */
export function RegisterPage() {
  const [params] = useSearchParams()
  const register = useRegister()
  const afterAuth = useAfterAuth()
  const [formError, setFormError] = useState<string | null>(null)
  const form = useForm<RegisterValues>({
    resolver: zodResolver(registerSchema),
    defaultValues: { email: '', password: '', confirmPassword: '' },
  })
  const { errors } = form.formState

  const onSubmit = form.handleSubmit(async (values) => {
    setFormError(null)
    try {
      await register.mutateAsync(values)
      await afterAuth()
    } catch (e) {
      setFormError(applyServerErrors(e, FIELDS, form.setError))
    }
  })

  const field = (name: (typeof FIELDS)[number], label: string, type: string, autoComplete: string) => (
    <FormField id={name} label={label} error={errors[name]?.message}>
      <Input id={name} type={type} autoComplete={autoComplete} aria-invalid={!!errors[name]}
        aria-describedby={errors[name] ? `${name}-error` : undefined} {...form.register(name)} />
    </FormField>
  )

  return (
    <AuthCard title="Реєстрація" subtitle={params.get('reason') === 'save' ? 'Зареєструйтеся — і сценарій збережеться автоматично.' : 'Це займе хвилину.'}>
      <form noValidate onSubmit={onSubmit} className="flex flex-col gap-4">
        {field('email', 'Email', 'email', 'email')}
        {field('password', 'Пароль', 'password', 'new-password')}
        <p className="-mt-2 text-xs text-muted-foreground">Щонайменше 8 символів, літера й цифра.</p>
        {field('confirmPassword', 'Підтвердження пароля', 'password', 'new-password')}
        {formError && <p role="alert" className="text-sm text-destructive">{formError}</p>}
        <Button type="submit" variant="cta" size="lg" className="rounded-full" disabled={form.formState.isSubmitting}>
          {form.formState.isSubmitting ? 'Реєструємо…' : 'Зареєструватися'}
        </Button>
      </form>
      <p className="text-sm text-muted-foreground">
        Уже маєте акаунт?{' '}
        <Link to={`/login?${params}`} className="font-medium text-foreground underline underline-offset-4">
          Увійти
        </Link>
      </p>
    </AuthCard>
  )
}
