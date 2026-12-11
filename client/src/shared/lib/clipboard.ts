import { toast } from 'sonner'

/** Копіює текст у буфер обміну й показує тост про результат. */
export async function copyText(text: string, success: string) {
  try {
    await navigator.clipboard.writeText(text)
    toast.success(success)
  } catch {
    toast.error('Не вдалося скопіювати — браузер заборонив доступ до буфера обміну')
  }
}
