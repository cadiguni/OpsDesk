import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, expect, it, vi } from 'vitest'

import { AttachmentList } from '@/features/attachments/attachment-list'
import * as ticketsApi from '@/features/tickets/api'
import type { Attachment } from '@/features/tickets/types'
import { renderWithProviders } from '@/test/render'

vi.mock('@/features/tickets/api')

function image(id: string, fileName: string): Attachment {
  return {
    id,
    fileName,
    contentType: 'image/png',
    sizeInBytes: 2048,
    isImage: true,
    isInternal: false,
    commentId: null,
    uploadedById: 'requester-id',
    uploadedByName: 'Ana Usuária',
    createdAt: '2026-12-03T12:00:00Z',
  }
}

const first = image('a1', 'erro-login.png')
const second = image('a2', 'erro-vpn.png')

beforeEach(() => {
  vi.mocked(ticketsApi.fetchAttachmentBlob).mockResolvedValue(new Blob(['png'], { type: 'image/png' }))
  // O jsdom não implementa URL de objeto.
  URL.createObjectURL = vi.fn((blob: Blob) => `blob:${blob.size}-${Math.random()}`)
  URL.revokeObjectURL = vi.fn()
})

it('clicar na miniatura abre a imagem na tela, sem baixar', async () => {
  const click = vi.spyOn(HTMLAnchorElement.prototype, 'click')
  const user = userEvent.setup()
  renderWithProviders(<AttachmentList attachments={[first, second]} />)

  await user.click(screen.getByRole('button', { name: 'Ver erro-login.png' }))

  const viewer = await screen.findByRole('dialog', { name: 'erro-login.png' })
  expect(viewer).toHaveTextContent('1 de 2')
  await waitFor(() => expect(screen.getAllByRole('img', { name: 'erro-login.png' })).toHaveLength(2))
  expect(click).not.toHaveBeenCalled()

  click.mockRestore()
})

it('passa de imagem pelas setas e fecha com Esc', async () => {
  const user = userEvent.setup()
  renderWithProviders(<AttachmentList attachments={[first, second]} />)

  await user.click(screen.getByRole('button', { name: 'Ver erro-login.png' }))
  await screen.findByRole('dialog', { name: 'erro-login.png' })

  await user.keyboard('{ArrowRight}')
  expect(await screen.findByRole('dialog', { name: 'erro-vpn.png' })).toHaveTextContent('2 de 2')
  expect(screen.queryByRole('button', { name: 'Próxima imagem' })).not.toBeInTheDocument()

  await user.click(screen.getByRole('button', { name: 'Imagem anterior' }))
  expect(await screen.findByRole('dialog', { name: 'erro-login.png' })).toBeInTheDocument()

  await user.keyboard('{Escape}')
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
})

it('baixar continua disponível no visualizador', async () => {
  const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
  const user = userEvent.setup()
  renderWithProviders(<AttachmentList attachments={[first]} />)

  await user.click(screen.getByRole('button', { name: 'Ver erro-login.png' }))
  await user.click(await screen.findByRole('button', { name: /baixar/i }))

  await waitFor(() => expect(click).toHaveBeenCalled())

  click.mockRestore()
})
