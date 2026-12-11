import { TriangleAlert } from 'lucide-react'

/** Позначка «орієнтовно», коли маршрутизація була недоступна й час рахувався по прямій (NFR-19). */
export function ApproximateBanner() {
  return (
    <p role="status" className="flex items-start gap-2 rounded-card bg-accent px-4 py-3 text-sm">
      <TriangleAlert className="mt-0.5 size-4 shrink-0 text-cta" aria-hidden />
      Час переходу орієнтовний: маршрут пораховано по прямій, бо сервіс маршрутів зараз недоступний.
    </p>
  )
}
