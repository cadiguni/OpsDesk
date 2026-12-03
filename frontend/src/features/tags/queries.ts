import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'

import * as tagsApi from '@/features/tags/api'

const keys = {
  ticket: (ticketId: string) => ['ticket-tags', ticketId] as const,
  search: (search: string) => ['tags', 'search', search] as const,
  admin: ['admin-tags'] as const,
  adminList: (query: tagsApi.ManagedTagQuery) => ['admin-tags', 'list', query] as const,
}

/** `enabled` evita o 403 garantido quando quem abre o chamado é o solicitante. */
export function useTicketTags(ticketId: string, enabled: boolean) {
  return useQuery({ queryKey: keys.ticket(ticketId), queryFn: () => tagsApi.listTicketTags(ticketId), enabled })
}

export function useTagSearch(search: string, enabled: boolean) {
  return useQuery({
    queryKey: keys.search(search),
    queryFn: () => tagsApi.searchTags(search),
    enabled,
    placeholderData: (previous) => previous,
  })
}

/**
 * Pôr ou tirar mexe nas tags do chamado, no histórico dele, nas tags dos cartões da lista
 * e na contagem do autocompletar — tudo invalidado junto.
 */
function useTicketTagMutation<T>(ticketId: string, mutationFn: (input: T) => Promise<tagsApi.TagItem[]>) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn,
    onSuccess: (tags) => {
      queryClient.setQueryData(keys.ticket(ticketId), tags)
      void queryClient.invalidateQueries({ queryKey: ['tickets', 'list'] })
      void queryClient.invalidateQueries({ queryKey: ['tickets', 'history', ticketId] })
      void queryClient.invalidateQueries({ queryKey: ['tags'] })
    },
  })
}

export function useAddTicketTag(ticketId: string) {
  return useTicketTagMutation(ticketId, (name: string) => tagsApi.addTicketTag(ticketId, name))
}

export function useRemoveTicketTag(ticketId: string) {
  return useTicketTagMutation(ticketId, (tagId: string) => tagsApi.removeTicketTag(ticketId, tagId))
}

export function useManagedTags(query: tagsApi.ManagedTagQuery, enabled: boolean) {
  return useQuery({
    queryKey: keys.adminList(query),
    queryFn: () => tagsApi.listManagedTags(query),
    enabled,
    placeholderData: (previous) => previous,
  })
}

/** Mudança no catálogo aparece nos cartões e no detalhe de qualquer chamado com a tag. */
function useInvalidateTagCatalog() {
  const queryClient = useQueryClient()

  return () => {
    void queryClient.invalidateQueries({ queryKey: keys.admin })
    void queryClient.invalidateQueries({ queryKey: ['tags'] })
    void queryClient.invalidateQueries({ queryKey: ['ticket-tags'] })
    void queryClient.invalidateQueries({ queryKey: ['tickets', 'list'] })
  }
}

export function useRenameTag() {
  const invalidate = useInvalidateTagCatalog()

  return useMutation({
    mutationFn: ({ id, name }: { id: string; name: string }) => tagsApi.renameTag(id, name),
    onSuccess: invalidate,
  })
}

export function useMergeTag() {
  const invalidate = useInvalidateTagCatalog()

  return useMutation({
    mutationFn: ({ id, targetId }: { id: string; targetId: string }) => tagsApi.mergeTag(id, targetId),
    onSuccess: invalidate,
  })
}

export function useDeleteTag() {
  const invalidate = useInvalidateTagCatalog()

  return useMutation({ mutationFn: tagsApi.deleteTag, onSuccess: invalidate })
}
