import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import * as ticketsApi from '@/features/tickets/api'
import { NewTicket } from '@/routes/new-ticket'
import { renderWithProviders } from '@/test/render'

vi.mock('@/features/tickets/api')

const network = {
  id: 'category-rede',
  name: 'Rede',
  description: 'Conectividade, Wi-Fi e cabeamento',
  isActive: true,
}
const vpn = { id: 'category-vpn', name: 'VPN', description: 'Acesso remoto', isActive: true }

beforeEach(() => {
  vi.mocked(ticketsApi.listCategories).mockResolvedValue([network, vpn])
  vi.mocked(ticketsApi.suggestCategory).mockReset()
  vi.mocked(ticketsApi.suggestCategory).mockResolvedValue({
    categoryId: network.id,
    categoryName: network.name,
    keyword: 'internet',
    basis: 'Keyword',
  })
})

describe('sugestão de categoria na abertura', () => {
  it('sugere pela palavra-chave e só aplica quando a pessoa aceita', async () => {
    const user = userEvent.setup()
    renderWithProviders(<NewTicket />, { role: 'Requester' })

    await user.type(screen.getByLabelText('Título'), 'Internet caiu')

    const banner = await screen.findByRole('status', {}, { timeout: 2000 })
    expect(banner).toHaveTextContent('Parece ser Rede')
    expect(ticketsApi.suggestCategory).toHaveBeenLastCalledWith('Internet caiu', '')

    // Sugerir não é escolher.
    const category = screen.getByLabelText('Categoria')
    expect(category).toHaveValue('')

    await user.click(screen.getByRole('button', { name: 'Usar Rede' }))

    expect(category).toHaveValue(network.id)
    expect(screen.queryByRole('status')).not.toBeInTheDocument()

    // A descrição da categoria escolhida aparece para quem abre.
    expect(screen.getByText('Conectividade, Wi-Fi e cabeamento')).toBeInTheDocument()
  })

  it('não insiste quando a pessoa já escolheu a categoria sugerida', async () => {
    const user = userEvent.setup()
    renderWithProviders(<NewTicket />, { role: 'Requester' })

    await waitFor(() => expect(screen.getByRole('option', { name: 'Rede' })).toBeInTheDocument())
    await user.selectOptions(screen.getByLabelText('Categoria'), network.id)
    await user.type(screen.getByLabelText('Título'), 'Internet caiu')

    await waitFor(() => expect(ticketsApi.suggestCategory).toHaveBeenCalled(), { timeout: 2000 })
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('sem palavra-chave que decida, não mostra nada', async () => {
    vi.mocked(ticketsApi.suggestCategory).mockResolvedValue(null)
    const user = userEvent.setup()
    renderWithProviders(<NewTicket />, { role: 'Requester' })

    await user.type(screen.getByLabelText('Título'), 'Cadeira quebrada')

    await waitFor(() => expect(ticketsApi.suggestCategory).toHaveBeenCalled(), { timeout: 2000 })
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('não consulta com título curto demais para classificar', async () => {
    const user = userEvent.setup()
    renderWithProviders(<NewTicket />, { role: 'Requester' })

    await user.type(screen.getByLabelText('Título'), 'Oi')
    await new Promise((resolve) => setTimeout(resolve, 800))

    expect(ticketsApi.suggestCategory).not.toHaveBeenCalled()
  })
})

describe('sugestão pelos chamados parecidos', () => {
  it('diz que veio dos parecidos, sem citar chamado nenhum', async () => {
    vi.mocked(ticketsApi.suggestCategory).mockResolvedValue({
      categoryId: network.id,
      categoryName: network.name,
      keyword: null,
      basis: 'SimilarTickets',
    })

    const user = userEvent.setup()
    renderWithProviders(<NewTicket />, { role: 'Requester' })

    await user.type(screen.getByLabelText('Título'), 'Ponto eletrônico travando')

    const banner = await screen.findByRole('status', {}, { timeout: 2000 })
    expect(banner).toHaveTextContent('Parece ser Rede')
    expect(banner).toHaveTextContent('Pelos chamados parecidos já resolvidos.')
  })
})
