import { useState } from 'react'
import { Link } from 'react-router-dom'
import { Lock, X } from 'lucide-react'

import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { useAddTicketTag, useRemoveTicketTag, useTagSearch, useTicketTags } from '@/features/tags/queries'
import { useDebouncedValue } from '@/lib/use-debounced-value'
import { errorMessage } from '@/lib/api'

/**
 * Tags do chamado (especificação, seção 7.2). Só a equipe monta este cartão: a API recusa o
 * solicitante, e o cartão nem tenta, para não trocar um 403 por mensagem de erro na tela.
 *
 * Tag nova nasce aqui mesmo, digitando. O autocompletar mostra as existentes, das mais
 * usadas para as menos, para que a equipe reaproveite em vez de criar "impressora" ao lado
 * de "impressoras" — o servidor já junta caixa e acento, mas não plural.
 */
export function TicketTags({ ticketId }: { ticketId: string }) {
  const tags = useTicketTags(ticketId, true)
  const add = useAddTicketTag(ticketId)
  const remove = useRemoveTicketTag(ticketId)

  const [draft, setDraft] = useState('')
  const search = useDebouncedValue(draft.trim(), 250)
  const options = useTagSearch(search, true)

  // Sugestões sem as que o chamado já tem.
  const current = new Set(tags.data?.map((tag) => tag.id))
  const suggestions = options.data?.filter((option) => !current.has(option.id)) ?? []

  function submit() {
    const name = draft.trim()

    if (name) {
      add.mutate(name, { onSuccess: () => setDraft('') })
    }
  }

  const error = add.error ?? remove.error

  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2 text-base">
          Tags
          <span className="text-muted-foreground flex items-center gap-1 text-xs font-normal">
            <Lock aria-hidden className="size-3" /> só a equipe vê
          </span>
        </CardTitle>
      </CardHeader>

      <CardContent className="space-y-3">
        {tags.isPending ? (
          <p className="text-muted-foreground text-sm">Carregando…</p>
        ) : tags.data?.length === 0 ? (
          <p className="text-muted-foreground text-sm">Nenhuma tag.</p>
        ) : (
          <ul aria-label="Tags do chamado" className="flex flex-wrap gap-1.5">
            {tags.data?.map((tag) => (
              <li
                key={tag.id}
                className="bg-muted flex items-center gap-1 rounded-md py-0.5 pr-0.5 pl-2 text-xs font-medium"
              >
                <Link to={`/chamados?tag=${encodeURIComponent(tag.name)}`} className="hover:underline">
                  {tag.name}
                </Link>
                <button
                  type="button"
                  aria-label={`Tirar a tag ${tag.name}`}
                  disabled={remove.isPending}
                  onClick={() => remove.mutate(tag.id)}
                  className="hover:bg-accent text-muted-foreground hover:text-foreground rounded p-0.5"
                >
                  <X className="size-3" />
                </button>
              </li>
            ))}
          </ul>
        )}

        <form
          className="flex gap-2"
          onSubmit={(event) => {
            event.preventDefault()
            submit()
          }}
        >
          <Input
            aria-label="Nova tag"
            list={`ticket-tags-${ticketId}`}
            value={draft}
            maxLength={40}
            placeholder="Pôr tag"
            onChange={(event) => setDraft(event.target.value)}
          />
          <datalist id={`ticket-tags-${ticketId}`}>
            {suggestions.map((option) => (
              <option key={option.id} value={option.name} />
            ))}
          </datalist>
          <Button type="submit" variant="outline" disabled={!draft.trim() || add.isPending}>
            Pôr
          </Button>
        </form>

        {error && (
          <p role="alert" className="text-destructive text-xs">
            {errorMessage(error, 'Não foi possível alterar as tags.')}
          </p>
        )}
      </CardContent>
    </Card>
  )
}
