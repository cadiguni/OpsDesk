import { describe, expect, it } from 'vitest'

import { describeHistoryEntry } from '@/features/tickets/history-label'
import type { TicketHistoryEntry } from '@/features/tickets/types'

function entry(overrides: Partial<TicketHistoryEntry>): TicketHistoryEntry {
  return {
    id: '1',
    action: 'TechnicianAssigned',
    previousValue: null,
    newValue: null,
    changedById: 'a',
    changedByName: 'Ana',
    createdAt: '2026-12-03T12:00:00Z',
    ...overrides,
  }
}

describe('describeHistoryEntry — responsável', () => {
  it('diz quem passou a ser o responsável', () => {
    expect(describeHistoryEntry(entry({ newValue: 'b', newValueName: 'Bruno' }))).toBe(
      'Ana definiu Bruno como responsável',
    )
  })

  it('diz de quem para quem na troca', () => {
    expect(
      describeHistoryEntry(entry({ previousValue: 'c', previousValueName: 'Carla', newValue: 'b', newValueName: 'Bruno' })),
    ).toBe('Ana trocou o responsável de Carla para Bruno')
  })

  it('diz quem foi removido', () => {
    expect(
      describeHistoryEntry(entry({ action: 'TechnicianUnassigned', previousValue: 'c', previousValueName: 'Carla' })),
    ).toBe('Ana removeu Carla como responsável')
  })

  it('cai no texto genérico sem o nome', () => {
    expect(describeHistoryEntry(entry({ newValue: 'b' }))).toBe('Ana definiu o responsável')
  })

  it('nomeia o responsável da atribuição automática', () => {
    expect(
      describeHistoryEntry(entry({ action: 'AutoAssignedByCategory', changedByName: null, newValueName: 'Bruno' })),
    ).toBe('Bruno definido automaticamente como responsável, pelo rodízio da categoria')
  })
})
