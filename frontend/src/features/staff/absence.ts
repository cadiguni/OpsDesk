import { useMutation, useQueryClient } from '@tanstack/react-query'

import type { StaffOption } from '@/features/tickets/types'
import { api } from '@/lib/api'
import { formatDate, nextDay, startOfDayInSaoPaulo, todayInSaoPaulo } from '@/lib/format'

/**
 * Ausência da equipe (especificação, seção 10.1).
 *
 * A pessoa escolhe o **último dia** fora, que é como se pensa "de férias até o dia 15". A
 * API guarda o instante da volta, exclusivo: a meia-noite de São Paulo do dia seguinte.
 * A conversão nos dois sentidos fica aqui, como a do filtro de período.
 */

/** Instante a mandar à API para o último dia de ausência `yyyy-mm-dd`. */
export function absenceUntilFromLastDay(lastDay: string): string {
  return startOfDayInSaoPaulo(nextDay(lastDay))
}

/** O último dia de ausência, `yyyy-mm-dd`, a partir do instante da volta. */
export function lastDayOfAbsence(absentUntil: string): string {
  return todayInSaoPaulo(new Date(Date.parse(absentUntil) - 1))
}

/** "ausente até 15/12/2026", para os avisos. */
export function describeAbsence(absentUntil: string): string {
  return `ausente até ${formatDate(new Date(Date.parse(absentUntil) - 1).toISOString())}`
}

/** Ausência no nome da opção de responsável: o seletor avisa, mas não impede. */
export function absenceSuffix(person: StaffOption): string {
  return person.absentUntil ? ` — ${describeAbsence(person.absentUntil)}` : ''
}

export async function setAbsence(userId: string, absentUntil: string | null): Promise<StaffOption> {
  const { data } = await api.post<StaffOption>(`/api/staff/${userId}/absence`, { absentUntil })

  return data
}

/**
 * A ausência aparece na lista da equipe, nos seletores de responsável e nos chamados de
 * quem saiu: tudo isso é invalidado junto.
 */
export function useSetAbsence() {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ({ userId, absentUntil }: { userId: string; absentUntil: string | null }) =>
      setAbsence(userId, absentUntil),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['staff'] })
      void queryClient.invalidateQueries({ queryKey: ['tickets'] })
    },
  })
}
