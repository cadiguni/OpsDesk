import { useState } from 'react'
import { Copy, Download } from 'lucide-react'

import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { useMySignature } from '@/features/signature/queries'
import { copySignature, downloadSignature } from '@/features/signature/signature-html'
import { SignaturePreview } from '@/features/signature/signature-preview'
import { errorMessage } from '@/lib/api'

type CopyState = 'idle' | 'copied' | 'failed'

/**
 * Assinatura de e-mail montada com os dados da própria conta (especificação, seção 13.19). Não há
 * campo para preencher: nome e cargo vêm do cadastro, e o modelo é do administrador. Nada é
 * enviado por e-mail — a pessoa copia ou baixa.
 */
export function MySignature() {
  const signature = useMySignature()
  const [copy, setCopy] = useState<CopyState>('idle')

  return (
    <div className="max-w-3xl space-y-6">
      <div>
        <h1 className="text-xl font-semibold tracking-tight">Minha assinatura</h1>
        <p className="text-muted-foreground text-sm">A assinatura de e-mail montada com os dados da sua conta.</p>
      </div>

      {signature.isPending && <p className="text-muted-foreground text-sm">Carregando…</p>}

      {signature.isError && (
        <p role="alert" className="text-destructive text-sm">
          {errorMessage(signature.error, 'Não foi possível carregar a assinatura.')}
        </p>
      )}

      {signature.data && !signature.data.enabled && (
        <p className="text-muted-foreground text-sm">O gerador de assinatura não está disponível. Quem o liga é o administrador.</p>
      )}

      {signature.data?.enabled && signature.data.html && (
        <>
          <Card>
            <CardHeader>
              <CardTitle>Sua assinatura</CardTitle>
              <CardDescription>
                Nome e cargo vêm do seu cadastro. Se algo estiver errado — o cargo, a foto, a altura do texto —, peça a correção
                à equipe de atendimento em vez de editar a assinatura: assim ela continua igual à dos colegas, e a correção fica
                gravada para a próxima vez.
              </CardDescription>
            </CardHeader>
            <CardContent className="grid gap-4">
              {signature.data.missingJobTitle && (
                <p role="note" className="text-sm text-amber-700 dark:text-amber-400">
                  Sua conta está sem cargo, e a assinatura sai sem ele. Peça à equipe de atendimento para incluí-lo.
                </p>
              )}

              <SignaturePreview html={signature.data.html} />

              <div className="flex flex-wrap gap-2">
                <Button
                  type="button"
                  onClick={async () => setCopy((await copySignature(signature.data.html!)) ? 'copied' : 'failed')}
                >
                  <Copy /> Copiar assinatura
                </Button>
                <Button type="button" variant="outline" onClick={() => downloadSignature(signature.data.html!)}>
                  <Download /> Baixar arquivo
                </Button>
              </div>

              {copy === 'copied' && (
                <p role="status" className="text-sm text-emerald-600 dark:text-emerald-400">
                  Assinatura copiada. Agora é só colar no campo de assinatura do seu e-mail.
                </p>
              )}

              {copy === 'failed' && (
                <p role="alert" className="text-destructive text-sm">
                  O navegador não deixou copiar. Baixe o arquivo, abra-o no navegador, selecione tudo e copie de lá.
                </p>
              )}
            </CardContent>
          </Card>

          <Card>
            <CardHeader>
              <CardTitle>Como usar</CardTitle>
            </CardHeader>
            <CardContent className="grid gap-4 text-sm">
              <div>
                <p className="font-medium">Outlook (na web ou o novo Outlook)</p>
                <ol className="text-muted-foreground mt-1 list-decimal space-y-1 pl-5">
                  <li>Clique em Copiar assinatura, acima.</li>
                  <li>No Outlook, abra Configurações, depois Contas e Assinaturas.</li>
                  <li>Crie uma assinatura nova, ou apague a antiga, e cole no campo de texto.</li>
                  <li>Escolha a assinatura para mensagens novas e para respostas, e salve.</li>
                </ol>
              </div>
              <div>
                <p className="font-medium">Gmail</p>
                <ol className="text-muted-foreground mt-1 list-decimal space-y-1 pl-5">
                  <li>Clique em Copiar assinatura, acima.</li>
                  <li>No Gmail, abra Configurações, Ver todas as configurações, aba Geral, seção Assinatura.</li>
                  <li>Crie uma assinatura, cole no campo de texto e salve no fim da página.</li>
                </ol>
              </div>
              <p className="text-muted-foreground">
                Outro programa: baixe o arquivo, abra-o no navegador, selecione tudo (Ctrl+A), copie e cole no campo de assinatura
                dele.
              </p>
            </CardContent>
          </Card>
        </>
      )}
    </div>
  )
}
