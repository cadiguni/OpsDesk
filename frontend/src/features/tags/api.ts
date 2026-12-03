import type { PagedResult } from '@/features/tickets/types'
import { api } from '@/lib/api'

/** Tag como aparece no chamado. Só a equipe recebe: para o solicitante a lista vem vazia. */
export type TagItem = {
  id: string
  name: string
}

/** Opção do autocompletar, com quantos chamados já usam a tag. */
export type TagOption = TagItem & {
  ticketCount: number
}

/** Tag na tela de administração. */
export type ManagedTag = {
  id: string
  name: string
  createdAt: string
  /** Chamados ainda não encerrados com a tag. */
  openTickets: number
  totalTickets: number
}

export type ManagedTagQuery = {
  search?: string
  page?: number
}

export async function searchTags(search: string): Promise<TagOption[]> {
  const { data } = await api.get<TagOption[]>('/api/tags', { params: search ? { search } : undefined })

  return data
}

export async function listTicketTags(ticketId: string): Promise<TagItem[]> {
  const { data } = await api.get<TagItem[]>(`/api/tickets/${ticketId}/tags`)

  return data
}

/** Põe a tag pelo nome, criando-a se não existe. Devolve as tags do chamado depois disso. */
export async function addTicketTag(ticketId: string, name: string): Promise<TagItem[]> {
  const { data } = await api.post<TagItem[]>(`/api/tickets/${ticketId}/tags`, { name })

  return data
}

export async function removeTicketTag(ticketId: string, tagId: string): Promise<TagItem[]> {
  const { data } = await api.delete<TagItem[]>(`/api/tickets/${ticketId}/tags/${tagId}`)

  return data
}

export async function listManagedTags(query: ManagedTagQuery): Promise<PagedResult<ManagedTag>> {
  const { data } = await api.get<PagedResult<ManagedTag>>('/api/admin/tags', { params: query })

  return data
}

export async function renameTag(id: string, name: string): Promise<ManagedTag> {
  const { data } = await api.put<ManagedTag>(`/api/admin/tags/${id}`, { name })

  return data
}

/** Junta `id` em `targetId`: os chamados passam para a de destino e `id` deixa de existir. */
export async function mergeTag(id: string, targetId: string): Promise<ManagedTag> {
  const { data } = await api.post<ManagedTag>(`/api/admin/tags/${id}/merge`, { targetId })

  return data
}

export async function deleteTag(id: string): Promise<void> {
  await api.delete(`/api/admin/tags/${id}`)
}
