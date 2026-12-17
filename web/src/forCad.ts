import { useCallback, useState } from 'react'
import { useCad } from './cad'

/** Something that belongs to the CAD system it came from, such as a part just built there: hidden while
 * another system is chosen, and back again with its own. */
export function useForCad<T>(): [T | null, (value: T | null) => void] {
  const { id } = useCad()
  const [held, setHeld] = useState<{ cad: string; value: T } | null>(null)
  const set = useCallback((value: T | null) => setHeld(value === null ? null : { cad: id, value }), [id])
  return [held?.cad === id ? held.value : null, set]
}
