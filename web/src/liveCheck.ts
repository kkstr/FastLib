import { useEffect, useState } from 'react'
import type { Checked } from './api'
import { useCad } from './cad'
import { message } from './message'

/** Pause while a number or a name is being typed, so each keystroke doesn't ask. */
const TYPING_PAUSE = 150

/**
 * Checks the request whenever it changes. A menu or checkbox asks straight away; typing waits for a pause.
 * The answer for an older request is dropped when a newer one is on its way. Another CAD system asks again:
 * file names end differently.
 */
export function useLiveCheck<R, E>(
  request: R,
  check: (request: R) => Promise<Checked<E>>,
  onError: (message: string) => void,
  /** Change it to ask again with the same request. */
  refresh: unknown = null,
) {
  const [checked, setChecked] = useState<Checked<E> | null>(null)
  const cad = useCad().id

  useEffect(() => {
    let active = true
    const focused = document.activeElement
    const typing = focused instanceof HTMLInputElement && focused.type !== 'checkbox' && focused.type !== 'radio'
    const timer = setTimeout(() => {
      check(request).then(
        (c) => {
          if (active) setChecked(c)
        },
        (e: unknown) => {
          if (active) onError(message(e))
        },
      )
    }, typing ? TYPING_PAUSE : 0)
    return () => {
      active = false
      clearTimeout(timer)
    }
  }, [request, check, onError, refresh, cad])

  return checked
}
