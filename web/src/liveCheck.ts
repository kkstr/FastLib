import { useEffect, useState } from 'react'
import type { Checked, DrawingSheet } from './api'
import { useCad } from './cad'
import { message } from './message'
import { UNREADABLE, unreadable } from './number'

/** Pause while a number or a name is being typed, so each keystroke doesn't ask. */
const TYPING_PAUSE = 150

export type LiveCheck<E> = {
  evaluation: E | null
  sheet: DrawingSheet | null
  /** Why there is no verdict on what is chosen now. */
  error: string | null
  /** The verdict is for what is chosen now, not for the choice before it. */
  current: boolean
  /** Asks again. Null when that wouldn't help. */
  again: (() => void) | null
}

/**
 * Checks the request whenever it changes. A menu or checkbox asks straight away; typing waits for a pause.
 * The answer for an older request is dropped when a newer one is on its way, and stays on the page only until
 * the newer one has an answer or fails. Another CAD system asks again: file names end differently.
 */
export function useLiveCheck<R, E>(request: R, check: (request: R) => Promise<Checked<E>>): LiveCheck<E> {
  const [answer, setAnswer] = useState<{ to: R; cad: string; checked: Checked<E> | null; error: string | null } | null>(null)
  const [tries, setTries] = useState(0)
  const cad = useCad().id
  const bad = unreadable(request)

  useEffect(() => {
    if (bad) return
    let active = true
    const focused = document.activeElement
    const typing = focused instanceof HTMLInputElement && focused.type !== 'checkbox' && focused.type !== 'radio'
    const timer = setTimeout(() => {
      check(request).then(
        (checked) => {
          if (active) setAnswer({ to: request, cad, checked, error: null })
        },
        (e: unknown) => {
          if (active) setAnswer({ to: request, cad, checked: null, error: message(e) })
        },
      )
    }, typing ? TYPING_PAUSE : 0)
    return () => {
      active = false
      clearTimeout(timer)
    }
  }, [request, bad, check, tries, cad])

  return {
    evaluation: answer?.checked?.evaluation ?? null,
    sheet: (!bad && answer?.checked?.sheet) || null,
    error: bad ? UNREADABLE : (answer?.error ?? null),
    current: !bad && answer?.to === request && answer.cad === cad,
    again: bad ? null : () => setTries((n) => n + 1),
  }
}
