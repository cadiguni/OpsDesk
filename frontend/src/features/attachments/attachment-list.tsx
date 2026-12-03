import { useEffect, useRef, useState } from 'react'
import { ChevronLeft, ChevronRight, Download, FileText, Image as ImageIcon, LockKeyhole, X } from 'lucide-react'

import { fetchAttachmentBlob } from '@/features/tickets/api'
import type { Attachment } from '@/features/tickets/types'
import { formatFileSize } from '@/features/attachments/pending-attachment'
import { cn } from '@/lib/utils'

/**
 * Anexos já gravados, na conversa do chamado.
 *
 * Imagem ganha miniatura porque é o que mais chega — print de erro — e porque abrir um
 * arquivo para descobrir que era a tela errada custa mais do que vale. Clicar na
 * miniatura amplia a imagem na própria tela, sem baixar; baixar fica como botão do
 * visualizador. O resto é linha com nome, tamanho e download.
 *
 * O conteúdo é buscado com o token no cabeçalho e vira URL de objeto local: apontar
 * `src` direto para a API não funcionaria, porque o navegador não manda o Authorization
 * ao carregar imagem.
 */
export function AttachmentList({ attachments }: { attachments: Attachment[] }) {
  const [viewing, setViewing] = useState<string | null>(null)

  if (attachments.length === 0) {
    return null
  }

  const images = attachments.filter((attachment) => attachment.isImage)
  const viewed = images.find((attachment) => attachment.id === viewing)

  return (
    <>
      <ul className="mt-3 flex flex-wrap gap-2">
        {attachments.map((attachment) => (
          <li key={attachment.id}>
            {attachment.isImage ? (
              <ImageAttachment attachment={attachment} onOpen={() => setViewing(attachment.id)} />
            ) : (
              <FileAttachment attachment={attachment} />
            )}
          </li>
        ))}
      </ul>

      {viewed && <ImageViewer images={images} current={viewed} onChange={setViewing} onClose={() => setViewing(null)} />}
    </>
  )
}

function ImageAttachment({ attachment, onOpen }: { attachment: Attachment; onOpen: () => void }) {
  const url = useAttachmentUrl(attachment.id)

  return (
    <figure
      className={cn(
        'w-40 overflow-hidden rounded-lg border',
        attachment.isInternal && 'border-sla-due-soon/50',
      )}
    >
      <button
        type="button"
        onClick={onOpen}
        className="bg-muted block h-28 w-full cursor-zoom-in"
        aria-label={`Ver ${attachment.fileName}`}
      >
        {url ? (
          <img src={url} alt={attachment.fileName} className="h-28 w-full object-cover" />
        ) : (
          <span className="text-muted-foreground grid h-28 place-items-center">
            <ImageIcon className="size-5" />
          </span>
        )}
      </button>

      <figcaption className="text-muted-foreground flex items-center gap-1 px-2 py-1.5 text-xs">
        {attachment.isInternal && <InternalMark className="size-3" />}
        <span className="truncate">{attachment.fileName}</span>
      </figcaption>
    </figure>
  )
}

function FileAttachment({ attachment }: { attachment: Attachment }) {
  return (
    <button
      type="button"
      onClick={() => void download(attachment)}
      className={cn(
        'flex items-center gap-2 rounded-lg border px-3 py-2 text-xs transition-colors',
        'hover:border-primary/40 hover:bg-accent/40',
        attachment.isInternal && 'border-sla-due-soon/50',
      )}
    >
      {attachment.isInternal ? (
        <InternalMark className="size-4" />
      ) : (
        <FileText className="text-muted-foreground size-4 shrink-0" />
      )}

      <span className="max-w-52 truncate font-medium">{attachment.fileName}</span>
      <span className="text-muted-foreground">{formatFileSize(attachment.sizeInBytes)}</span>
      <Download className="text-muted-foreground size-3.5 shrink-0" />
    </button>
  )
}

/**
 * A imagem em tamanho real, por cima da tela.
 *
 * Esc ou clique fora fecha; as setas passam para a imagem anterior ou seguinte da mesma
 * mensagem. O foco vai para o botão de fechar ao abrir e volta para onde estava ao fechar,
 * para quem navega pelo teclado não se perder na página.
 */
function ImageViewer({
  images,
  current,
  onChange,
  onClose,
}: {
  images: Attachment[]
  current: Attachment
  onChange: (id: string) => void
  onClose: () => void
}) {
  const index = images.indexOf(current)
  const url = useAttachmentUrl(current.id)
  const closeButton = useRef<HTMLButtonElement>(null)

  const previous = images[index - 1] ?? null
  const next = images[index + 1] ?? null

  useEffect(() => {
    const returnTo = document.activeElement instanceof HTMLElement ? document.activeElement : null
    closeButton.current?.focus()

    return () => returnTo?.focus()
  }, [])

  useEffect(() => {
    function onKey(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        onClose()
      } else if (event.key === 'ArrowLeft' && previous) {
        onChange(previous.id)
      } else if (event.key === 'ArrowRight' && next) {
        onChange(next.id)
      }
    }

    document.addEventListener('keydown', onKey)

    return () => document.removeEventListener('keydown', onKey)
  }, [onClose, onChange, previous, next])

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label={current.fileName}
      className="fixed inset-0 z-50 flex flex-col bg-black/85"
      onClick={(event) => {
        if (event.target === event.currentTarget) {
          onClose()
        }
      }}
    >
      <div className="flex items-center gap-2 px-4 py-3 text-sm text-white">
        {current.isInternal && <InternalMark className="size-4" />}
        <span className="min-w-0 flex-1 truncate">{current.fileName}</span>
        {images.length > 1 && (
          <span className="text-white/70">
            {index + 1} de {images.length}
          </span>
        )}
        <button
          type="button"
          onClick={() => void download(current)}
          className="flex items-center gap-1.5 rounded-md px-2 py-1 hover:bg-white/15"
        >
          <Download className="size-4" /> Baixar
        </button>
        <button
          ref={closeButton}
          type="button"
          onClick={onClose}
          aria-label="Fechar"
          className="rounded-md p-1 hover:bg-white/15"
        >
          <X className="size-5" />
        </button>
      </div>

      <div
        className="relative flex min-h-0 flex-1 items-center justify-center px-14 pb-6"
        onClick={(event) => {
          if (event.target === event.currentTarget) {
            onClose()
          }
        }}
      >
        {url ? (
          <img src={url} alt={current.fileName} className="max-h-full max-w-full rounded object-contain shadow-2xl" />
        ) : (
          <span className="text-sm text-white/70">Carregando…</span>
        )}

        {previous && (
          <button
            type="button"
            onClick={() => onChange(previous.id)}
            aria-label="Imagem anterior"
            className="absolute left-3 rounded-full bg-white/10 p-2 text-white hover:bg-white/25"
          >
            <ChevronLeft className="size-6" />
          </button>
        )}
        {next && (
          <button
            type="button"
            onClick={() => onChange(next.id)}
            aria-label="Próxima imagem"
            className="absolute right-3 rounded-full bg-white/10 p-2 text-white hover:bg-white/25"
          >
            <ChevronRight className="size-6" />
          </button>
        )}
      </div>
    </div>
  )
}

/**
 * Cadeado do anexo interno, com texto para leitor de tela. A cor e o ícone sozinhos não
 * chegam a quem não enxerga a tela — e confundir anexo interno com público é justamente o
 * erro que a marca existe para evitar.
 */
function InternalMark({ className }: { className: string }) {
  return (
    <>
      <LockKeyhole aria-hidden className={cn('text-sla-due-soon shrink-0', className)} />
      <span className="sr-only">Anexo interno: </span>
    </>
  )
}

/** Baixa o conteúdo e entrega ao navegador com o nome original. */
async function download(attachment: Attachment) {
  const blob = await fetchAttachmentBlob(attachment.id)
  const url = URL.createObjectURL(blob)

  const link = document.createElement('a')
  link.href = url
  link.download = attachment.fileName
  link.click()

  URL.revokeObjectURL(url)
}

/**
 * URL local para a miniatura.
 *
 * A URL de objeto precisa ser revogada: sem isso o blob fica preso na memória da aba
 * enquanto ela estiver aberta, e uma conversa com muitos prints vai acumulando.
 */
function useAttachmentUrl(id: string): string | null {
  const [url, setUrl] = useState<string | null>(null)

  useEffect(() => {
    let objectUrl: string | null = null
    let cancelled = false

    void fetchAttachmentBlob(id)
      .then((blob) => {
        if (cancelled) {
          return
        }

        objectUrl = URL.createObjectURL(blob)
        setUrl(objectUrl)
      })
      .catch(() => {
        // A miniatura cai para o ícone genérico; o download continua disponível.
      })

    return () => {
      cancelled = true

      if (objectUrl) {
        URL.revokeObjectURL(objectUrl)
      }
    }
  }, [id])

  return url
}
