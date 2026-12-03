import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'

import * as tagsApi from '@/features/tags/api'
import type { ManagedTag } from '@/features/tags/api'
import { TagAdmin } from '@/routes/tag-admin'
import { renderWithProviders } from '@/test/render'

vi.mock('@/features/tags/api')

const printer: ManagedTag = {
  id: 'impressora',
  name: 'impressora',
  createdAt: '2026-12-01T12:00:00Z',
  openTickets: 1,
  totalTickets: 3,
}

beforeEach(() => {
  vi.mocked(tagsApi.listManagedTags).mockResolvedValue({
    items: [printer],
    page: 1,
    pageSize: 25,
    totalCount: 1,
    totalPages: 1,
    hasNextPage: false,
  })
  vi.mocked(tagsApi.searchTags).mockResolvedValue([
    { id: 'impressora', name: 'impressora', ticketCount: 3 },
    { id: 'impressoras', name: 'impressoras', ticketCount: 5 },
  ])
})

afterEach(() => {
  vi.restoreAllMocks()
})

it('não carrega nada para quem não é administrador', () => {
  renderWithProviders(<TagAdmin />, { role: 'Technician', route: '/tags' })

  expect(screen.getByText(/apenas administradores/i)).toBeInTheDocument()
  expect(tagsApi.listManagedTags).not.toHaveBeenCalled()
})

it('lista as tags com o uso de cada uma', async () => {
  renderWithProviders(<TagAdmin />, { role: 'Manager', route: '/tags' })

  expect(await screen.findByRole('link', { name: 'impressora' })).toBeInTheDocument()
  expect(screen.getByText(/3 chamado\(s\), 1 em aberto/)).toBeInTheDocument()
})

it('mescla na tag escolhida, que não pode ser a própria', async () => {
  vi.spyOn(window, 'confirm').mockReturnValue(true)
  vi.mocked(tagsApi.mergeTag).mockResolvedValue({ ...printer, id: 'impressoras', name: 'impressoras', totalTickets: 7 })

  const user = userEvent.setup()
  renderWithProviders(<TagAdmin />, { role: 'Manager', route: '/tags' })

  await user.click(await screen.findByRole('button', { name: 'Mesclar' }))

  const target = screen.getByLabelText(/juntar “impressora” em/i)
  await waitFor(() => expect(screen.getByRole('option', { name: 'impressoras (5)' })).toBeInTheDocument())
  expect(screen.queryByRole('option', { name: 'impressora (3)' })).not.toBeInTheDocument()

  await user.selectOptions(target, 'impressoras')
  await user.click(screen.getByRole('button', { name: 'Mesclar' }))

  await waitFor(() => expect(tagsApi.mergeTag).toHaveBeenCalledWith('impressora', 'impressoras'))
})

it('só exclui depois de confirmar', async () => {
  const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false)
  vi.mocked(tagsApi.deleteTag).mockResolvedValue()

  const user = userEvent.setup()
  renderWithProviders(<TagAdmin />, { role: 'Manager', route: '/tags' })

  await user.click(await screen.findByRole('button', { name: 'Excluir' }))
  expect(confirm).toHaveBeenCalled()
  expect(tagsApi.deleteTag).not.toHaveBeenCalled()

  confirm.mockReturnValue(true)
  await user.click(screen.getByRole('button', { name: 'Excluir' }))

  await waitFor(() => expect(vi.mocked(tagsApi.deleteTag).mock.calls[0]?.[0]).toBe('impressora'))
})

it('mostra o motivo quando o novo nome já é de outra tag', async () => {
  vi.mocked(tagsApi.renameTag).mockRejectedValue(new Error('Já existe a tag "impressoras". Para juntar as duas, use mesclar.'))

  const user = userEvent.setup()
  renderWithProviders(<TagAdmin />, { role: 'Manager', route: '/tags' })

  await user.click(await screen.findByRole('button', { name: 'Renomear' }))
  const field = screen.getByLabelText(/novo nome/i)
  await user.clear(field)
  await user.type(field, 'impressoras')
  await user.click(screen.getByRole('button', { name: 'Salvar' }))

  await waitFor(() => expect(tagsApi.renameTag).toHaveBeenCalledWith('impressora', 'impressoras'))
  expect(await screen.findByRole('alert')).toBeInTheDocument()
})
