import { useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { Search } from 'lucide-react'

import { Pagination } from '@/components/pagination'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { useSession } from '@/features/auth/session-context'
import type { ManagedTag } from '@/features/tags/api'
import { useDeleteTag, useManagedTags, useMergeTag, useRenameTag, useTagSearch } from '@/features/tags/queries'
import { errorMessage } from '@/lib/api'
import { formatDate } from '@/lib/format'
import { useDebouncedValue } from '@/lib/use-debounced-value'
import { cn } from '@/lib/utils'

/**
 * Catálogo de tags (especificação, seção 13.17). Só administrador.
 *
 * A equipe cria tag no próprio chamado, digitando; esta tela é para arrumar depois o que
 * sair duplicado ou torto. Renomear para o nome de outra tag é recusado — juntar duas é
 * mesclar, que leva os chamados de uma para a outra sem repetir.
 */
export function TagAdmin() {
  const { role } = useSession()
  const [params, setParams] = useSearchParams()

  const search = params.get('search') ?? ''
  const page = Number(params.get('page') ?? '1')

  const tags = useManagedTags({ search: search || undefined, page }, role === 'Manager')

  if (role !== 'Manager') {
    return <p className="text-muted-foreground text-sm">Apenas administradores gerenciam tags.</p>
  }

  function update(changes: Record<string, string | null>) {
    const next = new URLSearchParams(params)

    for (const [key, value] of Object.entries(changes)) {
      if (value === null || value === '') {
        next.delete(key)
      } else {
        next.set(key, value)
      }
    }

    if (!('page' in changes)) {
      next.delete('page')
    }

    setParams(next, { replace: true })
  }

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-xl font-semibold tracking-tight">Tags</h1>
        <p className="text-muted-foreground text-sm">
          A equipe cria as tags no próprio chamado. Aqui se renomeia, junta e exclui. O solicitante não vê tag nenhuma.
        </p>
      </div>

      <form
        className="relative max-w-md"
        onSubmit={(event) => {
          event.preventDefault()
          const field = event.currentTarget.elements.namedItem('search')
          update({ search: field instanceof HTMLInputElement ? field.value.trim() : null })
        }}
      >
        <Search
          aria-hidden
          className="text-muted-foreground pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2"
        />
        <Input name="search" key={search} defaultValue={search} placeholder="Buscar tag" aria-label="Buscar tag" className="pl-9" />
      </form>

      {tags.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(tags.error, 'Não foi possível carregar as tags.')}
        </p>
      )}

      {tags.isPending && <p className="text-muted-foreground text-sm">Carregando tags…</p>}

      {tags.data?.items.length === 0 && (
        <div className="text-muted-foreground rounded-xl border border-dashed p-10 text-center text-sm">
          {search ? 'Nenhuma tag com esse nome.' : 'Nenhuma tag ainda. Elas nascem no detalhe do chamado.'}
        </div>
      )}

      {tags.data && tags.data.items.length > 0 && (
        <ul className={cn('divide-y rounded-xl border bg-card shadow-sm', tags.isPlaceholderData && 'opacity-60')}>
          {tags.data.items.map((tag) => (
            <TagRow key={tag.id} tag={tag} />
          ))}
        </ul>
      )}

      {tags.data && (
        <Pagination
          page={tags.data.page}
          totalPages={tags.data.totalPages}
          totalCount={tags.data.totalCount}
          noun={['tag', 'tags']}
          onPageChange={(next) => update({ page: String(next) })}
        />
      )}
    </div>
  )
}

type Mode = 'view' | 'rename' | 'merge'

function TagRow({ tag }: { tag: ManagedTag }) {
  const [mode, setMode] = useState<Mode>('view')
  const remove = useDeleteTag()

  if (mode === 'rename') {
    return (
      <li className="p-4">
        <RenameForm tag={tag} onDone={() => setMode('view')} />
      </li>
    )
  }

  if (mode === 'merge') {
    return (
      <li className="p-4">
        <MergeForm tag={tag} onDone={() => setMode('view')} />
      </li>
    )
  }

  function confirmDelete() {
    const usage =
      tag.totalTickets === 0 ? 'Nenhum chamado usa esta tag.' : `Ela sai de ${tag.totalTickets} chamado(s).`

    if (
      window.confirm(
        `Excluir a tag "${tag.name}"? ${usage} O histórico dos chamados continua registrando que ela existiu.`,
      )
    ) {
      remove.mutate(tag.id)
    }
  }

  return (
    <li className="space-y-2 p-4">
      <div className="flex flex-wrap items-center gap-4">
        <div className="min-w-56 flex-1">
          <p className="font-medium">
            <Link to={`/chamados?tag=${encodeURIComponent(tag.name)}&status=all`} className="hover:underline">
              {tag.name}
            </Link>
          </p>
          <p className="text-muted-foreground mt-1 text-xs">
            {tag.totalTickets} chamado(s), {tag.openTickets} em aberto · criada em {formatDate(tag.createdAt)}
          </p>
        </div>

        <div className="flex gap-2">
          <Button variant="ghost" size="sm" onClick={() => setMode('rename')}>
            Renomear
          </Button>
          <Button variant="ghost" size="sm" onClick={() => setMode('merge')}>
            Mesclar
          </Button>
          <Button variant="outline" size="sm" disabled={remove.isPending} onClick={confirmDelete}>
            Excluir
          </Button>
        </div>
      </div>

      {remove.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(remove.error)}
        </p>
      )}
    </li>
  )
}

function RenameForm({ tag, onDone }: { tag: ManagedTag; onDone: () => void }) {
  const rename = useRenameTag()
  const [name, setName] = useState(tag.name)

  return (
    <form
      className="flex flex-wrap items-end gap-3"
      onSubmit={(event) => {
        event.preventDefault()
        rename.mutate({ id: tag.id, name: name.trim() }, { onSuccess: onDone })
      }}
    >
      <label className="grid min-w-60 flex-1 gap-1.5 text-xs font-medium">
        Novo nome de “{tag.name}”
        <Input autoFocus maxLength={40} value={name} onChange={(event) => setName(event.target.value)} />
      </label>
      <Button type="submit" size="sm" disabled={rename.isPending || !name.trim()}>
        Salvar
      </Button>
      <Button type="button" variant="ghost" size="sm" onClick={onDone}>
        Cancelar
      </Button>

      {rename.isError && (
        <p role="alert" className="text-destructive w-full text-sm">
          {errorMessage(rename.error)}
        </p>
      )}
    </form>
  )
}

/**
 * Escolha da tag que fica. A busca é a mesma do autocompletar do chamado, e a própria tag
 * sai da lista — mesclar nela mesma é recusado pelo servidor de qualquer forma.
 */
function MergeForm({ tag, onDone }: { tag: ManagedTag; onDone: () => void }) {
  const merge = useMergeTag()
  const [search, setSearch] = useState('')
  const [targetId, setTargetId] = useState('')
  const options = useTagSearch(useDebouncedValue(search.trim(), 250), true)
  const targets = options.data?.filter((option) => option.id !== tag.id) ?? []
  const target = targets.find((option) => option.id === targetId)

  return (
    <form
      className="flex flex-wrap items-end gap-3"
      onSubmit={(event) => {
        event.preventDefault()

        if (
          target &&
          window.confirm(
            `Juntar "${tag.name}" em "${target.name}"? Os chamados passam para "${target.name}" e "${tag.name}" deixa de existir.`,
          )
        ) {
          merge.mutate({ id: tag.id, targetId: target.id }, { onSuccess: onDone })
        }
      }}
    >
      <label className="grid min-w-48 gap-1.5 text-xs font-medium">
        Procurar a tag que fica
        <Input autoFocus value={search} onChange={(event) => setSearch(event.target.value)} />
      </label>
      <label className="grid min-w-48 flex-1 gap-1.5 text-xs font-medium">
        Juntar “{tag.name}” em
        <Select value={targetId} onChange={(event) => setTargetId(event.target.value)}>
          <option value="">Escolha…</option>
          {targets.map((option) => (
            <option key={option.id} value={option.id}>
              {option.name} ({option.ticketCount})
            </option>
          ))}
        </Select>
      </label>
      <Button type="submit" size="sm" disabled={merge.isPending || !target}>
        Mesclar
      </Button>
      <Button type="button" variant="ghost" size="sm" onClick={onDone}>
        Cancelar
      </Button>

      {merge.isError && (
        <p role="alert" className="text-destructive w-full text-sm">
          {errorMessage(merge.error)}
        </p>
      )}
    </form>
  )
}
