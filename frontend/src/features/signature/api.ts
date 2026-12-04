import { api } from '@/lib/api'

/** A assinatura de quem está autenticado. Com o gerador desligado, `html` vem nulo. */
export type MySignature = {
  enabled: boolean
  html: string | null
  /** A conta não tem cargo, e a assinatura sai sem ele. Quem cadastra é o administrador. */
  missingJobTitle: boolean
}

/** Configuração do gerador, como o administrador a vê. */
export type SignatureSettings = {
  enabled: boolean
  /** O modelo em uso: o gravado, ou o padrão quando não há um. */
  template: string
  isDefaultTemplate: boolean
  defaultTemplate: string
  /** Endereço da foto de cada pessoa, com `{usuario}` no lugar do login. Nulo: sem foto. */
  photoUrl: string | null
}

export type UpdateSignatureSettingsInput = {
  enabled: boolean
  /** Vazio, ou igual ao padrão, volta ao padrão. */
  template: string | null
  /** Vazio tira a foto. */
  photoUrl: string | null
}

/** Os campos que o modelo aceita, na ordem em que a tela os explica. */
export const signatureFields = [
  { field: '{nome}', meaning: 'nome da pessoa' },
  { field: '{cargo}', meaning: 'cargo, cadastrado em Usuários (vazio se não houver)' },
  { field: '{email}', meaning: 'e-mail da conta' },
  { field: '{usuario}', meaning: 'o e-mail antes da arroba' },
  { field: '{organizacao}', meaning: 'nome da organização, da aba Geral' },
  { field: '{foto}', meaning: 'a foto pronta, do endereço em Foto, acima (vazio sem endereço)' },
  { field: '{endereco_foto}', meaning: 'só o endereço da foto, para montar a própria <img>' },
] as const

export async function getMySignature(): Promise<MySignature> {
  const { data } = await api.get<MySignature>('/api/signature')

  return data
}

export async function getSignatureSettings(): Promise<SignatureSettings> {
  const { data } = await api.get<SignatureSettings>('/api/admin/settings/signature')

  return data
}

export async function updateSignatureSettings(input: UpdateSignatureSettingsInput): Promise<SignatureSettings> {
  const { data } = await api.put<SignatureSettings>('/api/admin/settings/signature', input)

  return data
}

export type PreviewSignatureInput = { template: string; photoUrl: string | null }

export async function previewSignature(input: PreviewSignatureInput): Promise<string> {
  const { data } = await api.post<{ html: string }>('/api/admin/settings/signature/preview', input)

  return data.html
}
