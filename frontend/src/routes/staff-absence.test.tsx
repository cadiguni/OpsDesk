import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import * as ticketsApi from '@/features/tickets/api'
import { api } from '@/lib/api'
import { StaffAbsence } from '@/routes/staff-absence'
import { renderWithProviders, userOf } from '@/test/render'

vi.mock('@/features/tickets/api')

beforeEach(() => {
  vi.mocked(ticketsApi.listStaff).mockResolvedValue([
    { id: userOf('Technician').id, name: userOf('Technician').name, role: 'Technician', absentUntil: null },
    { id: 'tech-2', name: 'Bruno Técnico', role: 'Technician', absentUntil: '2026-12-16T03:00:00Z' },
  ])
  vi.spyOn(api, 'post').mockReset()
  vi.spyOn(api, 'post').mockResolvedValue({ data: {} })
})

describe('ausências da equipe', () => {
  afterEach(() => {
    vi.useRealTimers()
  })

  it('marca a própria ausência pelo último dia fora, mandando a volta à meia-noite de São Paulo', async () => {
    // O campo não aceita dia passado (min = hoje): fixa o relógio antes do dia digitado.
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-12-10T12:00:00-03:00'))
    const user = userEvent.setup()
    renderWithProviders(<StaffAbsence />, { route: '/ausencias' })

    const mine = await screen.findByRole('region', { name: 'Minha ausência' })
    await user.click(within(mine).getByRole('button', { name: 'Marcar ausência' }))

    const field = within(mine).getByLabelText('Ausente até (último dia fora)')
    await user.type(field, '2026-12-20')
    await user.click(within(mine).getByRole('button', { name: 'Salvar' }))

    expect(api.post).toHaveBeenCalledWith(`/api/staff/${userOf('Technician').id}/absence`, {
      absentUntil: '2026-12-21T00:00:00-03:00',
    })
  })

  it('mostra quem está ausente; o técnico não mexe na ausência dos outros', async () => {
    renderWithProviders(<StaffAbsence />, { route: '/ausencias' })

    const team = await screen.findByRole('region', { name: 'Equipe' })
    expect(within(team).getByText('Bruno Técnico')).toBeInTheDocument()
    expect(within(team).getByText('ausente até 15/12/2026')).toBeInTheDocument()
    expect(within(team).queryByRole('button')).not.toBeInTheDocument()
  })

  it('o administrador encerra a ausência de outra pessoa', async () => {
    const user = userEvent.setup()
    renderWithProviders(<StaffAbsence />, { role: 'Manager', route: '/ausencias' })

    const team = await screen.findByRole('region', { name: 'Equipe' })
    await user.click(within(team).getByRole('button', { name: 'Voltei' }))

    expect(api.post).toHaveBeenCalledWith('/api/staff/tech-2/absence', { absentUntil: null })
  })

  it('o solicitante não tem a tela', () => {
    renderWithProviders(<StaffAbsence />, { role: 'Requester', route: '/ausencias' })

    expect(screen.getByText('Ausências são da equipe de atendimento.')).toBeInTheDocument()
  })
})
