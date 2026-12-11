import { useMutation, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '@/shared/api/apiFetch'
import type { GenerateRequest, GenerateResponse } from '@/shared/api/types'

/** Генерація трьох сценаріїв за анкетою; кожен варіант одразу кладе в кеш сценаріїв. */
export function useGenerateScenarios() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (request: GenerateRequest) =>
      apiFetch<GenerateResponse>('/scenarios/generate', { method: 'POST', body: request }),
    onSuccess: (response) => {
      for (const scenario of response.variants) {
        queryClient.setQueryData(['scenario', scenario.id], scenario)
      }
    },
  })
}
