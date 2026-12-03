import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import * as ticketsApi from '@/features/tickets/api'
import type { TicketQuery } from '@/features/tickets/types'
import type { TicketPriority, TicketStatus } from '@/domain/enums'

const keys = {
  all: ['tickets'] as const,
  // `lists` é o prefixo de todas as listagens. Invalidar com `list({})` não
  // funcionaria: a correspondência é por prefixo, e o objeto de filtros vazio não é
  // prefixo de um objeto com filtros preenchidos.
  lists: ['tickets', 'list'] as const,
  list: (query: TicketQuery) => ['tickets', 'list', query] as const,
  detail: (id: string) => ['tickets', 'detail', id] as const,
  categories: ['categories'] as const,
  comments: (id: string) => ['tickets', 'comments', id] as const,
  history: (id: string) => ['tickets', 'history', id] as const,
  attachments: (id: string) => ['tickets', 'attachments', id] as const,
  staff: ['staff'] as const,
  users: (search: string) => ['users', search] as const,
  dashboard: ['dashboard'] as const,
}

export function useTickets(query: TicketQuery) {
  return useQuery({
    queryKey: keys.list(query),
    queryFn: () => ticketsApi.listTickets(query),

    // Mantém a página anterior visível enquanto a próxima carrega, em vez de piscar
    // vazio a cada troca de filtro ou de página.
    placeholderData: (previous) => previous,
  })
}

export function useTicket(id: string) {
  return useQuery({
    queryKey: keys.detail(id),
    queryFn: () => ticketsApi.getTicket(id),
  })
}

/**
 * Categorias do filtro da lista. Para a equipe, inclui as desativadas: chamado numa
 * categoria desativada continua existindo e precisa ser encontrável.
 */
export function useFilterCategories(includeInactive: boolean) {
  return useQuery({
    queryKey: [...keys.categories, 'filter', includeInactive],
    queryFn: () => ticketsApi.listCategories(includeInactive),
    staleTime: 10 * 60 * 1000,
  })
}

export function useCategories() {
  return useQuery({
    queryKey: keys.categories,
    queryFn: () => ticketsApi.listCategories(),

    // Categorias mudam raramente e são dado de referência.
    staleTime: 10 * 60 * 1000,
  })
}

/**
 * Sugestão de categoria para a abertura. Os textos já chegam com debounce de quem chama;
 * abaixo de quatro letras no título não há o que classificar.
 */
export function useCategorySuggestion(title: string, description: string) {
  const enabled = title.trim().length >= 4

  return useQuery({
    queryKey: [...keys.categories, 'suggestion', title.trim(), description.trim()],
    queryFn: () => ticketsApi.suggestCategory(title.trim(), description.trim()),
    enabled,
    staleTime: 60 * 1000,

    // Enquanto a próxima sugestão carrega, a anterior continua na tela em vez de piscar.
    placeholderData: (previous) => previous,
  })
}

export function useCreateTicket() {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ticketsApi.createTicket,
    onSuccess: () => {
      // A listagem tem contagem e paginação vindas do servidor; recalcular no cliente
      // daria divergência. Invalidar e deixar o servidor responder é mais simples e
      // sempre correto.
      void queryClient.invalidateQueries({ queryKey: keys.all })
    },
  })
}

export function useComments(ticketId: string) {
  return useQuery({
    queryKey: keys.comments(ticketId),
    queryFn: () => ticketsApi.listComments(ticketId),
  })
}

export function useHistory(ticketId: string) {
  return useQuery({
    queryKey: keys.history(ticketId),
    queryFn: () => ticketsApi.listHistory(ticketId),
  })
}

export function useAttachments(ticketId: string) {
  return useQuery({
    queryKey: keys.attachments(ticketId),
    queryFn: () => ticketsApi.listAttachments(ticketId),
  })
}

export function useStaff(enabled: boolean) {
  return useQuery({
    queryKey: keys.staff,
    queryFn: ticketsApi.listStaff,

    // Só técnico e gestor podem chamar /api/staff. Sem isto, a tela do solicitante
    // dispararia uma requisição que volta 403 e sujaria o console sem motivo.
    enabled,
    staleTime: 10 * 60 * 1000,
  })
}

/**
 * Usuários ativos, para o seletor de solicitante.
 *
 * Restrito à equipe pela mesma razão do /api/staff: solicitante não enumera colegas, e a
 * rota devolve 403 para ele.
 */
export function useUsers(enabled: boolean, search = '') {
  return useQuery({
    queryKey: keys.users(search),
    queryFn: () => ticketsApi.listUsers(search || undefined),
    enabled,
    staleTime: 5 * 60 * 1000,
  })
}

export function useDashboardPeriod(from: string, before: string) {
  return useQuery({
    queryKey: ['dashboard', 'period', from, before],
    queryFn: () => ticketsApi.getDashboardPeriod(from, before),
    placeholderData: (previous) => previous,
  })
}

export function useDashboard() {
  return useQuery({
    queryKey: keys.dashboard,
    queryFn: ticketsApi.getDashboard,
  })
}

export function useAddComment(ticketId: string) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (input: {
      content: string
      isInternal: boolean
      closeTicket?: boolean
      attachmentIds?: string[]
    }) => ticketsApi.addComment(ticketId, input),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: keys.attachments(ticketId) })
      // O comentário público da equipe pode ter encerrado o SLA de resposta e gerou
      // histórico, então o detalhe e o histórico também saem do cache.
      void queryClient.invalidateQueries({ queryKey: keys.comments(ticketId) })
      void queryClient.invalidateQueries({ queryKey: keys.history(ticketId) })
      void queryClient.invalidateQueries({ queryKey: keys.detail(ticketId) })
      void queryClient.invalidateQueries({ queryKey: keys.lists })
      void queryClient.invalidateQueries({ queryKey: keys.dashboard })
    },
  })
}

export function useChangeStatus(ticketId: string) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (status: TicketStatus) => ticketsApi.changeStatus(ticketId, status),
    onSuccess: (ticket) => {
      // A resposta já é o chamado atualizado: aproveitamos em vez de refazer a consulta.
      queryClient.setQueryData(keys.detail(ticketId), ticket)
      void queryClient.invalidateQueries({ queryKey: keys.history(ticketId) })
      void queryClient.invalidateQueries({ queryKey: keys.lists })
      void queryClient.invalidateQueries({ queryKey: keys.dashboard })
    },
  })
}

/** A mesma mudança de status em vários chamados, da lista. */
export function useBulkChangeStatus() {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ({ ticketIds, status }: { ticketIds: string[]; status: TicketStatus }) =>
      ticketsApi.bulkChangeStatus(ticketIds, status),
    onSuccess: () => {
      // O prefixo `tickets` cobre listas, detalhes e históricos dos chamados que mudaram.
      void queryClient.invalidateQueries({ queryKey: keys.all })
      void queryClient.invalidateQueries({ queryKey: keys.dashboard })
    },
  })
}

export function useChangeClassification(ticketId: string) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (input: { priority?: TicketPriority; categoryId?: string }) =>
      ticketsApi.changeClassification(ticketId, input),
    onSuccess: (ticket) => {
      queryClient.setQueryData(keys.detail(ticketId), ticket)
      void queryClient.invalidateQueries({ queryKey: keys.history(ticketId) })
      void queryClient.invalidateQueries({ queryKey: keys.lists })

      // Prioridade e categoria são dois eixos do dashboard, e a prioridade ainda mexe no
      // prazo — o que muda a contagem de vencidos.
      void queryClient.invalidateQueries({ queryKey: keys.dashboard })
    },
  })
}

export function useAssign(ticketId: string) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (technicianId: string | null) => ticketsApi.assign(ticketId, technicianId),
    onSuccess: (ticket) => {
      queryClient.setQueryData(keys.detail(ticketId), ticket)

      void queryClient.invalidateQueries({ queryKey: keys.history(ticketId) })
      void queryClient.invalidateQueries({ queryKey: keys.lists })
      void queryClient.invalidateQueries({ queryKey: keys.dashboard })
    },
  })
}
