import { documentOf } from '@/features/signature/signature-html'

/**
 * A assinatura como o programa de e-mail vai mostrá-la.
 *
 * Num iframe com `sandbox` vazio, e não injetada na página: o HTML vem do modelo do
 * administrador, e assim nada nele roda script nem enxerga a sessão — mesmo no `npm run dev`,
 * que não tem a CSP do nginx. Fundo branco fixo, porque é assim que a maioria dos e-mails
 * aparece, e o tema escuro do portal enganaria sobre o contraste.
 */
export function SignaturePreview({ html, title = 'Prévia da assinatura' }: { html: string; title?: string }) {
  return (
    <iframe
      title={title}
      sandbox=""
      srcDoc={documentOf(html)}
      className="h-56 w-full rounded-md border bg-white"
    />
  )
}
