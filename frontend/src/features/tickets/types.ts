import type { TagItem } from '@/features/tags/api'
import type { TicketPriority, TicketSource, TicketStatus, UserRole } from '@/domain/enums'

export type TicketListItem = {
  id: string
  code: string
  title: string
  status: TicketStatus
  priority: TicketPriority
  categoryName: string
  requesterName: string
  assignedTechnicianId: string | null
  assignedTechnicianName: string | null
  createdAt: string
  slaResponseDueAt: string
  slaResolutionDueAt: string
  firstRespondedAt: string | null
  resolvedAt: string | null
  updatedAt: string
  source: TicketSource
  /** Só para a equipe; para o solicitante vem sempre vazia. */
  tags: TagItem[]
  /** O responsável está ausente até este instante. Só para a equipe. */
  assignedTechnicianAbsentUntil?: string | null
}

export type TicketDetail = {
  id: string
  code: string
  title: string
  description: string
  status: TicketStatus
  priority: TicketPriority
  source: TicketSource
  categoryId: string
  categoryName: string
  requesterId: string
  requesterName: string
  assignedTechnicianId: string | null
  assignedTechnicianName: string | null
  createdAt: string
  updatedAt: string
  slaResponseDueAt: string
  slaResolutionDueAt: string
  firstRespondedAt: string | null
  resolvedAt: string | null
  closedAt: string | null
  slaPaused: boolean
  slaPausedBusinessMinutes: number
  allowedNextStatuses: TicketStatus[]
  /** Fechado: até quando ainda pode ser reaberto. Nulo nos demais status. */
  reopenableUntil: string | null
  /** O responsável está ausente até este instante. Só para a equipe. */
  assignedTechnicianAbsentUntil?: string | null
}

export type CategoryOption = {
  id: string
  name: string
  description: string | null
  /** Falso só quando a equipe pede as desativadas, para o filtro da lista. */
  isActive: boolean
}

/** A categoria que as palavras-chave apontam para o que já foi escrito (especificação, seção 7.1). */
export type CategorySuggestion = {
  categoryId: string
  categoryName: string
  /** A palavra-chave que decidiu, como o administrador a escreveu. Nula pelos parecidos. */
  keyword: string | null
  /** O que decidiu: uma palavra-chave (especificação, 7.1) ou os chamados parecidos encerrados (7.3). */
  basis: 'Keyword' | 'SimilarTickets'
}

export type PagedResult<T> = {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
  hasNextPage: boolean
}

export type TicketSort =
  | 'CreatedAtDescending'
  | 'CreatedAtAscending'
  | 'ResolutionDueAtAscending'
  | 'PriorityDescending'
  | 'UpdatedAtDescending'

export type TicketQuery = {
  status?: TicketStatus[]
  priority?: TicketPriority[]
  categoryId?: string
  assignedTechnicianId?: string
  unassigned?: boolean
  overdue?: boolean
  search?: string
  /** Nome da tag, comparado sem caixa nem acento. O servidor ignora para o solicitante. */
  tag?: string
  /** Só os chamados com responsável ausente. O servidor ignora para o solicitante. */
  absentAssignee?: boolean
  /** Instante inicial, inclusivo. */
  createdFrom?: string
  /** Instante final, exclusivo. */
  createdBefore?: string
  sort?: TicketSort
  page?: number
  pageSize?: number
}

export type TicketComment = {
  id: string
  authorId: string
  authorName: string
  authorRole: UserRole
  content: string
  isInternal: boolean
  createdAt: string
}

export type TicketHistoryAction =
  | 'Created'
  | 'StatusChanged'
  | 'PriorityChanged'
  | 'CategoryChanged'
  | 'TechnicianAssigned'
  | 'TechnicianUnassigned'
  | 'CommentAdded'
  | 'InternalCommentAdded'
  | 'Resolved'
  | 'Closed'
  | 'Cancelled'
  | 'Reopened'
  | 'CategoryClassified'
  | 'CategoryClassifiedBySimilarTickets'
  | 'TagAdded'
  | 'TagRemoved'
  | 'AutoAssignedByCategory'
  | 'AutoAssignedByRotation'

export type TicketHistoryEntry = {
  id: string
  action: TicketHistoryAction
  previousValue: string | null
  newValue: string | null
  changedById: string | null
  changedByName: string | null
  createdAt: string
  /** Nome da pessoa em previousValue/newValue, só nos eventos de responsável. */
  previousValueName?: string | null
  newValueName?: string | null
}

export type StaffOption = {
  id: string
  name: string
  role: UserRole
  /** Ausente até este instante, exclusivo (especificação, 10.1); nulo para quem está trabalhando. */
  absentUntil: string | null
}

export type Attachment = {
  id: string
  /** Nulo no anexo da abertura; preenchido no anexo de um comentário. */
  commentId: string | null
  fileName: string
  contentType: string
  sizeInBytes: number
  isInternal: boolean
  isImage: boolean
  uploadedById: string
  uploadedByName: string
  createdAt: string
}

/** Usuário ativo, para o seletor de solicitante da equipe. */
export type UserOption = {
  id: string
  name: string
  email: string
  role: UserRole
}

export type CountByLabel = {
  label: string
  count: number
}

export type DashboardSummary = {
  total: number
  open: number
  inProgress: number
  waitingOnRequester: number
  resolved: number
  overdueResponse: number
  overdueResolution: number
  byStatus: CountByLabel[]
  byPriority: CountByLabel[]
  byCategory: CountByLabel[]
  byTechnician: CountByLabel[]
}

export type PeriodIndicators = {
  opened: number
  resolved: number
  responseMet: number
  responseMissed: number
  /** Percentual; nulo quando nenhum prazo foi decidido no período. */
  responseCompliance: number | null
  resolutionMet: number
  resolutionMissed: number
  resolutionCompliance: number | null
  reopened: number
  reopenRate: number | null
}

export type TechnicianPerformance = {
  id: string
  name: string
  resolved: number
  resolutionCompliance: number | null
  reopened: number
}

export type DashboardPeriod = {
  from: string
  before: string
  current: PeriodIndicators
  previous: PeriodIndicators
  byTechnician: TechnicianPerformance[]
}
