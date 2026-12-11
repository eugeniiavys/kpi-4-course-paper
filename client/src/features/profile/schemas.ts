import { z } from 'zod'
import { strongPassword } from '@/features/auth/schemas'

// Дублює серверні правила лише для підказок; остаточна перевірка — на сервері (NFR-05).
export const profileSchema = z.object({
  displayName: z.string().trim().min(1, "Вкажіть ім'я").max(100, "Ім'я — до 100 символів"),
})

export const passwordSchema = z
  .object({
    currentPassword: z.string().min(1, 'Вкажіть чинний пароль'),
    newPassword: strongPassword,
    confirmPassword: z.string(),
  })
  .refine((v) => v.newPassword === v.confirmPassword, { path: ['confirmPassword'], message: 'Паролі не збігаються' })

export type ProfileValues = z.infer<typeof profileSchema>
export type PasswordValues = z.infer<typeof passwordSchema>
