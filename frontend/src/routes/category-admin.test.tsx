import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import * as categoriesApi from '@/features/categories/api'
import type { ManagedCategory } from '@/features/categories/api'
import { CategoryAdmin } from '@/routes/category-admin'
import { renderWithProviders } from '@/test/render'

vi.mock('@/features/categories/api')

const printer: ManagedCategory = {
  id: 'category-impressora',
  name: 'Impressora',
  description: 'Fila de impressão, driver e suprimentos',
  keywords: ['impressora*', 'toner'],
  isActive: true,
  createdAt: '2026-09-01T12:00:00Z',
  openTickets: 3,
  totalTickets: 10,
  classification: { classified: 4, reclassified: 1 },
}

beforeEach(() => {
  vi.mocked(categoriesApi.listManagedCategories).mockResolvedValue({
    items: [printer],
    page: 1,
    pageSize: 25,
    totalCount: 1,
    totalPages: 1,
    hasNextPage: false,
  })
  vi.mocked(categoriesApi.updateCategory).mockReset()
  vi.mocked(categoriesApi.updateCategory).mockResolvedValue(printer)
})

describe('palavras-chave na administração de categorias', () => {
  it('mostra as palavras-chave e o acerto da classificação', async () => {
    renderWithProviders(<CategoryAdmin />, { role: 'Manager' })

    const keywords = await screen.findByRole('list', { name: 'Palavras-chave de Impressora' })
    expect(within(keywords).getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'impressora*',
      'toner',
    ])

    expect(
      screen.getByText(/4 classificado\(s\) automaticamente, 1 reclassificado\(s\) pela equipe \(75% de acerto\)/),
    ).toBeInTheDocument()
  })

  it('edita as palavras-chave separadas por vírgula ou linha', async () => {
    const user = userEvent.setup()
    renderWithProviders(<CategoryAdmin />, { role: 'Manager' })

    await user.click(await screen.findByRole('button', { name: 'Editar' }))

    const field = screen.getByLabelText('Palavras-chave')
    expect(field).toHaveValue('impressora*, toner')

    await user.clear(field)
    await user.type(field, 'impressora*, toner,{Enter}scanner, ')
    await user.click(screen.getByRole('button', { name: 'Salvar' }))

    expect(categoriesApi.updateCategory).toHaveBeenCalledWith(printer.id, {
      name: 'Impressora',
      description: 'Fila de impressão, driver e suprimentos',
      keywords: ['impressora*', 'toner', 'scanner'],
    })
  })

  it('recusa palavra-chave longa demais antes de enviar', async () => {
    const user = userEvent.setup()
    renderWithProviders(<CategoryAdmin />, { role: 'Manager' })

    await user.click(await screen.findByRole('button', { name: 'Editar' }))
    await user.type(screen.getByLabelText('Palavras-chave'), `, ${'x'.repeat(61)}`)
    await user.click(screen.getByRole('button', { name: 'Salvar' }))

    expect(
      await screen.findByText('Cada palavra-chave pode ter no máximo 60 caracteres.'),
    ).toBeInTheDocument()
    expect(categoriesApi.updateCategory).not.toHaveBeenCalled()
  })
})
