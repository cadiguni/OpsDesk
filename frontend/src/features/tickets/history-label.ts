import {
  ticketPriorityLabels,
  ticketStatusLabels,
  type TicketPriority,
  type TicketStatus,
} from '@/domain/enums'
import type { TicketHistoryEntry } from '@/features/tickets/types'

/**
 * Descreve um evento do histórico em português.
 *
 * O backend guarda o valor cru — `"Open"`, `"InProgress"`, ou um identificador quando o
 * campo é categoria ou responsável. Guardar o identificador em vez do nome é deliberado:
 * nome de categoria pode ser editado depois, e o histórico passaria a mentir. A tradução
 * para algo legível acontece aqui. Nos eventos de responsável o servidor já manda o nome
 * atual da pessoa (`previousValueName`/`newValueName`), resolvido numa consulta só; a
 * categoria continua sem resolver.
 */
export function describeHistoryEntry(entry: TicketHistoryEntry): string {
  const author = entry.changedByName ?? 'Sistema'

  switch (entry.action) {
    case 'Created':
      return `${author} abriu o chamado`

    case 'StatusChanged':
      return `${author} mudou o status de ${statusLabel(entry.previousValue)} para ${statusLabel(entry.newValue)}`

    case 'PriorityChanged':
      return `${author} mudou a prioridade de ${priorityLabel(entry.previousValue)} para ${priorityLabel(entry.newValue)}`

    case 'CategoryChanged':
      return `${author} mudou a categoria`

    case 'TechnicianAssigned':
      if (!entry.newValueName) {
        return `${author} definiu o responsável`
      }
      return entry.previousValueName
        ? `${author} trocou o responsável de ${entry.previousValueName} para ${entry.newValueName}`
        : `${author} definiu ${entry.newValueName} como responsável`

    case 'TechnicianUnassigned':
      return entry.previousValueName
        ? `${author} removeu ${entry.previousValueName} como responsável`
        : `${author} removeu o responsável`

    case 'CommentAdded':
      return `${author} comentou`

    case 'InternalCommentAdded':
      return `${author} registrou um comentário interno`

    case 'Resolved':
      return `${author} marcou como resolvido`

    case 'Closed':
      return `${author} fechou o chamado`

    case 'Cancelled':
      return `${author} cancelou o chamado`

    case 'Reopened':
      return `${author} reabriu o chamado`

    // Sem autor: quem decidiu foi a palavra-chave, guardada em newValue.
    case 'CategoryClassified':
      return entry.newValue
        ? `Categoria definida automaticamente pela palavra-chave “${entry.newValue}”`
        : 'Categoria definida automaticamente'

    // Só a equipe recebe este evento: newValue é o código de um chamado de outra pessoa.
    case 'CategoryClassifiedBySimilarTickets':
      return entry.newValue
        ? `Categoria definida automaticamente pelos chamados parecidos, como ${entry.newValue}`
        : 'Categoria definida automaticamente pelos chamados parecidos'

    // O nome da tag fica gravado no evento: renomear ou excluir a tag depois não muda o
    // que aconteceu. Só a equipe recebe esses eventos.
    case 'TagAdded':
      return `${author} pôs a tag “${entry.newValue ?? '—'}”`

    // Sem autor: quem escolheu foi a regra (especificação, 10.1).
    case 'AutoAssignedByCategory':
      return entry.newValueName
        ? `${entry.newValueName} definido automaticamente como responsável, pelo rodízio da categoria`
        : 'Responsável definido automaticamente, pelo rodízio da categoria'

    case 'AutoAssignedByRotation':
      return entry.newValueName
        ? `${entry.newValueName} definido automaticamente como responsável, pelo rodízio da equipe`
        : 'Responsável definido automaticamente, pelo rodízio da equipe'

    case 'TagRemoved':
      return `${author} tirou a tag “${entry.previousValue ?? '—'}”`
  }
}

function statusLabel(value: string | null): string {
  return value && value in ticketStatusLabels
    ? ticketStatusLabels[value as TicketStatus]
    : (value ?? '—')
}

function priorityLabel(value: string | null): string {
  return value && value in ticketPriorityLabels
    ? ticketPriorityLabels[value as TicketPriority]
    : (value ?? '—')
}
