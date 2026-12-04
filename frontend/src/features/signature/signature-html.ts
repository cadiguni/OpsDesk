/** Documento completo, com o charset declarado, para o arquivo baixado abrir com acento. */
export function documentOf(html: string) {
  return `<!DOCTYPE html>\n<html lang="pt-BR">\n<head><meta charset="utf-8"><title>Assinatura</title></head>\n<body style="margin: 12px; background: #fff;">\n${html}\n</body>\n</html>\n`
}

/**
 * Copia como HTML, que é o que o campo de assinatura do Outlook e do Gmail aceita ao colar, e
 * também como texto, para o campo que só aceita texto. Devolve falso onde o navegador não
 * permite — aí a tela oferece o arquivo.
 */
export async function copySignature(html: string): Promise<boolean> {
  if (typeof ClipboardItem === 'undefined' || !navigator.clipboard?.write) {
    return false
  }

  const text = plainTextOf(html)

  try {
    await navigator.clipboard.write([
      new ClipboardItem({
        'text/html': new Blob([html], { type: 'text/html' }),
        'text/plain': new Blob([text], { type: 'text/plain' }),
      }),
    ])

    return true
  } catch {
    return false
  }
}

/** Uma linha por quebra, linha de tabela ou parágrafo do modelo, sem as linhas vazias. */
export function plainTextOf(html: string) {
  const withBreaks = html.replace(/<br\s*\/?>|<\/(p|div|tr|li)>/gi, '$&\n')
  const text = new DOMParser().parseFromString(withBreaks, 'text/html').body.textContent ?? ''

  return text
    .split('\n')
    .map((line) => line.replace(/\s+/g, ' ').trim())
    .filter(Boolean)
    .join('\n')
}

export function downloadSignature(html: string, fileName = 'assinatura.html') {
  const url = URL.createObjectURL(new Blob([documentOf(html)], { type: 'text/html;charset=utf-8' }))
  const link = document.createElement('a')

  link.href = url
  link.download = fileName
  link.click()

  URL.revokeObjectURL(url)
}
