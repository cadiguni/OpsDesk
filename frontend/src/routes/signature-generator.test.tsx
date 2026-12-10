import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import * as signatureApi from '@/features/signature/api'
import * as ticketsApi from '@/features/tickets/api'
import { SignatureGeneratorPage } from '@/routes/signature-generator'
import { locationSearch, renderWithProviders } from '@/test/render'

vi.mock('@/features/signature/api', async (original) => ({
  ...(await original<typeof signatureApi>()),
  getPersonSignature: vi.fn(),
  adjustPersonSignature: vi.fn(),
  previewPersonSignature: vi.fn(),
}))

vi.mock('@/features/tickets/api', async (original) => ({
  ...(await original<typeof ticketsApi>()),
  listUsers: vi.fn(),
}))

const noAdjustment: signatureApi.SignatureAdjustment = { name: null, jobTitle: null, photoUrl: null, verticalOffset: null }

/** O modelo do teste: nome, cargo, foto e ajuste separados por barra, para conferir cada um. */
function render(adjustment: signatureApi.SignatureAdjustment): string {
  return [
    adjustment.name ?? 'Ana Souza',
    adjustment.jobTitle ?? '',
    adjustment.photoUrl ?? 'https://empresa.com/fotos/ana.gif',
    adjustment.verticalOffset ?? 50,
  ].join('|')
}

function personSignature(adjustment = noAdjustment): signatureApi.PersonSignature {
  return {
    userId: 'ana-id',
    email: 'ana@empresa.com',
    accountName: 'Ana Souza',
    accountJobTitle: null,
    defaultPhotoUrl: 'https://empresa.com/fotos/ana.gif',
    defaultVerticalOffset: 50,
    templateUsesVerticalOffset: true,
    adjustment,
    html: render(adjustment),
    missingJobTitle: adjustment.jobTitle === null,
  }
}

beforeEach(() => {
  vi.mocked(ticketsApi.listUsers).mockResolvedValue([
    { id: 'ana-id', name: 'Ana Souza', email: 'ana@empresa.com', role: 'Requester' },
    { id: 'bruno-id', name: 'Bruno Lima', email: 'bruno@empresa.com', role: 'Technician' },
  ])
  vi.mocked(signatureApi.getPersonSignature).mockResolvedValue(personSignature())
  vi.mocked(signatureApi.previewPersonSignature).mockImplementation(async (_, adjustment) => personSignature(adjustment))
  vi.mocked(signatureApi.adjustPersonSignature).mockImplementation(async (_, adjustment) => personSignature(adjustment))
})

function previewHtml() {
  return screen.getByTitle('Prévia da assinatura').getAttribute('srcdoc') ?? ''
}

describe('gerador de assinaturas da equipe', () => {
  it('escolher a pessoa põe na URL e mostra a assinatura dela', async () => {
    const user = userEvent.setup()
    renderWithProviders(<SignatureGeneratorPage />, { role: 'Technician', route: '/assinaturas' })

    await user.click(await screen.findByRole('button', { name: /Ana Souza/ }))

    expect(locationSearch().get('pessoa')).toBe('ana-id')
    expect(await screen.findByTitle('Prévia da assinatura')).toHaveAttribute('sandbox', '')
    expect(previewHtml()).toContain('Ana Souza||https://empresa.com/fotos/ana.gif|50')
    expect(screen.getByRole('note')).toHaveTextContent('sem cargo')
  })

  it('o cargo e o ajuste vertical mudam a prévia sem gravar, e gravar envia a correção', async () => {
    const user = userEvent.setup()
    renderWithProviders(<SignatureGeneratorPage />, { role: 'Technician', route: '/assinaturas?pessoa=ana-id' })

    await user.type(await screen.findByLabelText('Cargo'), 'DevOps')
    await user.click(screen.getByRole('button', { name: 'Descer o texto' }))
    await user.click(screen.getByRole('button', { name: 'Descer o texto' }))

    await waitFor(() => expect(previewHtml()).toContain('Ana Souza|DevOps|https://empresa.com/fotos/ana.gif|52'))
    expect(signatureApi.adjustPersonSignature).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'Gravar correção' }))

    expect(vi.mocked(signatureApi.adjustPersonSignature).mock.lastCall).toEqual([
      'ana-id',
      { name: null, jobTitle: 'DevOps', photoUrl: null, verticalOffset: 52 },
    ])
    expect(await screen.findByRole('status')).toHaveTextContent('Correção gravada')
  })

  it('limpar os campos e gravar apaga a correção', async () => {
    vi.mocked(signatureApi.getPersonSignature).mockResolvedValue(
      personSignature({ ...noAdjustment, jobTitle: 'DevOps', verticalOffset: 56 }),
    )
    const user = userEvent.setup()
    renderWithProviders(<SignatureGeneratorPage />, { role: 'Technician', route: '/assinaturas?pessoa=ana-id' })

    expect(await screen.findByLabelText('Cargo')).toHaveValue('DevOps')

    await user.click(screen.getByRole('button', { name: 'Limpar campos' }))
    await user.click(screen.getByRole('button', { name: 'Gravar correção' }))

    expect(vi.mocked(signatureApi.adjustPersonSignature).mock.lastCall).toEqual(['ana-id', noAdjustment])
  })

  it('a edição do HTML muda o que se copia, e não é gravada', async () => {
    const user = userEvent.setup()
    renderWithProviders(<SignatureGeneratorPage />, { role: 'Manager', route: '/assinaturas?pessoa=ana-id' })

    await user.click(await screen.findByRole('button', { name: 'Editar HTML' }))
    const editor = screen.getByLabelText('HTML da assinatura')
    await user.clear(editor)
    await user.type(editor, '<b>editado à mão</b>')

    expect(previewHtml()).toContain('<b>editado à mão</b>')
    expect(signatureApi.adjustPersonSignature).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'Descartar edição do HTML' }))

    expect(previewHtml()).toContain('Ana Souza||')
  })

  it('o modelo sem {ajuste_vertical} avisa que o ajuste não muda nada', async () => {
    vi.mocked(signatureApi.getPersonSignature).mockResolvedValue({
      ...personSignature(),
      templateUsesVerticalOffset: false,
    })
    renderWithProviders(<SignatureGeneratorPage />, { role: 'Technician', route: '/assinaturas?pessoa=ana-id' })

    expect(await screen.findByText(/O modelo não usa \{ajuste_vertical\}/)).toBeInTheDocument()
  })

  it('solicitante não vê o gerador nem consulta ninguém', () => {
    renderWithProviders(<SignatureGeneratorPage />, { role: 'Requester', route: '/assinaturas?pessoa=ana-id' })

    expect(screen.getByText('Apenas a equipe gera assinaturas de outras pessoas.')).toBeInTheDocument()
    expect(ticketsApi.listUsers).not.toHaveBeenCalled()
    expect(signatureApi.getPersonSignature).not.toHaveBeenCalled()
  })
})
