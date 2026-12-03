import { useEffect, useState, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { AlarmClock, CalendarOff, Search, Tag, UserRound, UserX, X } from 'lucide-react'

import { Pagination } from '@/components/pagination'
import { Button, buttonVariants } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import {
  closedOutStatuses,
  ticketPriorities,
  ticketPriorityLabels,
  ticketStatuses,
  ticketStatusLabels,
  type TicketPriority,
  type TicketStatus,
} from '@/domain/enums'
import { useSession } from '@/features/auth/session-context'
import { useTagSearch } from '@/features/tags/queries'
import { BulkStatusBar } from '@/features/tickets/bulk-status-bar'
import { useFilterCategories, useStaff, useTickets } from '@/features/tickets/queries'
import { TicketCard, TicketCardSkeleton } from '@/features/tickets/ticket-card'
import type { TicketSort } from '@/features/tickets/types'
import { errorMessage } from '@/lib/api'
import { formatDate, nextDay, startOfDayInSaoPaulo } from '@/lib/format'
import { pageSizeOptions } from '@/lib/pagination'
import { useDebouncedValue } from '@/lib/use-debounced-value'
import { cn } from '@/lib/utils'

/** Valor de `status` na URL para "Todos" escolhido de propósito. */
const ALL_STATUSES = 'all'

/** A fila de trabalho: tudo que ainda não terminou. */
const openStatuses: TicketStatus[] = ticketStatuses.filter((value) => !closedOutStatuses.includes(value))

const sortLabels: Record<TicketSort, string> = {
  CreatedAtDescending: 'Mais recentes',
  CreatedAtAscending: 'Mais antigos',
  ResolutionDueAtAscending: 'Prazo mais próximo',
  PriorityDescending: 'Prioridade',
  UpdatedAtDescending: 'Atualizados recentemente',
}

/**
 * Listagem de chamados.
 *
 * Serve tanto a home do usuário (README, 13.3) quanto o painel do técnico (13.6): o que
 * muda entre os dois é o conjunto de chamados, e isso quem decide é o filtro de
 * visibilidade no backend, não esta tela.
 *
 * Os filtros vivem na URL, não em estado local. Assim a página é compartilhável, o botão
 * de voltar do navegador funciona, e recarregar não perde o que a pessoa filtrou.
 */
export function TicketList() {
  const { isStaff, user } = useSession()
  const [params, setParams] = useSearchParams()
  const categories = useFilterCategories(isStaff)
  const staff = useStaff(isStaff)

  const priority = params.getAll('priority') as TicketPriority[]
  const categoryId = params.get('categoryId') ?? undefined
  const search = params.get('search') ?? ''

  // Tag é da equipe: para o solicitante o parâmetro nem vai à API (o servidor o ignoraria).
  const tag = isStaff ? (params.get('tag') ?? '') : ''

  // Para a equipe, a lista abre na fila de trabalho — os chamados em aberto —, e não no
  // arquivo inteiro. O padrão vale só sem status na URL e sem busca: quem procura um
  // código quer achá-lo, esteja ele como estiver. "Todos" vai na URL como `status=all`,
  // para a escolha explícita não se confundir com a ausência de escolha.
  const requestedStatus = params.getAll('status')
  const usingDefaultStatus = isStaff && requestedStatus.length === 0 && !search
  const status: TicketStatus[] = requestedStatus.includes(ALL_STATUSES)
    ? []
    : usingDefaultStatus
      ? openStatuses
      : (requestedStatus as TicketStatus[])
  const unassigned = params.get('unassigned') === 'true'

  // Guardado como `mine=true`, e não com o identificador na URL: a equipe enxerga a fila
  // inteira desde que técnico deixou de ver só o que é dele, e o filtro pessoal virou
  // escolha de quem olha. Assim o mesmo endereço serve a qualquer pessoa da equipe.
  const mine = params.get('mine') === 'true'
  const overdue = params.get('overdue') === 'true'

  // Chamados de quem está de férias, para passar a quem está trabalhando (README, 10.1).
  // Da equipe, como a tag.
  const absentAssignee = isStaff && params.get('absentAssignee') === 'true'

  // Responsável escolhido na lista da equipe. "Meus chamados" continua como atalho, e os
  // dois se excluem: escolher um limpa o outro.
  const assignedTechnicianId = params.get('assignedTechnicianId') ?? undefined

  // Período em datas de calendário (`yyyy-mm-dd`), inclusivas nas duas pontas, que é como
  // a pessoa pensa "de 1 a 15". A conversão para instante — meia-noite de São Paulo, e o
  // fim como início do dia seguinte — acontece só na hora de chamar a API.
  const from = params.get('from') ?? ''
  const to = params.get('to') ?? ''
  // Valor desconhecido na URL (link antigo, digitado à mão) cai no padrão: repassado, o
  // binding do enum respondia 400 e a lista inteira virava mensagem de erro.
  const requestedSort = params.get('sort')
  const sort: TicketSort =
    requestedSort !== null && requestedSort in sortLabels ? (requestedSort as TicketSort) : 'CreatedAtDescending'

  // Mesma ideia para a página: `?page=abc` ia como `NaN` e `?page=0` pedia uma página que
  // não existe.
  const requestedPage = Number(params.get('page') ?? '1')
  const page = Number.isInteger(requestedPage) && requestedPage >= 1 ? requestedPage : 1

  // Fora das opções oferecidas, vale o padrão; o servidor limitaria de qualquer forma.
  const requestedSize = Number(params.get('pageSize'))
  const pageSize = (pageSizeOptions as readonly number[]).includes(requestedSize) ? requestedSize : pageSizeOptions[0]

  const tickets = useTickets({
    status: status.length > 0 ? status : undefined,
    priority: priority.length > 0 ? priority : undefined,
    categoryId,
    assignedTechnicianId: mine ? user?.id : assignedTechnicianId,
    unassigned: unassigned || undefined,
    overdue: overdue || undefined,
    absentAssignee: absentAssignee || undefined,
    search: search || undefined,
    tag: tag || undefined,
    createdFrom: from ? startOfDayInSaoPaulo(from) : undefined,
    createdBefore: to ? startOfDayInSaoPaulo(nextDay(to)) : undefined,
    sort,
    page,
    pageSize,
  })

  // Seleção para a ação em lote, presa aos filtros e à página em que foi feita: trocar
  // qualquer um deles a descarta, sem efeito, porque a chave deixa de bater. Selecionar
  // numa página e aplicar depois de ir para outra agiria sobre chamados fora da vista.
  const view = params.toString()
  const [selection, setSelection] = useState<{ view: string; ids: string[] }>({ view, ids: [] })
  const selectedIds = selection.view === view ? selection.ids : []
  const pageIds = tickets.data?.items.map((ticket) => ticket.id) ?? []
  const allSelected = pageIds.length > 0 && pageIds.every((id) => selectedIds.includes(id))

  function select(ids: string[]) {
    setSelection({ view, ids })
  }

  function toggleSelected(id: string) {
    select(selectedIds.includes(id) ? selectedIds.filter((item) => item !== id) : [...selectedIds, id])
  }

  function update(changes: Record<string, string | string[] | null>) {
    // Atualização funcional, a partir da URL do momento, e não da capturada na
    // renderização. Duas mudanças no mesmo gesto — o `blur` da busca seguido do clique num
    // filtro — partiam da mesma URL antiga, e a segunda apagava a primeira.
    setParams(
      (current) => {
        const next = new URLSearchParams(current)

        for (const [key, value] of Object.entries(changes)) {
          next.delete(key)

          if (Array.isArray(value)) {
            value.forEach((item) => next.append(key, item))
          } else if (value !== null && value !== '') {
            next.set(key, value)
          }
        }

        // Qualquer mudança de filtro volta para a primeira página: manter a página 5
        // depois de filtrar mostraria uma lista vazia sem explicação.
        if (!('page' in changes)) {
          next.delete('page')
        }

        return next
      },
      { replace: true },
    )
  }

  // Página que deixou de existir — o lote fechou a última página da fila, ou a contagem
  // caiu enquanto a pessoa olhava — vai para a última que existe, em vez de mostrar
  // "nenhum chamado encontrado" com chamados de sobra nas páginas anteriores.
  const lastPage = tickets.data?.totalPages ?? 0
  const pageGone = tickets.data !== undefined && !tickets.isPlaceholderData && page > 1 && page > lastPage
  useEffect(() => {
    if (pageGone) {
      update({ page: lastPage > 1 ? String(lastPage) : null })
    }
    // `update` muda a cada renderização e não carrega estado próprio.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pageGone, lastPage])

  /** Status é multisseleção: a fila de trabalho raramente é um status só. */
  function toggleStatus(value: TicketStatus) {
    const next = status.includes(value) ? status.filter((item) => item !== value) : [...status, value]

    // Desmarcar o último é pedir todos; lista vazia na URL voltaria ao padrão.
    update({ status: next.length > 0 ? next : [ALL_STATUSES] })
  }

  const activeFilters = [
    // O padrão não é filtro que a pessoa pôs, e "Limpar tudo" voltaria a ele de qualquer forma.
    ...(usingDefaultStatus ? [] : status).map((value) => ({
      key: `status-${value}`,
      label: ticketStatusLabels[value],
      clear: () => toggleStatus(value),
    })),
    ...priority.map((value) => ({
      key: `priority-${value}`,
      label: ticketPriorityLabels[value],
      clear: () => update({ priority: [] }),
    })),
    ...(categoryId
      ? [
          {
            key: 'category',
            label: categories.data?.find((item) => item.id === categoryId)?.name ?? 'Categoria',
            clear: () => update({ categoryId: null }),
          },
        ]
      : []),
    ...(search ? [{ key: 'search', label: `"${search}"`, clear: () => update({ search: null }) }] : []),
    ...(tag ? [{ key: 'tag', label: `Tag: ${tag}`, clear: () => update({ tag: null }) }] : []),
    ...(mine ? [{ key: 'mine', label: 'Meus chamados', clear: () => update({ mine: null }) }] : []),
    ...(assignedTechnicianId
      ? [
          {
            key: 'assigned',
            label: staff.data?.find((item) => item.id === assignedTechnicianId)?.name ?? 'Responsável',
            clear: () => update({ assignedTechnicianId: null }),
          },
        ]
      : []),
    ...(from || to
      ? [
          {
            key: 'period',
            label: periodLabel(from, to),
            clear: () => update({ from: null, to: null }),
          },
        ]
      : []),
    ...(unassigned
      ? [{ key: 'unassigned', label: 'Sem responsável', clear: () => update({ unassigned: null }) }]
      : []),
    ...(overdue ? [{ key: 'overdue', label: 'Vencidos', clear: () => update({ overdue: null }) }] : []),
    ...(absentAssignee
      ? [{ key: 'absentAssignee', label: 'Responsável ausente', clear: () => update({ absentAssignee: null }) }]
      : []),
  ]

  function clearAll() {
    setParams(new URLSearchParams(), { replace: true })
  }

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-semibold tracking-tight">
            {isStaff ? 'Chamados' : 'Meus chamados'}
          </h1>
          <p className="text-muted-foreground text-sm">
            {tickets.data ? `${tickets.data.totalCount} chamado(s)` : 'Carregando…'}
          </p>
        </div>

        <Link to="/chamados/novo" className={buttonVariants()}>
          Abrir chamado
        </Link>
      </div>

      <div className="space-y-4 rounded-xl border bg-card p-4 shadow-sm">
        {/* Busca e ordenação ficam sempre visíveis: são o que se usa a cada visita. */}
        <div className="flex flex-wrap items-end gap-3">
          <form
            className="relative min-w-60 flex-1"
            onSubmit={(event) => {
              event.preventDefault()
              const field = event.currentTarget.elements.namedItem('search')
              update({ search: field instanceof HTMLInputElement ? field.value : null })
            }}
          >
            <Search
              aria-hidden
              className="text-muted-foreground pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2"
            />
            <Input
              name="search"
              defaultValue={search}
              key={search}
              placeholder="Buscar por código, título ou descrição"
              aria-label="Buscar chamados"
              className="pl-9"
              onBlur={(event) => {
                // Só quando o texto mudou: sem esta conferência, entrar e sair do campo
                // contava como filtrar e mandava a pessoa de volta à primeira página.
                if (event.target.value.trim() !== search.trim()) {
                  update({ search: event.target.value })
                }
              }}
            />
          </form>

          <label className="grid gap-1.5 text-xs font-medium">
            Ordenar por
            <Select value={sort} onChange={(event) => update({ sort: event.target.value })}>
              {Object.entries(sortLabels).map(([value, label]) => (
                <option key={value} value={value}>
                  {label}
                </option>
              ))}
            </Select>
          </label>

          <label className="grid gap-1.5 text-xs font-medium">
            Prioridade
            <Select
              value={priority[0] ?? ''}
              onChange={(event) =>
                update({ priority: event.target.value ? [event.target.value] : [] })
              }
            >
              <option value="">Todas</option>
              {ticketPriorities.map((value) => (
                <option key={value} value={value}>
                  {ticketPriorityLabels[value]}
                </option>
              ))}
            </Select>
          </label>

          <label className="grid gap-1.5 text-xs font-medium">
            Categoria
            <Select
              value={categoryId ?? ''}
              onChange={(event) => update({ categoryId: event.target.value })}
            >
              <option value="">Todas</option>
              {categories.data?.map((category) => (
                <option key={category.id} value={category.id}>
                  {category.isActive ? category.name : `${category.name} (desativada)`}
                </option>
              ))}
            </Select>
          </label>

          {isStaff && (
            <label className="grid gap-1.5 text-xs font-medium">
              Responsável
              <Select
                value={mine ? (user?.id ?? '') : (assignedTechnicianId ?? '')}
                onChange={(event) =>
                  update({ assignedTechnicianId: event.target.value, mine: null, unassigned: null })
                }
              >
                <option value="">Todos</option>
                {staff.data?.map((person) => (
                  <option key={person.id} value={person.id}>
                    {person.name}
                  </option>
                ))}
              </Select>
            </label>
          )}

          {isStaff && <TagFilter value={tag} onChange={(value) => update({ tag: value })} />}

          <label className="grid gap-1.5 text-xs font-medium">
            Aberto de
            <Input
              type="date"
              value={from}
              max={to || undefined}
              onChange={(event) => update({ from: event.target.value })}
            />
          </label>

          <label className="grid gap-1.5 text-xs font-medium">
            até
            <Input
              type="date"
              value={to}
              min={from || undefined}
              onChange={(event) => update({ to: event.target.value })}
            />
          </label>
        </div>

        {/* Status vira faixa de alternadores em vez de select: são sete valores, a
            combinação é comum, e assim o estado do filtro fica visível sem abrir nada. */}
        <div className="flex flex-wrap items-center gap-2" role="group" aria-label="Filtrar por status">
          <FilterChip active={status.length === 0} onClick={() => update({ status: [ALL_STATUSES] })}>
            Todos
          </FilterChip>

          {ticketStatuses.map((value) => (
            <FilterChip
              key={value}
              active={status.includes(value)}
              onClick={() => toggleStatus(value)}
            >
              {ticketStatusLabels[value]}
            </FilterChip>
          ))}

          {/* Sem responsável e vencidos são as duas filas que o painel do técnico usa. */}
          {isStaff && (
            <>
              <span aria-hidden className="bg-border mx-1 h-5 w-px" />

              <FilterChip
                active={mine}
                onClick={() =>
                  update({ mine: mine ? null : 'true', assignedTechnicianId: null, unassigned: null })
                }
              >
                <UserRound className="size-3.5" /> Meus chamados
              </FilterChip>

              <FilterChip
                active={unassigned}
                onClick={() =>
                  update({ unassigned: unassigned ? null : 'true', mine: null, assignedTechnicianId: null })
                }
              >
                <UserX className="size-3.5" /> Sem responsável
              </FilterChip>

              <FilterChip
                active={overdue}
                onClick={() => update({ overdue: overdue ? null : 'true' })}
              >
                <AlarmClock className="size-3.5" /> Vencidos
              </FilterChip>

              <FilterChip
                active={absentAssignee}
                onClick={() =>
                  update({ absentAssignee: absentAssignee ? null : 'true', unassigned: null })
                }
              >
                <CalendarOff className="size-3.5" /> Responsável ausente
              </FilterChip>
            </>
          )}
        </div>

        {activeFilters.length > 0 && (
          <div className="flex flex-wrap items-center gap-2 border-t pt-3 text-xs">
            <span className="text-muted-foreground">Filtros ativos:</span>

            {activeFilters.map((filter) => (
              <button
                key={filter.key}
                type="button"
                onClick={filter.clear}
                className="bg-muted hover:bg-accent flex items-center gap-1 rounded-md px-2 py-1 font-medium"
              >
                {filter.label}
                <X className="size-3" />
                <span className="sr-only">Remover filtro</span>
              </button>
            ))}

            <Button variant="ghost" size="sm" className="ml-auto" onClick={clearAll}>
              Limpar tudo
            </Button>
          </div>
        )}
      </div>

      {tickets.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(tickets.error, 'Não foi possível carregar os chamados.')}
        </p>
      )}

      {tickets.isPending && (
        <div className="grid gap-3 lg:grid-cols-2">
          {Array.from({ length: 6 }, (_, index) => (
            <TicketCardSkeleton key={index} />
          ))}
        </div>
      )}

      {tickets.data?.items.length === 0 && (
        <div className="text-muted-foreground rounded-xl border border-dashed p-10 text-center text-sm">
          <p>Nenhum chamado encontrado com esses filtros.</p>
          {activeFilters.length > 0 && (
            <Button variant="outline" size="sm" className="mt-3" onClick={clearAll}>
              Limpar filtros
            </Button>
          )}
        </div>
      )}

      {tickets.data && tickets.data.items.length > 0 && (
        <div
          className={cn(
            'grid gap-3 lg:grid-cols-2',
            // Enquanto a próxima página carrega, a atual continua na tela; o esmaecido
            // avisa que o conteúdo está desatualizado sem tirar nada do lugar.
            tickets.isPlaceholderData && 'opacity-60',
          )}
        >
          {isStaff && (
            <label className="text-muted-foreground flex items-center gap-2 text-sm lg:col-span-2">
              <input
                type="checkbox"
                className="accent-primary size-4"
                checked={allSelected}
                ref={(element) => {
                  if (element) {
                    element.indeterminate = !allSelected && selectedIds.length > 0
                  }
                }}
                onChange={() => select(allSelected ? [] : pageIds)}
              />
              Selecionar todos desta página
            </label>
          )}

          {tickets.data.items.map((ticket) =>
            isStaff ? (
              <div key={ticket.id} className="flex items-stretch gap-2">
                {/* Fora do cartão, que é um link inteiro: controle dentro de link é ambíguo
                    para teclado e leitor de tela, e o clique abriria o chamado. */}
                <input
                  type="checkbox"
                  aria-label={`Selecionar ${ticket.code}`}
                  className="accent-primary mt-4 size-4 shrink-0 self-start"
                  checked={selectedIds.includes(ticket.id)}
                  onChange={() => toggleSelected(ticket.id)}
                />
                <div className="min-w-0 flex-1">
                  <TicketCard
                    ticket={ticket}
                    showRequester
                    canAssign
                    showUpdatedAt={sort === 'UpdatedAtDescending'}
                  />
                </div>
              </div>
            ) : (
              <TicketCard
                key={ticket.id}
                ticket={ticket}
                showRequester={false}
                showUpdatedAt={sort === 'UpdatedAtDescending'}
              />
            ),
          )}
        </div>
      )}

      {isStaff && <BulkStatusBar selectedIds={selectedIds} onClear={() => select([])} onDone={select} />}

      {tickets.data && (
        <Pagination
          page={tickets.data.page}
          totalPages={tickets.data.totalPages}
          totalCount={tickets.data.totalCount}
          noun={['chamado', 'chamados']}
          onPageChange={(next) => update({ page: String(next) })}
          pageSize={pageSize}
          onPageSizeChange={(next) => update({ pageSize: next === pageSizeOptions[0] ? null : String(next) })}
        />
      )}
    </div>
  )
}

/**
 * Filtro por tag, com as tags existentes como sugestão. Campo de texto e não select: a
 * lista de tags cresce sem limite, e a busca do servidor já compara sem caixa nem acento.
 * Aplica ao confirmar ou ao sair do campo, como a busca, para não filtrar a cada letra.
 */
function TagFilter({ value, onChange }: { value: string; onChange: (value: string) => void }) {
  const [draft, setDraft] = useState(value)
  const [previous, setPrevious] = useState(value)
  const options = useTagSearch(useDebouncedValue(draft.trim(), 250), true)

  // A URL mudou por fora (limpar filtros, clique numa tag do cartão): o campo acompanha.
  if (previous !== value) {
    setPrevious(value)
    setDraft(value)
  }

  function apply() {
    if (draft.trim() !== value) {
      onChange(draft.trim())
    }
  }

  return (
    <form
      className="grid gap-1.5 text-xs font-medium"
      onSubmit={(event) => {
        event.preventDefault()
        apply()
      }}
    >
      <label htmlFor="ticket-tag-filter" className="flex items-center gap-1">
        <Tag aria-hidden className="size-3" /> Tag
      </label>
      <Input
        id="ticket-tag-filter"
        list="ticket-tag-options"
        value={draft}
        placeholder="Qualquer"
        className="w-40"
        onChange={(event) => setDraft(event.target.value)}
        onBlur={apply}
      />
      <datalist id="ticket-tag-options">
        {options.data?.map((option) => (
          <option key={option.id} value={option.name} />
        ))}
      </datalist>
    </form>
  )
}

/** Rótulo do período no resumo de filtros ativos. */
function periodLabel(from: string, to: string): string {
  // As datas vêm como `yyyy-mm-dd`; formatadas pelo meio-dia de São Paulo, não há risco
  // de o fuso do navegador empurrar o rótulo para o dia anterior.
  const show = (day: string) => formatDate(startOfDayInSaoPaulo(day).replace('T00:00:00', 'T12:00:00'))

  if (from && to) {
    return `${show(from)} a ${show(to)}`
  }

  return from ? `A partir de ${show(from)}` : `Até ${show(to)}`
}

function FilterChip({
  active,
  onClick,
  children,
}: {
  active: boolean
  onClick: () => void
  children: ReactNode
}) {
  return (
    <button
      type="button"
      aria-pressed={active}
      onClick={onClick}
      className={cn(
        'flex items-center gap-1.5 rounded-full border px-3 py-1 text-xs font-medium transition-colors',
        'focus-visible:ring-ring/50 focus-visible:ring-[3px] focus-visible:outline-none',
        active
          ? 'border-primary bg-primary/10 text-primary'
          : 'text-muted-foreground hover:bg-accent hover:text-foreground',
      )}
    >
      {children}
    </button>
  )
}
