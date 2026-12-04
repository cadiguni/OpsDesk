import { useEffect, useState } from 'react'

import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Field } from '@/components/ui/field'
import { Input } from '@/components/ui/input'
import { Textarea } from '@/components/ui/textarea'
import { useSession } from '@/features/auth/session-context'
import { SettingsTabs } from '@/features/settings/settings-tabs'
import { signatureFields, type SignatureSettings } from '@/features/signature/api'
import { usePreviewSignature, useSignatureSettings, useUpdateSignatureSettings } from '@/features/signature/queries'
import { SignaturePreview } from '@/features/signature/signature-preview'
import { errorMessage } from '@/lib/api'

/** Gerador de assinatura de e-mail (README, seção 13.19): liga, desliga e mantém o modelo. Só administrador. */
export function SignatureSettingsPage() {
  const { role } = useSession()
  const settings = useSignatureSettings(role === 'Manager')
  // Aqui, e não no formulário, pelo mesmo motivo da aba de SLA: o formulário remonta com o
  // que voltou da gravação, e o aviso de "salvo" sumiria junto.
  const update = useUpdateSignatureSettings()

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

      {settings.isPending && <p className="text-muted-foreground text-sm">Carregando…</p>}

      {settings.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(settings.error, 'Não foi possível carregar a configuração.')}
        </p>
      )}

      {settings.data && <SignatureForm key={JSON.stringify(settings.data)} settings={settings.data} update={update} />}
    </div>
  )
}

function SignatureForm({
  settings,
  update,
}: {
  settings: SignatureSettings
  update: ReturnType<typeof useUpdateSignatureSettings>
}) {
  const [enabled, setEnabled] = useState(settings.enabled)
  const [template, setTemplate] = useState(settings.template)
  const [photoUrl, setPhotoUrl] = useState(settings.photoUrl ?? '')
  const preview = usePreviewSignature()
  const { mutate: showPreview } = preview
  const draft = { template, photoUrl: photoUrl.trim() || null }

  // A prévia do que está gravado já aparece ao abrir a aba; depois, só quando pedida.
  useEffect(
    () => showPreview({ template: settings.template, photoUrl: settings.photoUrl }),
    [showPreview, settings.template, settings.photoUrl],
  )

  return (
    <form
      className="grid max-w-3xl gap-6"
      onSubmit={(event) => {
        event.preventDefault()
        update.mutate({ enabled, ...draft })
      }}
    >
      <Card>
        <CardHeader>
          <CardTitle>Gerador de assinatura</CardTitle>
          <CardDescription>
            Cada pessoa encontra em &quot;Minha assinatura&quot; a assinatura de e-mail montada com o próprio nome, cargo e
            e-mail, para copiar ou baixar. Ninguém recebe nada por e-mail, e não há o que preencher: nome e cargo vêm do cadastro,
            em Usuários.
          </CardDescription>
        </CardHeader>
        <CardContent className="text-sm">
          <label className="flex items-center gap-2 font-medium">
            <input
              type="checkbox"
              className="size-4"
              checked={enabled}
              onChange={(event) => setEnabled(event.target.checked)}
            />
            Oferecer o gerador de assinatura
          </label>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>Foto</CardTitle>
          <CardDescription>
            Endereço da foto de cada pessoa, com <code>{'{usuario}'}</code> no lugar do login — a parte do e-mail antes da arroba.
            Precisa ser público e começar por <code>https://</code>: a assinatura é lida fora da empresa. Vazio, a assinatura sai
            sem foto.
          </CardDescription>
        </CardHeader>
        <CardContent>
          <Field label="Endereço da foto" hint="Por exemplo, https://sua-empresa.com/fotos/{usuario}.png">
            {(field) => (
              <Input
                {...field}
                inputMode="url"
                placeholder="https://sua-empresa.com/fotos/{usuario}.png"
                value={photoUrl}
                onChange={(event) => setPhotoUrl(event.target.value)}
              />
            )}
          </Field>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>Modelo</CardTitle>
          <CardDescription>
            HTML com estilo em linha (<code>style=&quot;…&quot;</code>), que é o que os programas de e-mail respeitam. Imagem
            precisa de endereço público, com <code>https://</code>: a assinatura vai para fora da empresa.
          </CardDescription>
        </CardHeader>
        <CardContent className="grid gap-4 text-sm">
          <div>
            <p className="font-medium">Campos</p>
            <dl className="text-muted-foreground mt-1 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
              {signatureFields.map(({ field, meaning }) => (
                <div key={field} className="contents">
                  <dt>
                    <code className="text-foreground">{field}</code>
                  </dt>
                  <dd>{meaning}</dd>
                </div>
              ))}
            </dl>
          </div>

          <Textarea
            aria-label="Modelo da assinatura"
            className="min-h-72 font-mono text-xs"
            spellCheck={false}
            value={template}
            onChange={(event) => setTemplate(event.target.value)}
          />

          <div className="flex flex-wrap gap-2">
            <Button type="button" variant="outline" disabled={preview.isPending} onClick={() => preview.mutate(draft)}>
              Pré-visualizar
            </Button>
            <Button
              type="button"
              variant="ghost"
              disabled={template === settings.defaultTemplate}
              onClick={() => setTemplate(settings.defaultTemplate)}
            >
              Restaurar modelo padrão
            </Button>
          </div>

          {preview.isError && (
            <p role="alert" className="text-destructive">
              {errorMessage(preview.error, 'Não foi possível montar a prévia.')}
            </p>
          )}

          {preview.data && (
            <div className="grid gap-1">
              <p className="text-muted-foreground">Prévia com os seus dados:</p>
              <SignaturePreview html={preview.data} />
            </div>
          )}
        </CardContent>
      </Card>

      {update.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(update.error, 'Não foi possível salvar.')}
        </p>
      )}

      {update.isSuccess && (
        <p role="status" className="text-sm text-emerald-600 dark:text-emerald-400">
          {update.data.enabled ? 'Salvo. A assinatura já está em "Minha assinatura".' : 'Salvo. O gerador está desligado.'}
        </p>
      )}

      <div>
        <Button type="submit" disabled={update.isPending}>
          {update.isPending ? 'Salvando…' : 'Salvar'}
        </Button>
      </div>
    </form>
  )
}
