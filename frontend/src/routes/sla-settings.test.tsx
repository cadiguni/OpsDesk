import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import * as settingsApi from '@/features/settings/api'
import { SlaSettingsPage } from '@/routes/sla-settings'
import { renderWithProviders } from '@/test/render'

vi.mock('@/features/settings/api', async (original) => ({
  ...(await original<typeof settingsApi>()),
  getSlaPolicies: vi.fn(),
  updateSlaPolicies: vi.fn(),
}))

const policies: settingsApi.SlaPolicy[] = [
  { priority: 'Low', responseHours: 24, resolutionHours: 50 },
  { priority: 'Medium', responseHours: 8, resolutionHours: 30 },
  { priority: 'High', responseHours: 4, resolutionHours: 10 },
  { priority: 'Critical', responseHours: 1, resolutionHours: 4 },
]

beforeEach(() => {
  vi.mocked(settingsApi.getSlaPolicies).mockResolvedValue(policies)
  vi.mocked(settingsApi.updateSlaPolicies).mockImplementation(async (saved) => saved)
})

describe('tabela de SLA', () => {
  it('mostra as horas úteis com o equivalente em dias e grava a mudança', async () => {
    const user = userEvent.setup()
    renderWithProviders(<SlaSettingsPage />, { role: 'Manager', route: '/configuracoes/sla' })

    const resolution = await screen.findByLabelText('Resolução, prioridade Média')
    expect(resolution).toHaveValue(30)
    expect(screen.getByText('≈ 3 dias úteis')).toBeInTheDocument()

    await user.clear(resolution)
    await user.type(resolution, '40')
    await user.click(screen.getByRole('button', { name: 'Salvar' }))

    expect(vi.mocked(settingsApi.updateSlaPolicies).mock.lastCall?.[0]).toContainEqual({
      priority: 'Medium',
      responseHours: 8,
      resolutionHours: 40,
    })
    expect(await screen.findByRole('status')).toHaveTextContent('Valem para os próximos chamados')
  })

  it('não deixa salvar resolução menor que resposta', async () => {
    const user = userEvent.setup()
    renderWithProviders(<SlaSettingsPage />, { role: 'Manager', route: '/configuracoes/sla' })

    const response = await screen.findByLabelText('Resposta, prioridade Crítica')
    await user.clear(response)
    await user.type(response, '6')

    expect(screen.getByRole('alert')).toHaveTextContent('Prioridade Crítica')
    expect(screen.getByRole('button', { name: 'Salvar' })).toBeDisabled()
  })

  it('técnico não vê a tabela', () => {
    renderWithProviders(<SlaSettingsPage />, { role: 'Technician', route: '/configuracoes/sla' })

    expect(screen.getByText('Apenas administradores alteram as configurações.')).toBeInTheDocument()
    expect(settingsApi.getSlaPolicies).not.toHaveBeenCalled()
  })
})
