import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import * as signatureApi from '@/features/signature/api'
import { SignatureSettingsPage } from '@/routes/signature-settings'
import { renderWithProviders } from '@/test/render'

vi.mock('@/features/signature/api', async (original) => ({
  ...(await original<typeof signatureApi>()),
  getSignatureSettings: vi.fn(),
  updateSignatureSettings: vi.fn(),
  previewSignature: vi.fn(),
  getMySignature: vi.fn(),
}))

const defaultTemplate = '<b>{nome}</b>'

beforeEach(() => {
  vi.mocked(signatureApi.getSignatureSettings).mockResolvedValue({
    enabled: false,
    template: defaultTemplate,
    isDefaultTemplate: true,
    defaultTemplate,
    photoUrl: null,
    verticalOffset: 0,
  })
  vi.mocked(signatureApi.updateSignatureSettings).mockImplementation(async ({ enabled, template, photoUrl, verticalOffset }) => ({
    enabled,
    template: template ?? defaultTemplate,
    isDefaultTemplate: template === defaultTemplate,
    defaultTemplate,
    photoUrl,
    verticalOffset,
  }))
  vi.mocked(signatureApi.previewSignature).mockImplementation(async ({ template, photoUrl }) =>
    template.replace('{nome}', 'Pessoa Manager').replace('{endereco_foto}', photoUrl?.replace('{usuario}', 'manager') ?? ''),
  )
})

describe('configuração da assinatura', () => {
  it('liga o gerador com o modelo editado', async () => {
    const user = userEvent.setup()
    renderWithProviders(<SignatureSettingsPage />, { role: 'Manager', route: '/configuracoes/assinatura' })

    const template = await screen.findByLabelText('Modelo da assinatura')
    await user.click(screen.getByLabelText('Oferecer o gerador de assinatura'))
    await user.clear(template)
    await user.type(template, '<i>{{nome}</i>')
    await user.click(screen.getByRole('button', { name: 'Salvar' }))

    expect(vi.mocked(signatureApi.updateSignatureSettings).mock.lastCall?.[0]).toEqual({
      enabled: true,
      template: '<i>{nome}</i>',
      photoUrl: null,
      verticalOffset: 0,
    })
    expect(await screen.findByRole('status')).toHaveTextContent('Minha assinatura')
  })

  it('mostra a prévia do modelo gravado ao abrir, e a do rascunho quando pedida', async () => {
    const user = userEvent.setup()
    renderWithProviders(<SignatureSettingsPage />, { role: 'Manager', route: '/configuracoes/assinatura' })

    const iframe = await screen.findByTitle('Prévia da assinatura')
    expect(iframe).toHaveAttribute('sandbox', '')
    expect(iframe.getAttribute('srcdoc')).toContain('<b>Pessoa Manager</b>')

    const template = screen.getByLabelText('Modelo da assinatura')
    await user.clear(template)
    await user.type(template, '<u>{{nome}</u>')
    await user.click(screen.getByRole('button', { name: 'Pré-visualizar' }))

    expect(vi.mocked(signatureApi.previewSignature).mock.lastCall?.[0]).toEqual({ template: '<u>{nome}</u>', photoUrl: null, verticalOffset: 0 })
    expect(await screen.findByTitle('Prévia da assinatura')).toHaveAttribute(
      'srcdoc',
      expect.stringContaining('<u>Pessoa Manager</u>'),
    )
    // Pré-visualizar não grava.
    expect(signatureApi.updateSignatureSettings).not.toHaveBeenCalled()
  })

  it('grava o endereço da foto e o usa na prévia antes de gravar', async () => {
    const user = userEvent.setup()
    renderWithProviders(<SignatureSettingsPage />, { role: 'Manager', route: '/configuracoes/assinatura' })

    const photo = await screen.findByLabelText('Endereço da foto')
    await user.type(photo, 'https://empresa.com/fotos/{{usuario}.gif')

    const template = screen.getByLabelText('Modelo da assinatura')
    await user.clear(template)
    await user.type(template, '<img src="{{endereco_foto}">')
    await user.click(screen.getByRole('button', { name: 'Pré-visualizar' }))

    expect(await screen.findByTitle('Prévia da assinatura')).toHaveAttribute(
      'srcdoc',
      expect.stringContaining('<img src="https://empresa.com/fotos/manager.gif">'),
    )

    await user.click(screen.getByRole('button', { name: 'Salvar' }))

    expect(vi.mocked(signatureApi.updateSignatureSettings).mock.lastCall?.[0]).toEqual({
      enabled: false,
      template: '<img src="{endereco_foto}">',
      photoUrl: 'https://empresa.com/fotos/{usuario}.gif',
      verticalOffset: 0,
    })
  })

  it('grava o ajuste vertical padrão e avisa quando o modelo não o usa', async () => {
    const user = userEvent.setup()
    renderWithProviders(<SignatureSettingsPage />, { role: 'Manager', route: '/configuracoes/assinatura' })

    expect(await screen.findByText(/O modelo não usa \{ajuste_vertical\}/)).toBeInTheDocument()

    const template = screen.getByLabelText('Modelo da assinatura')
    await user.clear(template)
    await user.type(template, '<td style="padding-top: {{ajuste_vertical}px">{{nome}</td>')
    const offset = screen.getByLabelText('Ajuste vertical padrão, em pixels')
    await user.clear(offset)
    await user.type(offset, '50')
    await user.click(screen.getByRole('button', { name: 'Salvar' }))

    expect(screen.queryByText(/O modelo não usa \{ajuste_vertical\}/)).not.toBeInTheDocument()
    expect(vi.mocked(signatureApi.updateSignatureSettings).mock.lastCall?.[0]).toMatchObject({ verticalOffset: 50 })
  })

  it('restaura o modelo padrão', async () => {
    const user = userEvent.setup()
    renderWithProviders(<SignatureSettingsPage />, { role: 'Manager', route: '/configuracoes/assinatura' })

    const template = await screen.findByLabelText('Modelo da assinatura')
    const restore = screen.getByRole('button', { name: 'Restaurar modelo padrão' })
    expect(restore).toBeDisabled()

    await user.type(template, ' extra')
    await user.click(restore)

    expect(template).toHaveValue(defaultTemplate)
  })

  it('mostra o erro do servidor ao recusar o modelo', async () => {
    vi.mocked(signatureApi.updateSignatureSettings).mockRejectedValue(new Error('Campo desconhecido: {FUNCAO}.'))
    const user = userEvent.setup()
    renderWithProviders(<SignatureSettingsPage />, { role: 'Manager', route: '/configuracoes/assinatura' })

    await screen.findByLabelText('Modelo da assinatura')
    await user.click(screen.getByRole('button', { name: 'Salvar' }))

    expect(await screen.findByRole('alert')).toBeInTheDocument()
  })

  it('técnico não vê a configuração', () => {
    renderWithProviders(<SignatureSettingsPage />, { role: 'Technician', route: '/configuracoes/assinatura' })

    expect(screen.getByText('Apenas administradores alteram as configurações.')).toBeInTheDocument()
    expect(signatureApi.getSignatureSettings).not.toHaveBeenCalled()
  })
})
