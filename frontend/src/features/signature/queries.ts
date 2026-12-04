import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import * as signatureApi from '@/features/signature/api'

const keys = {
  mine: ['signature', 'mine'] as const,
  settings: ['signature', 'settings'] as const,
}

/** A própria assinatura. O menu também usa, para só mostrar o link com o gerador ligado. */
export function useMySignature(enabled = true) {
  return useQuery({ queryKey: keys.mine, queryFn: signatureApi.getMySignature, enabled, staleTime: 5 * 60_000 })
}

export function useSignatureSettings(enabled: boolean) {
  return useQuery({ queryKey: keys.settings, queryFn: signatureApi.getSignatureSettings, enabled })
}

export function useUpdateSignatureSettings() {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: signatureApi.updateSignatureSettings,
    onSuccess: (saved) => {
      queryClient.setQueryData(keys.settings, saved)
      // Ligar ou desligar muda o menu, e o modelo muda a assinatura de quem configura.
      void queryClient.invalidateQueries({ queryKey: keys.mine })
    },
  })
}

export function usePreviewSignature() {
  return useMutation({ mutationFn: signatureApi.previewSignature })
}
