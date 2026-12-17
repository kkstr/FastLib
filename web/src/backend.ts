import { useCallback, useEffect, useState } from 'react'
import { api, type CadStatus, type CadSystem } from './api'
import type { Look } from './cad'

/** What a CAD system last answered: its status, or why the question failed. */
export type CadStatuses = Record<string, CadStatus | string | undefined>

export const isOpen = (status: CadStatus | string | undefined) => typeof status === 'object' && status.isConnected

/** The CAD system a look is modelled on. NX has no adapter, so its look leans on SOLIDWORKS. */
const ownOf = (look: Look) => (look === 'inventor' ? 'inventor' : 'solidworks')

/**
 * The automatic choice. The one in use stays while it is open, so parts never start going somewhere else
 * because a second program was started. Otherwise the one that is open; with several, the one the look is
 * modelled on. With none open, that one too (it is what "Connect" then starts).
 */
function pick(open: string[], own: string, inUse: string | null) {
  if (inUse && open.includes(inUse)) return inUse
  if (open.length > 0) return open.includes(own) ? own : open[0]
  return own
}

/**
 * Which CAD system builds the parts, whatever the page looks like: chosen in the title bar's menu, or
 * automatically from what is open. While something is being built it does not change.
 */
export function useBackend(systems: CadSystem[], look: Look, busy: boolean) {
  const [statuses, setStatuses] = useState<CadStatuses>({})
  const [choice, setChoice] = useState<string | null>(null) // from the menu; null is automatic
  const [inUse, setInUse] = useState<string | null>(null)
  const [answered, setAnswered] = useState(false) // the question asked when several are open
  const [asked, setAsked] = useState(false) // a look has been picked on the start screen

  // Ask every system whether it is open (they are started and closed outside this app): one question at a
  // time each, so a slow one doesn't hold up the other, and none while the page is hidden.
  useEffect(() => {
    let active = true
    const asking = new Set<string>()
    const poll = () => {
      if (document.hidden) return
      for (const { id } of systems) {
        if (asking.has(id)) continue
        asking.add(id)
        api.statusOf(id).then(
          (s) => active && setStatuses((all) => ({ ...all, [id]: s })),
          (e: unknown) => active && setStatuses((all) => ({ ...all, [id]: e instanceof Error ? e.message : String(e) })),
        ).finally(() => asking.delete(id))
      }
    }
    poll()
    const timer = setInterval(poll, 5000)
    document.addEventListener('visibilitychange', poll)
    return () => {
      active = false
      clearInterval(timer)
      document.removeEventListener('visibilitychange', poll)
    }
  }, [systems])

  const setStatus = useCallback((id: string, status: CadStatus | string) => setStatuses((all) => ({ ...all, [id]: status })), [])

  const open = systems.filter((s) => isOpen(statuses[s.id])).map((s) => s.id)
  const known = systems.every((s) => statuses[s.id] !== undefined)
  const own = ownOf(look)
  const wanted = choice ?? (known ? pick(open, own, inUse) : (inUse ?? own))
  const id = busy && inUse ? inUse : wanted
  // Remembered so that the automatic choice can stay with it
  if (known && id !== inUse) setInUse(id)
  // Ask again the next time a second one is opened
  if (known && answered && open.length < 2) setAnswered(false)

  return {
    id,
    statuses,
    setStatus,
    open,
    choice,
    /** Several are open and nobody has said which to use. */
    unsure: choice === null && !answered && open.length > 1,
    /** From the menu; null goes back to automatic. */
    choose(next: string | null) {
      setChoice(next)
      setAnswered(true)
    },
    /** The answer when several are open: use this one, and stay automatic. */
    use(next: string) {
      setInUse(next)
      setAnswered(true)
    },
    /** The first look picked on the start screen also says which of several open systems is meant; later
     * changes of look leave the CAD system alone. */
    lookPicked() {
      if (!asked && !answered) setInUse(null)
      setAsked(true)
    },
  }
}

export type Backend = ReturnType<typeof useBackend>
