import { useEffect, useState } from 'react'
import { Copy, Download, Minus, Plus } from 'lucide-react'
import { Link, useSearchParams } from 'react-router-dom'

import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Field } from '@/components/ui/field'
import { Input } from '@/components/ui/input'
import { Textarea } from '@/components/ui/textarea'
import { useSession } from '@/features/auth/session-context'
import { verticalOffsetRange, type PersonSignature, type SignatureAdjustment } from '@/features/signature/api'
import { useAdjustPersonSignature, usePersonSignature, usePreviewPersonSignature } from '@/features/signature/queries'
import { copySignature, downloadSignature } from '@/features/signature/signature-html'
import { SignaturePreview } from '@/features/signature/signature-preview'
import { useUsers } from '@/features/tickets/queries'
import { errorMessage } from '@/lib/api'
import { cn } from '@/lib/utils'

/**
 * Gerador de assinaturas da equipe (especificação, seção 13.20): a assinatura de qualquer pessoa, com
 * a correção que a equipe grava quando o cadastro ou a foto não dão a assinatura certa. A pessoa
 * vem na URL (`?pessoa=`), para o link levar direto a ela.
 */
export function SignatureGeneratorPage() {
  const { isStaff } = useSession()
  const [params, setParams] = useSearchParams()
  const userId = params.get('pessoa')

  if (!isStaff) {
    return <p className="text-muted-foreground text-sm">Apenas a equipe gera assinaturas de outras pessoas.</p>
  }

  return (
    <div className="max-w-5xl space-y-6">
      <div>
        <h1 className="text-xl font-semibold tracking-tight">Assinaturas</h1>
        <p className="text-muted-foreground text-sm">
          Gere a assinatura de e-mail de qualquer pessoa e, se precisar, corrija o nome, o cargo, a foto ou a altura do texto.
        </p>
      </div>

      <div className="grid gap-6 lg:grid-cols-[18rem_1fr]">
        <PersonPicker selected={userId} onSelect={(id) => setParams({ pessoa: id })} />
        {userId ? (
          <PersonSignaturePanel userId={userId} />
        ) : (
          <p className="text-muted-foreground text-sm">Escolha uma pessoa para ver a assinatura dela.</p>
        )}
      </div>
    </div>
  )
}

function PersonPicker({ selected, onSelect }: { selected: string | null; onSelect: (id: string) => void }) {
  const [search, setSearch] = useState('')
  const [term, setTerm] = useState('')
  const users = useUsers(true, term)

  // A busca vai ao servidor; esperar a digitação parar evita uma consulta por tecla.
  useEffect(() => {
    const timer = setTimeout(() => setTerm(search.trim()), 300)

    return () => clearTimeout(timer)
  }, [search])

  return (
    <Card className="self-start">
      <CardContent className="grid gap-3 pt-6">
        <Input
          aria-label="Buscar pessoa"
          placeholder="Nome ou e-mail"
          value={search}
          onChange={(event) => setSearch(event.target.value)}
        />

        {users.isPending && <p className="text-muted-foreground text-sm">Carregando…</p>}

        {users.isError && (
          <p role="alert" className="text-destructive text-sm">
            {errorMessage(users.error, 'Não foi possível carregar as pessoas.')}
          </p>
        )}

        {users.data?.length === 0 && <p className="text-muted-foreground text-sm">Ninguém encontrado.</p>}

        <ul aria-label="Pessoas" className="grid max-h-[28rem] gap-1 overflow-y-auto">
          {users.data?.map((person) => (
            <li key={person.id}>
              <button
                type="button"
                aria-current={person.id === selected ? 'true' : undefined}
                onClick={() => onSelect(person.id)}
                className={cn(
                  'w-full rounded-md px-3 py-2 text-left text-sm transition-colors',
                  person.id === selected ? 'bg-primary/10 text-primary' : 'hover:bg-muted',
                )}
              >
                <span className="block truncate font-medium">{person.name}</span>
                <span className="text-muted-foreground block truncate text-xs">{person.email}</span>
              </button>
            </li>
          ))}
        </ul>
      </CardContent>
    </Card>
  )
}

function PersonSignaturePanel({ userId }: { userId: string }) {
  const signature = usePersonSignature(userId)
  // Aqui, e não no editor: ele remonta com o que voltou da gravação, e o aviso sumiria junto.
  const save = useAdjustPersonSignature(userId)

  if (signature.isPending) {
    return <p className="text-muted-foreground text-sm">Carregando…</p>
  }

  if (signature.isError) {
    return (
      <p role="alert" className="text-destructive text-sm">
        {errorMessage(signature.error, 'Não foi possível montar a assinatura.')}
      </p>
    )
  }

  // Remonta com o que voltou da gravação, para os campos mostrarem a correção gravada.
  return (
    <SignatureEditor key={`${userId}:${JSON.stringify(signature.data.adjustment)}`} signature={signature.data} save={save} />
  )
}

type Draft = { name: string; jobTitle: string; photoUrl: string; verticalOffset: string }

function draftOf(adjustment: SignatureAdjustment): Draft {
  return {
    name: adjustment.name ?? '',
    jobTitle: adjustment.jobTitle ?? '',
    photoUrl: adjustment.photoUrl ?? '',
    verticalOffset: adjustment.verticalOffset === null ? '' : String(adjustment.verticalOffset),
  }
}

function adjustmentOf(draft: Draft): SignatureAdjustment {
  const offset = draft.verticalOffset.trim()

  return {
    name: draft.name.trim() || null,
    jobTitle: draft.jobTitle.trim() || null,
    photoUrl: draft.photoUrl.trim() || null,
    verticalOffset: offset === '' || Number.isNaN(Number(offset)) ? null : Math.trunc(Number(offset)),
  }
}

type CopyState = 'idle' | 'copied' | 'failed'

function SignatureEditor({
  signature,
  save,
}: {
  signature: PersonSignature
  save: ReturnType<typeof useAdjustPersonSignature>
}) {
  const [draft, setDraft] = useState(() => draftOf(signature.adjustment))
  const [manualHtml, setManualHtml] = useState<string | null>(null)
  const [copy, setCopy] = useState<CopyState>('idle')
  const preview = usePreviewPersonSignature(signature.userId)
  const { mutate: showPreview, reset: resetPreview } = preview

  const adjustment = adjustmentOf(draft)
  const draftKey = JSON.stringify(adjustment)
  const dirty = draftKey !== JSON.stringify(signature.adjustment)
  const hasAdjustment = Object.values(signature.adjustment).some((value) => value !== null)
  const generatedHtml = dirty ? (preview.data?.html ?? signature.html) : signature.html
  const html = manualHtml ?? generatedHtml
  const offset = adjustment.verticalOffset ?? signature.defaultVerticalOffset
  const login = signature.email.split('@')[0]

  // A prévia acompanha a digitação, sem gravar.
  useEffect(() => {
    if (!dirty) {
      resetPreview()

      return
    }

    const timer = setTimeout(() => showPreview(JSON.parse(draftKey) as SignatureAdjustment), 300)

    return () => clearTimeout(timer)
  }, [dirty, draftKey, showPreview, resetPreview])

  const set = (field: keyof Draft) => (event: { target: { value: string } }) => {
    setCopy('idle')
    setDraft((current) => ({ ...current, [field]: event.target.value }))
  }

  const nudge = (delta: number) => {
    const next = Math.min(verticalOffsetRange.max, Math.max(verticalOffsetRange.min, offset + delta))
    setCopy('idle')
    setDraft((current) => ({ ...current, verticalOffset: String(next) }))
  }

  return (
    <div className="grid gap-6">
      <Card>
        <CardHeader>
          <CardTitle>Assinatura de {signature.accountName}</CardTitle>
          <CardDescription>{signature.email}</CardDescription>
        </CardHeader>
        <CardContent className="grid gap-4">
          {signature.missingJobTitle && !dirty && (
            <p role="note" className="text-sm text-amber-700 dark:text-amber-400">
              A assinatura sai sem cargo: a conta não tem um. Preencha o cargo abaixo, ou cadastre-o em Usuários.
            </p>
          )}

          <SignaturePreview html={html} />

          {preview.isError && (
            <p role="alert" className="text-destructive text-sm">
              {errorMessage(preview.error, 'Não foi possível montar a prévia.')}
            </p>
          )}

          <div className="flex flex-wrap gap-2">
            <Button type="button" onClick={async () => setCopy((await copySignature(html)) ? 'copied' : 'failed')}>
              <Copy /> Copiar assinatura
            </Button>
            <Button type="button" variant="outline" onClick={() => downloadSignature(html, `assinatura-${login}.html`)}>
              <Download /> Baixar arquivo
            </Button>
            {manualHtml === null ? (
              <Button type="button" variant="ghost" onClick={() => setManualHtml(generatedHtml)}>
                Editar HTML
              </Button>
            ) : (
              <Button type="button" variant="ghost" onClick={() => setManualHtml(null)}>
                Descartar edição do HTML
              </Button>
            )}
          </div>

          {copy === 'copied' && (
            <p role="status" className="text-sm text-emerald-600 dark:text-emerald-400">
              Assinatura copiada. Agora é só colar no campo de assinatura do e-mail.
            </p>
          )}

          {copy === 'failed' && (
            <p role="alert" className="text-destructive text-sm">
              O navegador não deixou copiar. Baixe o arquivo, abra-o no navegador, selecione tudo e copie de lá.
            </p>
          )}

          {manualHtml !== null && (
            <div className="grid gap-1 text-sm">
              <Textarea
                aria-label="HTML da assinatura"
                className="min-h-56 font-mono text-xs"
                spellCheck={false}
                value={manualHtml}
                onChange={(event) => {
                  setCopy('idle')
                  setManualHtml(event.target.value)
                }}
              />
              <p className="text-muted-foreground">
                A edição do HTML vale só para esta cópia e não é gravada: a pessoa não a vê em &quot;Minha assinatura&quot;.
                Para uma correção que fica, use os campos abaixo.
              </p>
            </div>
          )}
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>Correção desta pessoa</CardTitle>
          <CardDescription>
            Para quando o cadastro ou a foto não dão a assinatura certa. Campo vazio usa o de sempre, mostrado em cinza. A
            correção fica gravada e vale também em &quot;Minha assinatura&quot;, da própria pessoa. O cadastro não muda.
          </CardDescription>
        </CardHeader>
        <CardContent>
          <form
            className="grid gap-4"
            onSubmit={(event) => {
              event.preventDefault()
              save.mutate(adjustment)
            }}
          >
            <div className="grid gap-4 sm:grid-cols-2">
              <Field label="Nome">
                {(field) => <Input {...field} placeholder={signature.accountName} value={draft.name} onChange={set('name')} />}
              </Field>
              <Field label="Cargo">
                {(field) => (
                  <Input
                    {...field}
                    placeholder={signature.accountJobTitle ?? 'Sem cargo no cadastro'}
                    value={draft.jobTitle}
                    onChange={set('jobTitle')}
                  />
                )}
              </Field>
            </div>

            <Field
              label="Endereço da foto"
              hint="Endereço completo, em https://, para quando a foto desta pessoa tem outro nome de arquivo."
            >
              {(field) => (
                <Input
                  {...field}
                  inputMode="url"
                  placeholder={signature.defaultPhotoUrl ?? 'Sem foto configurada'}
                  value={draft.photoUrl}
                  onChange={set('photoUrl')}
                />
              )}
            </Field>

            <Field
              label="Ajuste vertical do texto, em pixels"
              hint={
                signature.templateUsesVerticalOffset
                  ? `Quanto o texto desce para ficar na altura da foto. Mais desce, menos sobe. O padrão é ${signature.defaultVerticalOffset}.`
                  : 'O modelo não usa {ajuste_vertical}, e este valor não muda nada. Quem ajusta o modelo é o administrador, em Configurações, aba Assinatura.'
              }
            >
              {(field) => (
                <div className="flex items-center gap-2">
                  <Button type="button" variant="outline" size="icon" aria-label="Subir o texto" onClick={() => nudge(-1)}>
                    <Minus />
                  </Button>
                  <Input
                    {...field}
                    type="number"
                    className="w-28"
                    min={verticalOffsetRange.min}
                    max={verticalOffsetRange.max}
                    placeholder={String(signature.defaultVerticalOffset)}
                    value={draft.verticalOffset}
                    onChange={set('verticalOffset')}
                  />
                  <Button type="button" variant="outline" size="icon" aria-label="Descer o texto" onClick={() => nudge(1)}>
                    <Plus />
                  </Button>
                </div>
              )}
            </Field>

            {save.isError && (
              <p role="alert" className="text-destructive text-sm">
                {errorMessage(save.error, 'Não foi possível gravar a correção.')}
              </p>
            )}

            {save.isSuccess && !dirty && (
              <p role="status" className="text-sm text-emerald-600 dark:text-emerald-400">
                Correção gravada.
              </p>
            )}

            <div className="flex flex-wrap gap-2">
              <Button type="submit" disabled={!dirty || save.isPending}>
                {save.isPending ? 'Gravando…' : 'Gravar correção'}
              </Button>
              <Button
                type="button"
                variant="ghost"
                disabled={!hasAdjustment && !dirty}
                onClick={() => setDraft(draftOf({ name: null, jobTitle: null, photoUrl: null, verticalOffset: null }))}
              >
                Limpar campos
              </Button>
            </div>

            <p className="text-muted-foreground text-sm">
              O cargo pode também ser cadastrado na conta, em <Link to="/usuarios" className="underline">Usuários</Link>{' '}
              (administrador): aí vale para tudo, e não só para a assinatura.
            </p>
          </form>
        </CardContent>
      </Card>
    </div>
  )
}
