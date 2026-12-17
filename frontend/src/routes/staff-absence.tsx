import { useState } from 'react'
import { CalendarOff } from 'lucide-react'

import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { userRoleLabels } from '@/domain/enums'
import { useSession } from '@/features/auth/session-context'
import { absenceUntilFromLastDay, describeAbsence, lastDayOfAbsence, useSetAbsence } from '@/features/staff/absence'
import { useStaff } from '@/features/tickets/queries'
import type { StaffOption } from '@/features/tickets/types'
import { errorMessage } from '@/lib/api'
import { todayInSaoPaulo } from '@/lib/format'

/**
 * Ausências da equipe (especificação, seção 10.1). Férias, folga: quem está ausente sai da
 * atribuição automática, e os chamados dele aparecem com o aviso para a equipe passá-los
 * a quem está trabalhando.
 *
 * Todo mundo da equipe vê a lista, porque é o que diz para quem passar o chamado. Cada um
 * marca a própria ausência; o administrador marca a de qualquer um.
 */
export function StaffAbsence() {
  const { isStaff, role, user } = useSession()
  const staff = useStaff(isStaff)

  if (!isStaff) {
    return <p className="text-muted-foreground text-sm">Ausências são da equipe de atendimento.</p>
  }

  const me = staff.data?.find((person) => person.id === user?.id)
  const others = staff.data?.filter((person) => person.id !== user?.id) ?? []

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-xl font-semibold tracking-tight">Ausências</h1>
        <p className="text-muted-foreground text-sm">
          Quem está ausente não recebe chamado pela atribuição automática. Os chamados que já eram dessa pessoa
          continuam com ela, com o aviso, para a equipe passar a quem está trabalhando.
        </p>
      </div>

      {staff.isPending && <p className="text-muted-foreground text-sm">Carregando a equipe…</p>}

      {staff.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(staff.error, 'Não foi possível carregar a equipe.')}
        </p>
      )}

      {me && (
        <section aria-label="Minha ausência" className="rounded-xl border bg-card p-4 shadow-sm">
          <h2 className="mb-3 text-sm font-medium">Minha ausência</h2>
          <AbsenceRow person={me} editable />
        </section>
      )}

      {others.length > 0 && (
        <section aria-label="Equipe" className="rounded-xl border bg-card shadow-sm">
          <ul className="divide-y">
            {others.map((person) => (
              <li key={person.id} className="p-4">
                <AbsenceRow person={person} editable={role === 'Manager'} />
              </li>
            ))}
          </ul>
        </section>
      )}
    </div>
  )
}

function AbsenceRow({ person, editable }: { person: StaffOption; editable: boolean }) {
  const save = useSetAbsence()
  const [editing, setEditing] = useState(false)
  const [lastDay, setLastDay] = useState(person.absentUntil ? lastDayOfAbsence(person.absentUntil) : '')
  const today = todayInSaoPaulo()

  return (
    <div className="space-y-2">
      <div className="flex flex-wrap items-center gap-3">
        <div className="min-w-48 flex-1">
          <p className="font-medium">{person.name}</p>
          <p className="text-muted-foreground text-xs">{userRoleLabels[person.role]}</p>
        </div>

        {person.absentUntil ? (
          <Badge variant="outline" className="border-sla-due-soon/50 text-sla-due-soon gap-1">
            <CalendarOff className="size-3" /> {describeAbsence(person.absentUntil)}
          </Badge>
        ) : (
          <span className="text-muted-foreground text-xs">Trabalhando</span>
        )}

        {editable && !editing && (
          <div className="flex gap-2">
            <Button variant="ghost" size="sm" onClick={() => setEditing(true)}>
              {person.absentUntil ? 'Mudar' : 'Marcar ausência'}
            </Button>
            {person.absentUntil && (
              <Button
                variant="outline"
                size="sm"
                disabled={save.isPending}
                onClick={() => save.mutate({ userId: person.id, absentUntil: null })}
              >
                Voltei
              </Button>
            )}
          </div>
        )}
      </div>

      {editing && (
        <form
          className="flex flex-wrap items-end gap-3"
          onSubmit={(event) => {
            event.preventDefault()
            save.mutate(
              { userId: person.id, absentUntil: absenceUntilFromLastDay(lastDay) },
              { onSuccess: () => setEditing(false) },
            )
          }}
        >
          <label className="grid gap-1.5 text-xs font-medium">
            Ausente até (último dia fora)
            <Input type="date" value={lastDay} min={today} onChange={(event) => setLastDay(event.target.value)} />
          </label>
          <Button type="submit" size="sm" disabled={!lastDay || save.isPending}>
            Salvar
          </Button>
          <Button type="button" variant="ghost" size="sm" onClick={() => setEditing(false)}>
            Cancelar
          </Button>
        </form>
      )}

      {save.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(save.error)}
        </p>
      )}
    </div>
  )
}
