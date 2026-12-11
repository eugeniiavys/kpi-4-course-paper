import { Toaster as Sonner, type ToasterProps } from 'sonner'

/**
 * Контейнер тостів для підтверджень дій (spec §6.1). Виклик: `toast.success('Збережено')` з пакета `sonner`.
 */
function Toaster(props: ToasterProps) {
  return (
    <Sonner
      position="bottom-right"
      toastOptions={{
        classNames: {
          toast: 'rounded-card! border-border! bg-card! text-foreground! shadow-soft! font-sans!',
          description: 'text-muted-foreground!',
        },
      }}
      {...props}
    />
  )
}

export { Toaster }
