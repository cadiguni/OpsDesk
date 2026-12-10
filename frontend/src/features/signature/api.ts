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
  /** Valor padrão do campo `{ajuste_vertical}`, em pixels. */
  verticalOffset: number
}

export type UpdateSignatureSettingsInput = {
  enabled: boolean
  /** Vazio, ou igual ao padrão, volta ao padrão. */
  template: string | null
  /** Vazio tira a foto. */
  photoUrl: string | null
  verticalOffset: number
}

/** Faixa aceita para o ajuste vertical, a mesma do servidor. */
export const verticalOffsetRange = { min: -100, max: 300 } as const

/**
 * Correção da assinatura de uma pessoa, feita pela equipe. Campo nulo vale o de sempre: nome e
 * cargo da conta, foto e ajuste vertical das configurações.
 */
export type SignatureAdjustment = {
  name: string | null
  jobTitle: string | null
  photoUrl: string | null
  verticalOffset: number | null
}

/** A assinatura de uma pessoa, como a equipe a vê no gerador. */
export type PersonSignature = {
  userId: string
  email: string
  accountName: string
  /** Cargo do cadastro. Nulo: a conta não tem cargo. */
  accountJobTitle: string | null
  /** A foto montada com o login, sem correção. Nulo: sem foto. */
  defaultPhotoUrl: string | null
  defaultVerticalOffset: number
  /** O modelo usa `{ajuste_vertical}`; sem ele, mexer no ajuste não muda nada. */
  templateUsesVerticalOffset: boolean
  adjustment: SignatureAdjustment
  html: string
  missingJobTitle: boolean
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
  {
    field: '{ajuste_vertical}',
    meaning: 'um número de pixels, para alinhar o texto à foto, como padding-top: {ajuste_vertical}px',
  },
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

export type PreviewSignatureInput = { template: string; photoUrl: string | null; verticalOffset: number }

export async function previewSignature(input: PreviewSignatureInput): Promise<string> {
  const { data } = await api.post<{ html: string }>('/api/admin/settings/signature/preview', input)

  return data.html
}

export async function getPersonSignature(userId: string): Promise<PersonSignature> {
  const { data } = await api.get<PersonSignature>(`/api/signatures/${userId}`)

  return data
}

export async function adjustPersonSignature(userId: string, adjustment: SignatureAdjustment): Promise<PersonSignature> {
  const { data } = await api.put<PersonSignature>(`/api/signatures/${userId}/adjustment`, adjustment)

  return data
}

/** A assinatura com a correção da tela, sem gravar. */
export async function previewPersonSignature(userId: string, adjustment: SignatureAdjustment): Promise<PersonSignature> {
  const { data } = await api.post<PersonSignature>(`/api/signatures/${userId}/preview`, adjustment)

  return data
}
