import type { ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { CalendarOff, CircleUser, Clock, Folder, History, Tag, UserRound } from 'lucide-react'

import { TicketPriorityBadge, TicketStatusBadge } from '@/components/ticket-badges'
import { slaMeasuredSources, type TicketPriority } from '@/domain/enums'
import { useSession } from '@/features/auth/session-context'
import { absenceSuffix, describeAbsence } from '@/features/staff/absence'
import { useAssign, useStaff } from '@/features/tickets/queries'
import { deadlineToneClasses, describeDeadline } from '@/features/tickets/sla-view'
import type { TicketListItem } from '@/features/tickets/types'
import { errorMessage } from '@/lib/api'
import { formatDateTime } from '@/lib/format'
import { cn } from '@/lib/utils'

/**
 * Cartão de chamado da listagem.
 *
 * A hierarquia segue a ordem em que a equipe lê a fila: primeiro o que é (título e
 * código), depois em que pé está (status e prioridade), depois de quem é, e por último o
 * prazo. A faixa colorida à esquerda repete a prioridade em posição fixa, para que uma
 * coluna de cartões possa ser varrida pela borda sem ler texto — o rótulo continua
 * escrito no badge, porque cor sozinha não é informação acessível.
 *
 * O cartão inteiro abre o chamado. Alvo grande funciona melhor no toque e evita a dúvida
 * de onde clicar quando há título e código lado a lado. O link é o título, esticado sobre
 * o cartão por um `::after`, e não um `<a>` em volta de tudo: assim o seletor de
 * responsável pode morar no cartão sem ficar aninhado num link — controle dentro de link
 * é ambíguo para teclado e leitor de tela, e o clique abriria o chamado.
 */

const priorityAccent: Record<TicketPriority, string> = {
  Low: 'bg-priority-low',
  Medium: 'bg-priority-medium',
  High: 'bg-priority-high',
  Critical: 'bg-priority-critical',
}

export function TicketCard({
  ticket,
  showRequester,
  canAssign = false,
  showUpdatedAt = false,
  selection,
}: {
  ticket: TicketListItem
  showRequester: boolean
  /** Equipe: o responsável vira seletor, para assumir ou encaminhar sem abrir o chamado. */
  canAssign?: boolean
  /**
   * Mostra a última atualização em vez da abertura. É o que a lista usa ao ordenar por
   * "atualizados recentemente": com a data de abertura no cartão, a ordem parecia aleatória.
   */
  showUpdatedAt?: boolean
  /**
   * Equipe: caixa de seleção da mudança em lote, na primeira linha, antes do código. Fica
   * acima do link esticado, como o seletor de responsável, para marcar sem abrir o chamado.
   */
  selection?: { checked: boolean; onToggle: () => void }
}) {
  const response = describeDeadline(ticket.slaResponseDueAt, ticket.firstRespondedAt, 'respondido')
  const resolution = describeDeadline(ticket.slaResolutionDueAt, ticket.resolvedAt, 'resolvido')

  // Chamado encerrado sai dos indicadores de SLA (especificação, seção 8): mostrar "vencido"
  // num chamado cancelado seria cobrança de um prazo que ninguém deve mais perseguir. O
  // importado também: o prazo do OpsDesk não existia quando ele foi atendido.
  const tracksSla =
    ticket.status !== 'Cancelled' &&
    ticket.status !== 'Closed' &&
    slaMeasuredSources.includes(ticket.source)

  return (
    <div
      className={cn(
        'group relative flex h-full gap-4 overflow-hidden rounded-xl border bg-card p-4 pl-5 shadow-sm',
        'transition-colors hover:border-primary/40 hover:bg-accent/40',
        'has-[a:focus-visible]:ring-ring/50 has-[a:focus-visible]:ring-[3px]',
        selection?.checked && 'border-primary/60 bg-primary/5',
      )}
    >
      <span
        aria-hidden
        className={cn('absolute inset-y-0 left-0 w-1.5', priorityAccent[ticket.priority])}
      />

      {/* Coluna com o rodapé de SLA preso embaixo: na grade, cartões vizinhos ficam com a
          mesma altura e as mesmas linhas no mesmo lugar, seja o título curto ou longo. */}
      <div className="flex min-w-0 flex-1 flex-col gap-3">
        <div className="space-y-1">
          {/* Código e selos dividem a primeira linha. Ao lado do título, os selos desciam
              ou não conforme o tamanho dele, e cada cartão saía num formato. */}
          <div className="flex items-center justify-between gap-3">
            <div className="flex min-w-0 items-center gap-2.5">
              {selection && (
                <input
                  type="checkbox"
                  aria-label={`Selecionar ${ticket.code}`}
                  className="accent-primary relative z-10 size-4 shrink-0 cursor-pointer"
                  checked={selection.checked}
                  onChange={selection.onToggle}
                />
              )}
              <p className="text-muted-foreground font-mono text-xs">{ticket.code}</p>
            </div>
            <div className="flex shrink-0 items-center gap-1.5">
              <TicketStatusBadge status={ticket.status} />
              <TicketPriorityBadge priority={ticket.priority} />
            </div>
          </div>

          {/* Duas linhas no máximo; o título inteiro fica na dica e no detalhe. */}
          <h2 title={ticket.title} className="line-clamp-2 leading-snug font-medium break-words group-hover:underline">
            <Link
              to={`/chamados/${ticket.id}`}
              className="after:absolute after:inset-0 after:content-[''] focus-visible:outline-none"
            >
              {ticket.title}
            </Link>
          </h2>
        </div>

        <div className="text-muted-foreground flex flex-wrap items-center gap-x-4 gap-y-1.5 text-xs">
          <Meta icon={<Folder className="size-3.5" />}>{ticket.categoryName}</Meta>

          {showRequester && (
            <Meta icon={<CircleUser className="size-3.5" />}>{ticket.requesterName}</Meta>
          )}

          {canAssign ? (
            <AssigneeSelect ticket={ticket} />
          ) : (
            <Meta icon={<UserRound className="size-3.5" />}>
              {ticket.assignedTechnicianName ?? (
                <span className="text-sla-due-soon font-medium">Sem responsável</span>
              )}
            </Meta>
          )}

          {/* Responsável de férias: a equipe passa o chamado a quem está trabalhando
              (especificação, 10.1). Só a equipe recebe a data. */}
          {ticket.assignedTechnicianAbsentUntil && (
            <span className="text-sla-due-soon flex items-center gap-1 font-medium">
              <CalendarOff aria-hidden className="size-3.5" />
              Responsável {describeAbsence(ticket.assignedTechnicianAbsentUntil)}
            </span>
          )}

          {showUpdatedAt ? (
            <Meta icon={<History className="size-3.5" />}>
              <span title="Última atualização">Atualizado {formatDateTime(ticket.updatedAt)}</span>
            </Meta>
          ) : (
            <Meta icon={<Clock className="size-3.5" />}>
              <span title="Aberto em">{formatDateTime(ticket.createdAt)}</span>
            </Meta>
          )}
        </div>

        {/* A lista só traz tags para a equipe; para o solicitante vem vazia. Cada tag é um
            atalho para o filtro, acima do link esticado do cartão como o seletor. */}
        {ticket.tags.length > 0 && (
          <ul aria-label="Tags" className="relative z-10 flex flex-wrap gap-1.5">
            {ticket.tags.map((tag) => (
              <li key={tag.id}>
                <Link
                  to={`/chamados?tag=${encodeURIComponent(tag.name)}`}
                  title={`Ver chamados com a tag ${tag.name}`}
                  className="bg-muted text-muted-foreground hover:bg-accent hover:text-foreground inline-flex items-center gap-1 rounded-md px-1.5 py-0.5 text-xs"
                >
                  <Tag aria-hidden className="size-3" />
                  {tag.name}
                </Link>
              </li>
            ))}
          </ul>
        )}

        {tracksSla && (
          <div className="mt-auto flex flex-wrap items-center gap-x-4 gap-y-1 border-t pt-2.5 text-xs">
            <span className="text-muted-foreground">
              Resposta{' '}
              <span className={deadlineToneClasses[response.tone]}>{response.short}</span>
            </span>
            <span className="text-muted-foreground">
              Resolução{' '}
              <span className={deadlineToneClasses[resolution.tone]}>{resolution.short}</span>
            </span>
          </div>
        )}
      </div>
    </div>
  )
}

/**
 * Responsável editável direto no cartão.
 *
 * Select nativo, como o do detalhe: teclado, leitor de tela e celular sem código nosso. A
 * própria pessoa vem primeiro, como "Eu", porque assumir é o gesto mais frequente da fila.
 * Fica acima do link esticado (`relative z-10`), senão o clique abriria o chamado.
 */
function AssigneeSelect({ ticket }: { ticket: TicketListItem }) {
  const { user } = useSession()
  const staff = useStaff(true)
  const assign = useAssign(ticket.id)

  const current = ticket.assignedTechnicianId ?? ''
  const me = staff.data?.find((person) => person.id === user?.id)
  const others = staff.data?.filter((person) => person.id !== user?.id) ?? []

  // Responsável que saiu da lista da equipe (desativado ou rebaixado) continua no chamado.
  // Sem esta opção o navegador mostraria "Sem responsável" como se fosse o atual.
  const missingCurrent =
    current !== '' && staff.data !== undefined && !staff.data.some((person) => person.id === current)

  return (
    <span className="relative z-10 flex min-w-0 items-center gap-1.5">
      <UserRound aria-hidden className="size-3.5 shrink-0" />
      <select
        aria-label={`Responsável por ${ticket.code}`}
        value={current}
        disabled={assign.isPending || staff.isPending}
        onChange={(event) => assign.mutate(event.target.value || null)}
        className={cn(
          '-ml-1 max-w-48 min-w-0 cursor-pointer truncate rounded-md border border-transparent bg-transparent px-1 py-0.5',
          'hover:border-input hover:bg-background',
          'focus-visible:border-ring focus-visible:ring-ring/50 focus-visible:ring-[3px] focus-visible:outline-none',
          'disabled:cursor-wait disabled:opacity-60',
          current === '' && 'text-sla-due-soon font-medium',
        )}
      >
        <option value="">Sem responsável</option>
        {me && <option value={me.id}>Eu ({me.name}){absenceSuffix(me)}</option>}
        {missingCurrent && (
          <option value={current} disabled>
            {ticket.assignedTechnicianName ?? 'Responsável atual'}
          </option>
        )}
        {others.map((person) => (
          <option key={person.id} value={person.id}>
            {person.name}
            {absenceSuffix(person)}
          </option>
        ))}
      </select>

      {assign.isError && (
        <span role="alert" className="text-destructive">
          {errorMessage(assign.error, 'Não foi possível alterar o responsável.')}
        </span>
      )}
    </span>
  )
}

function Meta({ icon, children }: { icon: ReactNode; children: ReactNode }) {
  return (
    <span className="flex min-w-0 items-center gap-1.5">
      {icon}
      <span className="truncate">{children}</span>
    </span>
  )
}

/** Placeholder com a mesma altura do cartão, para a lista não pular ao carregar. */
export function TicketCardSkeleton() {
  return (
    <div className="flex h-[8.5rem] animate-pulse gap-4 rounded-xl border bg-card p-4 pl-5 shadow-sm">
      <div className="flex-1 space-y-3">
        <div className="bg-muted h-3 w-24 rounded" />
        <div className="bg-muted h-4 w-2/3 rounded" />
        <div className="bg-muted h-3 w-1/2 rounded" />
      </div>
    </div>
  )
}
