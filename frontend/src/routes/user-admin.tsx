import { useState, type FormEvent } from 'react'
import { Copy, History, KeyRound, Pencil, Search, Trash2, UserPlus } from 'lucide-react'
import { Link, useSearchParams } from 'react-router-dom'

import { Pagination } from '@/components/pagination'
import { TicketStatusBadge } from '@/components/ticket-badges'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { userRoleLabels, userRoles, type UserRole } from '@/domain/enums'
import { useSession } from '@/features/auth/session-context'
import type { JobTitleOption } from '@/features/job-titles/api'
import { useJobTitleOptions } from '@/features/job-titles/queries'
import { blockingTickets, type AccessGranted, type ManagedUser, type UserAuditAction } from '@/features/users/api'
import {
  useChangeActivation,
  useChangeJobTitle,
  useChangeName,
  useChangeRole,
  useCreateUser,
  useDeleteUser,
  useManagedUsers,
  useResetUserPassword,
  useUserHistory,
} from '@/features/users/queries'
import { errorMessage } from '@/lib/api'
import { formatDate, formatDateTime } from '@/lib/format'
import { cn } from '@/lib/utils'

/**
 * Administração de usuários (especificação, seção 13.9). Só administrador.
 *
 * Os filtros vivem na URL, como na lista de chamados. As regras — não mexer na própria
 * conta, não tirar da equipe quem tem chamado em aberto — são do servidor; a tela só as
 * antecipa para a pessoa não descobrir pelo erro.
 */
export function UserAdmin() {
  const { role } = useSession()
  const [params, setParams] = useSearchParams()

  const search = params.get('search') ?? ''
  const roleFilter = (params.get('role') as UserRole | null) ?? undefined
  const activeParam = params.get('isActive')
  const isActive = activeParam === null ? undefined : activeParam === 'true'
  const page = Number(params.get('page') ?? '1')

  const [creating, setCreating] = useState(false)

  const jobTitles = useJobTitleOptions(role === 'Manager').data ?? []

  const users = useManagedUsers(
    { search: search || undefined, role: roleFilter, isActive, page },
    role === 'Manager',
  )

  if (role !== 'Manager') {
    return <p className="text-muted-foreground text-sm">Apenas administradores gerenciam usuários.</p>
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
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-semibold tracking-tight">Usuários</h1>
          <p className="text-muted-foreground text-sm">
            {users.data ? `${users.data.totalCount} usuário(s)` : 'Carregando…'}
          </p>
        </div>

        {!creating && (
          <Button onClick={() => setCreating(true)}>
            <UserPlus /> Novo usuário
          </Button>
        )}
      </div>

      {creating && <NewUser jobTitles={jobTitles} onClose={() => setCreating(false)} />}

      <div className="flex flex-wrap items-end gap-3 rounded-xl border bg-card p-4 shadow-sm">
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
            placeholder="Buscar por nome ou e-mail"
            aria-label="Buscar usuários"
            className="pl-9"
            onBlur={(event) => update({ search: event.target.value })}
          />
        </form>

        {/* Larguras fixas: com a largura pelo conteúdo, cada linha alinhava os seletores e
            os botões num lugar diferente, conforme o perfil e o cargo de cada pessoa. */}
        <label className="grid w-44 gap-1.5 text-xs font-medium">
          Perfil
          <Select value={roleFilter ?? ''} onChange={(event) => update({ role: event.target.value })}>
            <option value="">Todos</option>
            {userRoles.map((value) => (
              <option key={value} value={value}>
                {userRoleLabels[value]}
              </option>
            ))}
          </Select>
        </label>

        <label className="grid gap-1.5 text-xs font-medium">
          Situação
          <Select value={activeParam ?? ''} onChange={(event) => update({ isActive: event.target.value })}>
            <option value="">Todas</option>
            <option value="true">Ativos</option>
            <option value="false">Desativados</option>
          </Select>
        </label>
      </div>

      {users.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(users.error, 'Não foi possível carregar os usuários.')}
        </p>
      )}

      {users.isPending && <p className="text-muted-foreground text-sm">Carregando usuários…</p>}

      {users.data?.items.length === 0 && (
        <div className="text-muted-foreground rounded-xl border border-dashed p-10 text-center text-sm">
          Nenhum usuário encontrado com esses filtros.
        </div>
      )}

      {users.data && users.data.items.length > 0 && (
        <ul className={cn('divide-y rounded-xl border bg-card shadow-sm', users.isPlaceholderData && 'opacity-60')}>
          {users.data.items.map((user) => (
            <UserRow key={user.id} user={user} jobTitles={jobTitles} />
          ))}
        </ul>
      )}

      {users.data && (
        <Pagination
          page={users.data.page}
          totalPages={users.data.totalPages}
          totalCount={users.data.totalCount}
          noun={['pessoa', 'pessoas']}
          onPageChange={(next) => update({ page: String(next) })}
        />
      )}
    </div>
  )
}

/** Cadastro pelo administrador: convite por e-mail quando há envio configurado, senha provisória quando não. */
function NewUser({ jobTitles, onClose }: { jobTitles: JobTitleOption[]; onClose: () => void }) {
  const create = useCreateUser()
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [role, setRole] = useState<UserRole>('Requester')
  const [jobTitleId, setJobTitleId] = useState('')

  if (create.data) {
    return (
      <div className="rounded-xl border bg-card p-4 shadow-sm">
        <AccessNotice access={create.data} />
        <Button variant="outline" size="sm" className="mt-4" onClick={onClose}>
          Concluir
        </Button>
      </div>
    )
  }

  return (
    <form
      className="flex flex-wrap items-end gap-3 rounded-xl border bg-card p-4 shadow-sm"
      onSubmit={(event) => {
        event.preventDefault()
        create.mutate({ name, email, role, jobTitleId: jobTitleId || null })
      }}
    >
      <label className="grid min-w-52 flex-1 gap-1.5 text-xs font-medium">
        Nome
        <Input required maxLength={200} value={name} onChange={(event) => setName(event.target.value)} />
      </label>
      <label className="grid min-w-60 flex-1 gap-1.5 text-xs font-medium">
        E-mail
        <Input type="email" required maxLength={320} value={email} onChange={(event) => setEmail(event.target.value)} />
      </label>
      <label className="grid gap-1.5 text-xs font-medium">
        Perfil
        <Select value={role} onChange={(event) => setRole(event.target.value as UserRole)}>
          {userRoles.map((value) => (
            <option key={value} value={value}>
              {userRoleLabels[value]}
            </option>
          ))}
        </Select>
      </label>
      <label className="grid gap-1.5 text-xs font-medium">
        Cargo
        <JobTitleSelect jobTitles={jobTitles} value={jobTitleId} onChange={setJobTitleId} />
      </label>
      <Button type="submit" disabled={create.isPending || !name.trim() || !email.trim()}>
        Cadastrar
      </Button>
      <Button type="button" variant="ghost" onClick={onClose}>
        Cancelar
      </Button>

      {create.isError && (
        <p role="alert" className="text-destructive w-full text-sm">
          {errorMessage(create.error, 'Não foi possível cadastrar.')}
        </p>
      )}
    </form>
  )
}

/**
 * Resultado de um cadastro ou redefinição. A senha provisória aparece aqui e em nenhum
 * outro lugar: o servidor não a guarda em claro e não a devolve de novo.
 */
function AccessNotice({ access }: { access: AccessGranted }) {
  const [copied, setCopied] = useState(false)

  if (access.invitationSent) {
    return (
      <p role="status" className="text-sm">
        Convite enviado para <strong>{access.user.email}</strong>. O link para definir a senha vale por três dias.
      </p>
    )
  }

  return (
    <div role="status" className="space-y-2 text-sm">
      <p>
        Senha provisória de <strong>{access.user.email}</strong>. Ela aparece só agora: entregue à pessoa por um canal
        seguro. No primeiro login, a troca é obrigatória.
      </p>
      <div className="flex flex-wrap items-center gap-2">
        <code className="bg-muted rounded-md px-3 py-1.5 font-mono text-base tracking-wider">
          {access.temporaryPassword}
        </code>
        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={() => {
            void navigator.clipboard?.writeText(access.temporaryPassword ?? '').then(() => setCopied(true))
          }}
        >
          <Copy /> {copied ? 'Copiada' : 'Copiar'}
        </Button>
      </div>
    </div>
  )
}

const auditLabels: Record<UserAuditAction, string> = {
  Created: 'Conta criada',
  RoleChanged: 'Perfil alterado',
  Deactivated: 'Conta desativada',
  Reactivated: 'Conta reativada',
  PasswordChanged: 'Trocou a própria senha',
  PasswordReset: 'Senha redefinida',
  PasswordSetByLink: 'Senha definida pelo link do e-mail',
  MicrosoftAccountLinked: 'Passou a entrar com a conta Microsoft',
  JobTitleChanged: 'Cargo alterado',
  AbsenceChanged: 'Ausência alterada',
  NameChanged: 'Nome alterado',
}

function UserHistory({ userId }: { userId: string }) {
  const history = useUserHistory(userId, true)

  if (history.isPending) {
    return <p className="text-muted-foreground text-xs">Carregando histórico…</p>
  }

  if (history.isError || !history.data) {
    return <p className="text-destructive text-xs">{errorMessage(history.error, 'Não foi possível carregar o histórico.')}</p>
  }

  if (history.data.length === 0) {
    return <p className="text-muted-foreground text-xs">Nenhum evento registrado.</p>
  }

  return (
    <ol className="border-muted space-y-1 border-l-2 pl-3 text-xs">
      {history.data.map((entry, index) => (
        <li key={index}>
          <span className="font-medium">{auditLabels[entry.action]}</span>
          {entry.action === 'RoleChanged' && entry.previousValue && entry.newValue && (
            <> de {roleLabel(entry.previousValue)} para {roleLabel(entry.newValue)}</>
          )}
          {entry.action === 'Created' && entry.newValue && <> como {roleLabel(entry.newValue)}</>}
          {entry.action === 'NameChanged' && (
            <>
              {' '}
              de {entry.previousValue} para {entry.newValue}
            </>
          )}
          {entry.action === 'JobTitleChanged' && (
            <>
              {' '}
              de {entry.previousValue ?? 'nenhum'} para {entry.newValue ?? 'nenhum'}
            </>
          )}
          <span className="text-muted-foreground">
            {' '}
            · {entry.changedByName ?? 'pela própria pessoa ou pelo sistema'} · {formatDateTime(entry.createdAt)}
          </span>
        </li>
      ))}
    </ol>
  )
}

function roleLabel(value: string): string {
  return (userRoles as readonly string[]).includes(value) ? userRoleLabels[value as UserRole] : value
}

/**
 * Seletor de cargo. O cargo atual da pessoa entra como opção mesmo desativado, para o
 * seletor não mostrar outro valor; o servidor só recusa atribuí-lo de novo.
 */
function JobTitleSelect({
  jobTitles,
  value,
  current,
  onChange,
  ...props
}: {
  jobTitles: JobTitleOption[]
  value: string
  current?: JobTitleOption | null
  onChange: (value: string) => void
  disabled?: boolean
  'aria-label'?: string
}) {
  const options = current && !jobTitles.some((option) => option.id === current.id) ? [...jobTitles, current] : jobTitles

  return (
    <Select value={value} onChange={(event) => onChange(event.target.value)} {...props}>
      <option value="">Sem cargo</option>
      {options.map((option) => (
        <option key={option.id} value={option.id}>
          {option.name}
        </option>
      ))}
    </Select>
  )
}

function UserRow({ user, jobTitles }: { user: ManagedUser; jobTitles: JobTitleOption[] }) {
  const { user: me, updateOwnName } = useSession()
  const changeRole = useChangeRole()
  const changeName = useChangeName()
  const [editingName, setEditingName] = useState(false)
  const [draftName, setDraftName] = useState(user.name)
  const changeJobTitle = useChangeJobTitle()
  const changeActivation = useChangeActivation()
  const resetPassword = useResetUserPassword()
  const deleteUser = useDeleteUser()
  const [showHistory, setShowHistory] = useState(false)

  // O servidor recusa mexer na própria conta: é o que garante que sempre sobra um
  // administrador. Desabilitar aqui só poupa a pessoa do clique que daria erro. O cargo
  // fica de fora: não dá permissão, e a própria conta pode trocá-lo.
  const isSelf = me?.id === user.id
  const hasOpenTickets = user.openAssignedTickets > 0
  const pending =
    changeRole.isPending ||
    changeActivation.isPending ||
    resetPassword.isPending ||
    changeJobTitle.isPending ||
    changeName.isPending ||
    deleteUser.isPending
  const error =
    changeRole.error ??
    changeActivation.error ??
    resetPassword.error ??
    changeJobTitle.error ??
    changeName.error ??
    deleteUser.error
  const blocking = blockingTickets(error)

  function onRoleChange(role: UserRole) {
    if (
      role === 'Requester' &&
      !window.confirm(`Tirar ${user.name} da equipe? As sessões abertas dessa pessoa serão encerradas.`)
    ) {
      return
    }

    changeActivation.reset()
    changeRole.mutate({ userId: user.id, role })
  }

  function onSaveName(event: FormEvent) {
    event.preventDefault()
    const name = draftName.trim()

    if (!name || name === user.name) {
      setEditingName(false)
      return
    }

    changeName.mutate(
      { userId: user.id, name },
      {
        onSuccess: (saved) => {
          setEditingName(false)
          if (isSelf) {
            updateOwnName(saved.name)
          }
        },
      },
    )
  }

  function onToggleActive() {
    if (
      user.isActive &&
      !window.confirm(`Desativar ${user.name}? A pessoa perde o acesso e as sessões abertas são encerradas.`)
    ) {
      return
    }

    changeRole.reset()
    deleteUser.reset()
    changeActivation.mutate({ userId: user.id, isActive: !user.isActive })
  }

  // Só conta desativada: excluir é o segundo passo, nunca um clique na conta em uso. Quem
  // tem histórico é recusado pelo servidor, e a mensagem dele explica por quê.
  function onDelete() {
    if (
      !window.confirm(
        `Excluir ${user.name} de vez? Só é possível se a pessoa não tiver chamados, comentários nem registros no sistema. Não há como desfazer.`,
      )
    ) {
      return
    }

    changeActivation.reset()
    deleteUser.mutate(user.id)
  }

  return (
    <li className="space-y-3 p-4">
      <div className="flex flex-wrap items-center gap-4">
        <div className="min-w-56 flex-1">
          {editingName ? (
            <form className="flex flex-wrap items-center gap-2" onSubmit={onSaveName}>
              <Input
                value={draftName}
                maxLength={200}
                autoFocus
                aria-label={`Novo nome de ${user.name}`}
                className="h-8 max-w-72"
                onChange={(event) => setDraftName(event.target.value)}
              />
              <Button type="submit" size="sm" disabled={pending || !draftName.trim()}>
                Salvar
              </Button>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                onClick={() => {
                  setEditingName(false)
                  changeName.reset()
                }}
              >
                Cancelar
              </Button>
            </form>
          ) : (
            <p className="flex flex-wrap items-center gap-2 font-medium">
              {user.name}
              <Button
                variant="ghost"
                size="icon"
                className="size-7"
                aria-label={`Editar o nome de ${user.name}`}
                title="Editar nome"
                disabled={pending}
                onClick={() => {
                  setDraftName(user.name)
                  setEditingName(true)
                }}
              >
                <Pencil />
              </Button>
              {isSelf && <Badge variant="secondary">Você</Badge>}
              {!user.isActive && <Badge variant="outline">Desativado</Badge>}
              {user.mustChangePassword && <Badge variant="outline">Senha provisória</Badge>}
            </p>
          )}
          <p className="text-muted-foreground truncate text-sm">{user.email}</p>
          <p className="text-muted-foreground mt-1 text-xs">
            Desde {formatDate(user.createdAt)}
            {hasOpenTickets && ` · responsável por ${user.openAssignedTickets} chamado(s) em aberto`}
          </p>
        </div>

        <label className="grid gap-1.5 text-xs font-medium">
          Perfil
          <Select
            value={user.role}
            disabled={isSelf || pending}
            aria-label={`Perfil de ${user.name}`}
            onChange={(event) => onRoleChange(event.target.value as UserRole)}
          >
            {userRoles.map((value) => (
              <option key={value} value={value} disabled={value === 'Requester' && hasOpenTickets}>
                {userRoleLabels[value]}
              </option>
            ))}
          </Select>
        </label>

        <label className="grid w-44 gap-1.5 text-xs font-medium">
          Cargo
          <JobTitleSelect
            jobTitles={jobTitles}
            value={user.jobTitleId ?? ''}
            current={user.jobTitleId && user.jobTitleName ? { id: user.jobTitleId, name: user.jobTitleName } : null}
            disabled={pending}
            aria-label={`Cargo de ${user.name}`}
            onChange={(value) => {
              changeRole.reset()
              changeActivation.reset()
              changeJobTitle.mutate({ userId: user.id, jobTitleId: value || null })
            }}
          />
        </label>

        <Button
          variant={user.isActive ? 'outline' : 'default'}
          size="sm"
          className="w-24 self-end"
          disabled={isSelf || pending || (user.isActive && hasOpenTickets)}
          title={user.isActive && hasOpenTickets ? 'Reatribua os chamados em aberto antes de desativar.' : undefined}
          onClick={onToggleActive}
        >
          {user.isActive ? 'Desativar' : 'Reativar'}
        </Button>

        {/* O espaço do Excluir existe mesmo na conta ativa, para os botões seguintes não
            mudarem de lugar entre uma linha e outra. */}
        <div className="flex w-24 self-end">
          {!user.isActive && (
            <Button
              variant="ghost"
              size="sm"
              className="text-destructive"
              disabled={isSelf || pending}
              onClick={onDelete}
            >
              <Trash2 /> Excluir
            </Button>
          )}
        </div>

        <Button
          variant="ghost"
          size="sm"
          className="self-end"
          disabled={isSelf || pending}
          onClick={() => {
            if (window.confirm(`Redefinir a senha de ${user.name}? A senha atual deixa de valer e as sessões abertas caem.`)) {
              resetPassword.mutate(user.id)
            }
          }}
        >
          <KeyRound /> Redefinir senha
        </Button>

        <Button
          variant="ghost"
          size="sm"
          className="self-end"
          aria-expanded={showHistory}
          onClick={() => setShowHistory((value) => !value)}
        >
          <History /> Histórico
        </Button>
      </div>

      {resetPassword.data && <AccessNotice access={resetPassword.data} />}

      {showHistory && <UserHistory userId={user.id} />}

      {error && (
        <div role="alert" className="text-destructive space-y-2 text-sm">
          <p>{errorMessage(error)}</p>

          {blocking.length > 0 && (
            <ul className="space-y-1">
              {blocking.map((ticket) => (
                <li key={ticket.id} className="flex flex-wrap items-center gap-2">
                  <Link to={`/chamados/${ticket.id}`} className="font-medium underline underline-offset-2">
                    {ticket.code}
                  </Link>
                  <span className="text-foreground">{ticket.title}</span>
                  <TicketStatusBadge status={ticket.status} />
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </li>
  )
}
