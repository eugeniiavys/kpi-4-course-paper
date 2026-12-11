import { z } from 'zod'

// Дублює серверні правила лише для підказок; остаточна перевірка — на сервері (NFR-05).
export const loginSchema = z.object({
  email: z.string().trim().min(1, 'Вкажіть email'),
  password: z.string().min(1, 'Вкажіть пароль'),
})

/** Складність нового пароля — як у серверному `PasswordRules` (реєстрація й зміна пароля). */
export const strongPassword = z
  .string()
  .min(8, 'Пароль — щонайменше 8 символів')
  .max(128, 'Пароль — не більше 128 символів')
  .regex(/\p{L}/u, 'Пароль має містити літеру й цифру')
  .regex(/\d/, 'Пароль має містити літеру й цифру')

export const registerSchema = z
  .object({
    email: z.string().trim().min(1, 'Вкажіть email').pipe(z.email('Некоректний email')),
    password: strongPassword,
    confirmPassword: z.string(),
  })
  .refine((v) => v.password === v.confirmPassword, { path: ['confirmPassword'], message: 'Паролі не збігаються' })

export type LoginValues = z.infer<typeof loginSchema>
export type RegisterValues = z.infer<typeof registerSchema>
