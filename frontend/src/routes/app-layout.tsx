import { useRef, type MouseEvent, type ReactNode } from 'react'
import { BriefcaseBusiness, CalendarDays, CalendarOff, FileUp, Headphones, Inbox, KeyRound, LayoutDashboard, LogOut, PenLine, Plus, Settings, Signature, Tag, Tags, Ticket, Users } from 'lucide-react'
import { Link, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'

import { ThemeSelect } from '@/components/theme-select'
import { Button, buttonVariants } from '@/components/ui/button'
import { userRoleLabels } from '@/domain/enums'
import { usePublicOptions } from '@/features/auth/options'
import { useSession } from '@/features/auth/session-context'
import { NotificationBell } from '@/features/notifications/notification-bell'
import { useMySignature } from '@/features/signature/queries'
import { CHANGE_PASSWORD_PATH } from '@/routes/protected-route'
import { cn } from '@/lib/utils'
import { versionLabel } from '@/lib/version'

/** Páginas da área de administração, para o título do cabeçalho. */
const adminPrefixes = ['/usuarios', '/cargos', '/categorias', '/tags', '/feriados', '/importacao', '/configuracoes']

export function AppLayout() {
  const { user, signOut, role, isStaff } = useSession()
  const location = useLocation()
  const isManager = role === 'Manager'
  const organization = usePublicOptions().data?.organizationName ?? 'OpsDesk'
  const inAdmin = adminPrefixes.some((prefix) => location.pathname.startsWith(prefix))
  const onLogoClick = useSecretClicks('/arquibancada')
  const signatureEnabled = useMySignature().data?.enabled ?? false

  return (
    <div className="min-h-dvh bg-background md:pl-56">
      <a href="#main-content" className="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-50 focus:rounded-md focus:bg-card focus:p-3">Pular para o conteúdo</a>
      <aside className="border-b bg-card md:fixed md:inset-y-0 md:left-0 md:flex md:w-56 md:flex-col md:border-r md:border-b-0">
        <Link to="/" onClick={onLogoClick} className="flex items-center gap-3 px-5 py-5">
          <span className="grid size-10 place-items-center rounded-xl bg-primary text-primary-foreground"><Headphones className="size-5" /></span>
          <div><p className="truncate text-lg font-bold tracking-tight">{organization}</p><p className="text-xs text-muted-foreground">Central de atendimento</p></div>
        </Link>
        <nav aria-label="Navegação principal" className="flex flex-wrap gap-1 px-3 pb-3 md:flex-col md:flex-nowrap md:pt-5">
          <SidebarLink to="/chamados" icon={<Ticket className="size-4" />}>Chamados</SidebarLink>
          {isStaff && <SidebarLink to="/emails" icon={<Inbox className="size-4" />}>E-mails</SidebarLink>}
          {isStaff && <SidebarLink to="/ausencias" icon={<CalendarOff className="size-4" />}>Ausências</SidebarLink>}
          {isStaff && signatureEnabled && <SidebarLink to="/assinaturas" icon={<Signature className="size-4" />}>Assinaturas</SidebarLink>}
          {isManager && <SidebarLink to="/dashboard" icon={<LayoutDashboard className="size-4" />}>Dashboard</SidebarLink>}

          {isManager && (
            <>
              <p className="text-muted-foreground mt-4 hidden px-3 pb-1 text-[11px] font-semibold tracking-wider uppercase md:block">
                Administração
              </p>
              <SidebarLink to="/usuarios" icon={<Users className="size-4" />}>Usuários</SidebarLink>
              <SidebarLink to="/cargos" icon={<BriefcaseBusiness className="size-4" />}>Cargos</SidebarLink>
              <SidebarLink to="/categorias" icon={<Tags className="size-4" />}>Categorias</SidebarLink>
              <SidebarLink to="/tags" icon={<Tag className="size-4" />}>Tags</SidebarLink>
              <SidebarLink to="/feriados" icon={<CalendarDays className="size-4" />}>Feriados</SidebarLink>
              <SidebarLink to="/importacao" icon={<FileUp className="size-4" />}>Importação</SidebarLink>
              <SidebarLink to="/configuracoes" icon={<Settings className="size-4" />}>Configurações</SidebarLink>
            </>
          )}
        </nav>
        {user && <div className="mt-auto hidden border-t p-4 md:block">
          <p className="truncate text-sm font-semibold">{user.name}</p>
          <p className="mt-1 text-xs text-muted-foreground">{userRoleLabels[user.role]}</p>
          <Link to={CHANGE_PASSWORD_PATH} className="text-muted-foreground hover:text-foreground mt-3 inline-flex items-center gap-1.5 text-xs">
            <KeyRound className="size-3.5" /> Trocar senha
          </Link>
          {signatureEnabled && (
            <Link to="/assinatura" className="text-muted-foreground hover:text-foreground mt-2 flex items-center gap-1.5 text-xs">
              <PenLine className="size-3.5" /> Minha assinatura
            </Link>
          )}
          {/* Para quem dá suporte perguntar "qual versão está aí?" e ter resposta na tela. */}
          <p className="text-muted-foreground/70 mt-3 font-mono text-[11px]">OpsDesk {versionLabel()}</p>
        </div>}
      </aside>
      <header className="border-b bg-card/95">
        <div className="mx-auto flex min-h-16 max-w-screen-2xl flex-wrap items-center justify-between gap-3 px-4 py-3 lg:px-8">
          <span className="text-sm font-medium text-muted-foreground">{location.pathname === '/dashboard' ? 'Visão gerencial' : inAdmin ? 'Administração' : 'Central de chamados'}</span>
          <div className="flex flex-wrap items-center gap-3">
            <ThemeSelect />
            <NotificationBell />
            <Link to="/chamados/novo" className={cn(buttonVariants({ size: 'sm' }), 'hidden sm:inline-flex')}><Plus /> Novo chamado</Link>
            <Button variant="ghost" size="sm" onClick={() => void signOut()}><LogOut /> Sair</Button>
          </div>
        </div>
      </header>
      <main id="main-content" tabIndex={-1} className="mx-auto max-w-screen-2xl px-4 py-6 outline-none lg:px-8 lg:py-8">
        <Outlet />
      </main>
    </div>
  )
}

function SidebarLink({ to, icon, children }: { to: string; icon: ReactNode; children: string }) {
  return <NavLink to={to} className={({ isActive }) => cn(
    'flex items-center gap-3 rounded-lg px-3 py-2.5 text-sm transition-colors',
    isActive ? 'bg-primary/10 font-semibold text-primary' : 'text-muted-foreground hover:bg-muted hover:text-foreground',
  )}>{icon}{children}</NavLink>
}

/**
 * Atalho escondido: sete cliques no logotipo em menos de quatro segundos levam a `target`.
 * Os cliques comuns continuam indo para o início, como sempre.
 */
function useSecretClicks(target: string, needed = 7, windowMs = 4000) {
  const navigate = useNavigate()
  const clicks = useRef<number[]>([])

  return (event: MouseEvent) => {
    const now = Date.now()
    clicks.current = [...clicks.current.filter((at) => now - at < windowMs), now]

    if (clicks.current.length >= needed) {
      clicks.current = []
      event.preventDefault()
      navigate(target)
    }
  }
}
