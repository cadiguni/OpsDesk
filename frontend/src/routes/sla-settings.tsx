import { useState } from 'react'

import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { ticketPriorityLabels } from '@/domain/enums'
import { useSession } from '@/features/auth/session-context'
import type { SlaPolicy } from '@/features/settings/api'
import { useSlaPolicies, useUpdateSlaPolicies } from '@/features/settings/queries'
import { SettingsTabs } from '@/features/settings/settings-tabs'
import { errorMessage } from '@/lib/api'

/** Um dia útil é o expediente inteiro, das 08:00 às 18:00 (especificação, seção 8.1). */
const HOURS_PER_DAY = 10

/** Tabela de SLA editável (especificação, seção 8). Só administrador. */
export function SlaSettingsPage() {
  const { role } = useSession()
  const policies = useSlaPolicies(role === 'Manager')
  // Aqui, e não no formulário: a gravação devolve a tabela nova, o formulário remonta com
  // ela, e o aviso de "salvo" sumiria junto com ele.
  const update = useUpdateSlaPolicies()

  if (role !== 'Manager') {
    return <p className="text-muted-foreground text-sm">Apenas administradores alteram as configurações.</p>
  }

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-xl font-semibold tracking-tight">Configurações</h1>
        <p className="text-muted-foreground text-sm">Como o sistema se apresenta e quem pode entrar nele.</p>
      </div>

      <SettingsTabs />

      {policies.isPending && <p className="text-muted-foreground text-sm">Carregando…</p>}

      {policies.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(policies.error, 'Não foi possível carregar os prazos.')}
        </p>
      )}

      {policies.data && <SlaForm key={JSON.stringify(policies.data)} policies={policies.data} update={update} />}
    </div>
  )
}

function SlaForm({ policies, update }: { policies: SlaPolicy[]; update: ReturnType<typeof useUpdateSlaPolicies> }) {
  const [draft, setDraft] = useState(policies)

  function change(index: number, field: 'responseHours' | 'resolutionHours', value: string) {
    setDraft((current) =>
      current.map((policy, i) => (i === index ? { ...policy, [field]: Math.trunc(Number(value)) || 0 } : policy)),
    )
  }

  // A mesma regra do servidor, para o aviso aparecer antes de salvar.
  const invalid = draft.find((policy) => policy.resolutionHours < policy.responseHours)

  return (
    <form
      className="grid max-w-2xl gap-6"
      onSubmit={(event) => {
        event.preventDefault()
        update.mutate(draft)
      }}
    >
      <Card>
        <CardHeader>
          <CardTitle>Prazos por prioridade</CardTitle>
          <CardDescription>
            Em horas úteis: o relógio só anda no expediente, das 08:00 às 18:00 em dia útil, então um dia útil são{' '}
            {HOURS_PER_DAY} horas. O prazo novo vale para os chamados abertos — ou reclassificados — a partir de agora; os que
            já estão em andamento ficam com o prazo com que nasceram.
          </CardDescription>
        </CardHeader>
        <CardContent>
          <table className="w-full text-sm">
            <thead className="text-muted-foreground text-xs">
              <tr className="border-b">
                <th className="py-2 pr-3 text-left font-medium">Prioridade</th>
                <th className="px-3 py-2 text-left font-medium">Resposta (horas úteis)</th>
                <th className="py-2 pl-3 text-left font-medium">Resolução (horas úteis)</th>
              </tr>
            </thead>
            <tbody>
              {draft.map((policy, index) => {
                const label = ticketPriorityLabels[policy.priority]

                return (
                  <tr key={policy.priority} className="border-b last:border-0">
                    <td className="py-3 pr-3 font-medium">{label}</td>
                    <td className="px-3 py-3">
                      <HoursInput
                        label={`Resposta, prioridade ${label}`}
                        value={policy.responseHours}
                        onChange={(value) => change(index, 'responseHours', value)}
                      />
                    </td>
                    <td className="py-3 pl-3">
                      <HoursInput
                        label={`Resolução, prioridade ${label}`}
                        value={policy.resolutionHours}
                        onChange={(value) => change(index, 'resolutionHours', value)}
                      />
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </CardContent>
      </Card>

      {invalid && (
        <p role="alert" className="text-destructive text-sm">
          Prioridade {ticketPriorityLabels[invalid.priority]}: o prazo de resolução não pode ser menor que o de resposta.
        </p>
      )}

      {update.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(update.error, 'Não foi possível salvar.')}
        </p>
      )}

      {update.isSuccess && (
        <p role="status" className="text-sm text-emerald-600 dark:text-emerald-400">
          Prazos salvos. Valem para os próximos chamados.
        </p>
      )}

      <div>
        <Button type="submit" disabled={update.isPending || Boolean(invalid)}>
          {update.isPending ? 'Salvando…' : 'Salvar'}
        </Button>
      </div>
    </form>
  )
}

function HoursInput({ label, value, onChange }: { label: string; value: number; onChange: (value: string) => void }) {
  const days = value / HOURS_PER_DAY

  return (
    <div className="flex items-center gap-2">
      <Input
        type="number"
        min={1}
        max={2500}
        step={1}
        required
        aria-label={label}
        className="w-24"
        value={value || ''}
        onChange={(event) => onChange(event.target.value)}
      />
      {value >= HOURS_PER_DAY && (
        <span className="text-muted-foreground text-xs whitespace-nowrap">
          ≈ {days.toLocaleString('pt-BR', { maximumFractionDigits: 1 })} {days === 1 ? 'dia útil' : 'dias úteis'}
        </span>
      )}
    </div>
  )
}
