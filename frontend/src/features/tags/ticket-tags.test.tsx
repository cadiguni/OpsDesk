import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, expect, it, vi } from 'vitest'

import * as tagsApi from '@/features/tags/api'
import { TicketTags } from '@/features/tags/ticket-tags'
import { renderWithProviders } from '@/test/render'

vi.mock('@/features/tags/api')

beforeEach(() => {
  vi.mocked(tagsApi.listTicketTags).mockResolvedValue([{ id: 'vpn', name: 'VPN' }])
  vi.mocked(tagsApi.searchTags).mockResolvedValue([
    { id: 'vpn', name: 'VPN', ticketCount: 4 },
    { id: 'impressora', name: 'impressora', ticketCount: 2 },
  ])
})

it('mostra as tags do chamado', async () => {
  renderWithProviders(<TicketTags ticketId="t1" />)

  expect(await screen.findByRole('link', { name: 'VPN' })).toBeInTheDocument()
  expect(screen.getByText(/só a equipe vê/i)).toBeInTheDocument()
})

it('põe a tag digitada, sem os espaços das pontas, e limpa o campo', async () => {
  vi.mocked(tagsApi.addTicketTag).mockResolvedValue([
    { id: 'vpn', name: 'VPN' },
    { id: 'novo', name: 'usuário difícil' },
  ])

  const user = userEvent.setup()
  renderWithProviders(<TicketTags ticketId="t1" />)

  const field = await screen.findByLabelText('Nova tag')
  await user.type(field, '  usuário difícil {Enter}')

  await waitFor(() => expect(tagsApi.addTicketTag).toHaveBeenCalledWith('t1', 'usuário difícil'))
  expect(await screen.findByRole('link', { name: 'usuário difícil' })).toBeInTheDocument()
  expect(field).toHaveValue('')
})

it('tira a tag', async () => {
  vi.mocked(tagsApi.removeTicketTag).mockResolvedValue([])

  const user = userEvent.setup()
  renderWithProviders(<TicketTags ticketId="t1" />)

  await user.click(await screen.findByRole('button', { name: 'Tirar a tag VPN' }))

  await waitFor(() => expect(tagsApi.removeTicketTag).toHaveBeenCalledWith('t1', 'vpn'))
  expect(await screen.findByText('Nenhuma tag.')).toBeInTheDocument()
})

it('não sugere a tag que o chamado já tem', async () => {
  renderWithProviders(<TicketTags ticketId="t1" />)

  await screen.findByRole('link', { name: 'VPN' })

  await waitFor(() => {
    const values = [...document.querySelectorAll('datalist option')].map((option) => option.getAttribute('value'))
    expect(values).toEqual(['impressora'])
  })
})
