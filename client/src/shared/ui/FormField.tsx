import type { ReactNode } from 'react'

/**
 * Підпис, поле й повідомлення про помилку під ним (NFR-07). Поле передається дочірнім елементом;
 * `id` має збігатися з `htmlFor`, а помилка пов'язується через `aria-describedby`.
 */
export function FormField({ id, label, error, children }: { id: string; label: string; error?: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-1.5">
      <label htmlFor={id} className="text-sm font-medium">
        {label}
      </label>
      {children}
      {error && (
        <p id={`${id}-error`} role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
    </div>
  )
}
