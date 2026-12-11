import { toast } from 'sonner'

/** Обмеження сервера (spec §4.4a): JPEG/PNG до 10 МБ. */
export const PHOTO_TYPES = 'image/jpeg,image/png'
export const PHOTO_MAX_BYTES = 10 * 1024 * 1024

/** Відсіює файли, які сервер однаково не прийме, і пояснює чому. */
export function acceptablePhotos(files: FileList | null): File[] {
  const ok: File[] = []
  for (const f of Array.from(files ?? [])) {
    if (!['image/jpeg', 'image/png'].includes(f.type)) toast.error(`«${f.name}»: підтримуються лише JPEG і PNG`)
    else if (f.size > PHOTO_MAX_BYTES) toast.error(`«${f.name}»: файл більший за 10 МБ`)
    else ok.push(f)
  }
  return ok
}
