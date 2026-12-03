import { useEffect, useState } from 'react'

/**
 * O valor, só depois de ficar parado por `delay` milissegundos. Serve para consultar o
 * servidor enquanto a pessoa digita sem uma requisição por tecla.
 */
export function useDebouncedValue<T>(value: T, delay: number): T {
  const [debounced, setDebounced] = useState(value)

  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delay)

    return () => window.clearTimeout(timer)
  }, [value, delay])

  return debounced
}
