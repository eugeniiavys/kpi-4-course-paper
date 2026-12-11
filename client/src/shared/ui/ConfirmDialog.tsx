import { Button } from './button'
import { Dialog, DialogContent, DialogDescription, DialogTitle } from './dialog'

/**
 * Підтвердження незворотної дії в окремому вікні (NFR-08). Кнопка дії блокується, поки запит виконується (NFR-10).
 */
export function ConfirmDialog({
  open,
  title,
  description,
  confirmLabel,
  busy,
  onConfirm,
  onClose,
}: {
  open: boolean
  title: string
  description: string
  confirmLabel: string
  busy?: boolean
  onConfirm: () => void
  onClose: () => void
}) {
  return (
    <Dialog open={open} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="max-w-md">
        <DialogTitle className="pr-10 text-2xl">{title}</DialogTitle>
        <DialogDescription className="mt-2 text-muted-foreground">{description}</DialogDescription>
        <div className="mt-6 flex flex-wrap justify-end gap-2">
          <Button variant="outline" className="rounded-full" onClick={onClose} disabled={busy}>
            Скасувати
          </Button>
          <Button variant="destructive" className="rounded-full" onClick={onConfirm} disabled={busy}>
            {confirmLabel}
          </Button>
        </div>
      </DialogContent>
    </Dialog>
  )
}
