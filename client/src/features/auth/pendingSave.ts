const KEY = 'pendingSaveScenarioId'

/** Гість натиснув «Зберегти»: запам'ятати id сценарію до завершення реєстрації/входу (G-15). */
export function rememberPendingSave(scenarioId: string) {
  sessionStorage.setItem(KEY, scenarioId)
}

/** Забрати й очистити відкладене збереження. */
export function takePendingSave(): string | null {
  const id = sessionStorage.getItem(KEY)
  sessionStorage.removeItem(KEY)
  return id
}
