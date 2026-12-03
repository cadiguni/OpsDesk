import { z } from 'zod'

/** Os limites de SaveCategoryRequestValidator, no backend. */
export const maxKeywords = 40
export const maxKeywordLength = 60

/**
 * As palavras-chave como a pessoa digitou no campo: separadas por vírgula ou por linha.
 * Vazias somem; repetidas e acentos o backend resolve.
 */
export function parseKeywords(text: string): string[] {
  return text
    .split(/[,\n]/)
    .map((keyword) => keyword.trim())
    .filter((keyword) => keyword.length > 0)
}

/** Espelha SaveCategoryRequestValidator do backend, que é quem manda. */
export const saveCategorySchema = z.object({
  name: z
    .string()
    .trim()
    .min(1, 'Informe o nome da categoria.')
    .max(100, 'O nome pode ter no máximo 100 caracteres.'),
  description: z.string().trim().max(500, 'A descrição pode ter no máximo 500 caracteres.'),
  keywords: z
    .string()
    .refine((text) => parseKeywords(text).length <= maxKeywords, {
      message: `Use no máximo ${maxKeywords} palavras-chave.`,
    })
    .refine((text) => parseKeywords(text).every((keyword) => keyword.length <= maxKeywordLength), {
      message: `Cada palavra-chave pode ter no máximo ${maxKeywordLength} caracteres.`,
    }),
})

export type SaveCategoryFields = z.infer<typeof saveCategorySchema>
