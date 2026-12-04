import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import * as signatureApi from '@/features/signature/api'
import { plainTextOf } from '@/features/signature/signature-html'
import { MySignature } from '@/routes/my-signature'
import { renderWithProviders } from '@/test/render'

vi.mock('@/features/signature/api', async (original) => ({
  ...(await original<typeof signatureApi>()),
  getMySignature: vi.fn(),
}))

const html = '<table><tr><td><b>Pessoa Requester</b></td></tr><tr><td>Analista</td></tr></table>'

beforeEach(() => {
  vi.mocked(signatureApi.getMySignature).mockResolvedValue({ enabled: true, html, missingJobTitle: false })
})

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('minha assinatura', () => {
  it('mostra a assinatura num iframe sem script', async () => {
    renderWithProviders(<MySignature />, { role: 'Requester', route: '/assinatura' })

    const iframe = await screen.findByTitle('Prévia da assinatura')
    expect(iframe).toHaveAttribute('sandbox', '')
    expect(iframe.getAttribute('srcdoc')).toContain(html)
    expect(screen.queryByRole('note')).not.toBeInTheDocument()
  })

  it('copia como HTML e como texto', async () => {
    const write = vi.fn().mockResolvedValue(undefined)
    vi.stubGlobal('ClipboardItem', class {
      items: Record<string, Blob>
      constructor(items: Record<string, Blob>) {
        this.items = items
      }
    })
    const user = userEvent.setup()
    // Depois do setup: ele instala a própria área de transferência no navigator.
    Object.defineProperty(navigator, 'clipboard', { value: { write }, configurable: true })
    renderWithProviders(<MySignature />, { role: 'Requester', route: '/assinatura' })

    await user.click(await screen.findByRole('button', { name: 'Copiar assinatura' }))

    const [item] = write.mock.lastCall![0] as [{ items: Record<string, Blob> }]
    expect(Object.keys(item.items)).toEqual(['text/html', 'text/plain'])
    expect(await item.items['text/html']!.text()).toBe(html)
    expect(await screen.findByRole('status')).toHaveTextContent('Assinatura copiada')
  })

  it('sem permissão de copiar, sugere baixar o arquivo', async () => {
    vi.stubGlobal('ClipboardItem', undefined)
    const user = userEvent.setup()
    renderWithProviders(<MySignature />, { role: 'Requester', route: '/assinatura' })

    await user.click(await screen.findByRole('button', { name: 'Copiar assinatura' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Baixe o arquivo')
  })

  it('avisa quando a conta não tem cargo', async () => {
    vi.mocked(signatureApi.getMySignature).mockResolvedValue({ enabled: true, html, missingJobTitle: true })
    renderWithProviders(<MySignature />, { role: 'Requester', route: '/assinatura' })

    expect(await screen.findByRole('note')).toHaveTextContent('sem cargo')
  })

  it('com o gerador desligado, não mostra assinatura', async () => {
    vi.mocked(signatureApi.getMySignature).mockResolvedValue({ enabled: false, html: null, missingJobTitle: false })
    renderWithProviders(<MySignature />, { role: 'Requester', route: '/assinatura' })

    expect(await screen.findByText(/não está disponível/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Copiar assinatura' })).not.toBeInTheDocument()
  })

  it('o texto puro tem uma linha por linha da tabela', () => {
    expect(plainTextOf(html)).toBe('Pessoa Requester\nAnalista')
  })
})
