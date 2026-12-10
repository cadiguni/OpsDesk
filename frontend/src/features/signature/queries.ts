import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import * as signatureApi from '@/features/signature/api'

const keys = {
  mine: ['signature', 'mine'] as const,
  settings: ['signature', 'settings'] as const,
  person: (userId: string) => ['signature', 'person', userId] as const,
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

/** A assinatura de outra pessoa, para a equipe gerar e corrigir. */
export function usePersonSignature(userId: string | null) {
  return useQuery({
    queryKey: keys.person(userId ?? ''),
    queryFn: () => signatureApi.getPersonSignature(userId!),
    enabled: userId !== null,
  })
}

export function useAdjustPersonSignature(userId: string) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (adjustment: signatureApi.SignatureAdjustment) => signatureApi.adjustPersonSignature(userId, adjustment),
    onSuccess: (saved) => {
      queryClient.setQueryData(keys.person(userId), saved)
      // A correção pode ser da própria assinatura de quem está no gerador.
      void queryClient.invalidateQueries({ queryKey: keys.mine })
    },
  })
}

export function usePreviewPersonSignature(userId: string) {
  return useMutation({
    mutationFn: (adjustment: signatureApi.SignatureAdjustment) => signatureApi.previewPersonSignature(userId, adjustment),
  })
}
