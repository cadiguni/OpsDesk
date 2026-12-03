import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import * as categoriesApi from '@/features/categories/api'
import * as ticketsApi from '@/features/tickets/api'
import type { ManagedCategory } from '@/features/categories/api'
import { CategoryAdmin } from '@/routes/category-admin'
import { renderWithProviders } from '@/test/render'

vi.mock('@/features/categories/api')
vi.mock('@/features/tickets/api')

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
  assignees: [{ id: 'tech-1', name: 'Ana Técnica' }],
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
  vi.mocked(ticketsApi.listStaff).mockResolvedValue([
    { id: 'tech-1', name: 'Ana Técnica', role: 'Technician', absentUntil: null },
    { id: 'tech-2', name: 'Bruno Técnico', role: 'Technician', absentUntil: '2026-12-16T03:00:00Z' },
  ])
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
      assigneeIds: ['tech-1'],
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

describe('responsáveis da categoria', () => {
  it('mostra quem recebe os chamados da categoria', async () => {
    renderWithProviders(<CategoryAdmin />, { role: 'Manager' })

    expect(await screen.findByText('Responsáveis: Ana Técnica')).toBeInTheDocument()
  })

  it('marca e desmarca responsáveis, avisando quem está ausente', async () => {
    const user = userEvent.setup()
    renderWithProviders(<CategoryAdmin />, { role: 'Manager' })

    await user.click(await screen.findByRole('button', { name: 'Editar' }))

    const ana = await screen.findByRole('checkbox', { name: 'Ana Técnica' })
    const bruno = screen.getByRole('checkbox', { name: /Bruno Técnico/ })
    expect(ana).toBeChecked()
    expect(bruno).not.toBeChecked()
    expect(screen.getByText('(ausente até 15/12/2026)')).toBeInTheDocument()

    await user.click(ana)
    await user.click(bruno)
    await user.click(screen.getByRole('button', { name: 'Salvar' }))

    expect(vi.mocked(categoriesApi.updateCategory).mock.calls[0]?.[1]).toMatchObject({ assigneeIds: ['tech-2'] })
  })
})
