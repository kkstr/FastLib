import { useCallback, useEffect, useRef, useState } from 'react'
import { api, type BatchPlan, type BatchProgress } from './api'
import type { Busy } from './busy'
import { useCad } from './cad'
import { message } from './message'
import { UNREADABLE, unreadable } from './number'

/** Progress of the one batch the program can run. Held once, above the panels that can start one, so they
 * agree on whether SOLIDWORKS is busy. */
export function useBatch(busy: Busy, setBusy: (b: Busy) => void) {
  const [progress, setProgress] = useState<BatchProgress | null>(null)
  const [error, setError] = useState<string | null>(null)
  // From the click until the program says that it runs
  const [starting, setStarting] = useState(false)
  const startingRef = useRef(false)
  const [cancelling, setCancelling] = useState(false)
  const running = progress?.state === 'Running'
  const occupied = running || starting

  // Also shows a batch that was already running when the page was (re)loaded
  useEffect(() => {
    api.batchProgress().then(
      (r) => setProgress(r.progress),
      () => {},
    )
  }, [])

  useEffect(() => {
    if (!running) return
    const timer = setInterval(() => {
      api.batchProgress().then(
        (r) => {
          setProgress(r.progress)
          setError(null)
        },
        (e: unknown) => setError(message(e)),
      )
    }, 1000)
    return () => clearInterval(timer)
  }, [running])

  useEffect(() => {
    if (occupied && busy !== 'batch') setBusy('batch')
    else if (!occupied && busy === 'batch') setBusy(null)
  }, [occupied, busy, setBusy])

  /** Runs what starts a batch, unless one is being started already. */
  const start = useCallback(async (job: () => Promise<{ progress: BatchProgress | null } | null>) => {
    if (startingRef.current) return
    startingRef.current = true
    setStarting(true)
    try {
      const begun = await job()
      if (begun) {
        setProgress(begun.progress)
        setError(null)
        setCancelling(false)
      }
    } finally {
      startingRef.current = false
      setStarting(false)
    }
  }, [])

  const cancel = useCallback(async () => {
    setCancelling(true)
    try {
      setProgress((await api.batchCancel()).progress)
    } catch (e) {
      setCancelling(false)
      setError(`Not cancelled: ${message(e)}`)
    }
  }, [])

  return { progress, running, starting, occupied, start, cancel, cancelling, error }
}

export type Batch = ReturnType<typeof useBatch>

/** One kind of batch: how it is planned and started. Not made anew on every render. */
export type BatchKind<B> = {
  plan: (batch: B, folder: string) => Promise<BatchPlan>
  start: (batch: B, folder: string, replaceExisting: boolean) => Promise<{ progress: BatchProgress | null }>
}

/** How many files a batch replaces. In a vault, those that it won't let go of are left alone and don't count; the ones
 * among them that aren't in the folder are already left out, as `readOnly`. */
export function replaces({ folder, vault }: BatchPlan) {
  if (!folder) return 0
  const v = vault?.plan
  return v ? Math.max(v.checkOut, folder.replaceable - (v.lockedByOthers + v.refused - folder.readOnly)) : folder.replaceable
}

/**
 * What a batch with these settings would do, kept up to date while its box is open, and starting it. A plan is only
 * ever given with the settings it was made for, and a start that replaces files asks for a new one first.
 */
export function useBatchPlan<B>(options: {
  batch: Batch
  kind: BatchKind<B>
  wanted: B
  folder: string
  replace: boolean
  open: boolean
  /** What it makes. */
  noun: 'part' | 'profile'
}) {
  const { batch, kind, wanted, folder, replace, open, noun } = options
  const { running, occupied, progress } = batch
  const cad = useCad().id // which files count as already there
  const [answer, setAnswer] = useState<{ key: string; plan: BatchPlan | null; problem: string | null } | null>(null)
  const [error, setError] = useState<{ key: string; text: string } | null>(null)
  // Everything the plan depends on; a batch that has run changed what is in the folder
  const key = JSON.stringify([wanted, folder, cad, progress?.done, progress?.state])
  const bad = unreadable(wanted)
  const latest = useRef(key)
  useEffect(() => {
    latest.current = key
  }, [key])

  useEffect(() => {
    if (!open || running || bad) return
    let active = true
    const [asked, where] = JSON.parse(key) as [B, string]
    const timer = setTimeout(() => {
      kind.plan(asked, where).then(
        (plan) => {
          if (active) setAnswer({ key, plan, problem: null })
        },
        (e: unknown) => {
          if (active) setAnswer({ key, plan: null, problem: message(e) })
        },
      )
    }, 250)
    return () => {
      active = false
      clearTimeout(timer)
    }
  }, [open, running, bad, key, kind])

  const current = !bad && answer?.key === key ? answer : null
  const plan = current?.plan ?? null
  const count = plan?.folder ? plan.folder.new + (replace ? replaces(plan) : 0) : 0

  const start = () =>
    batch.start(async () => {
      setError(null)
      try {
        if (replace) {
          const now = await kind.plan(wanted, folder)
          if (latest.current !== key) return null // the settings above were changed meanwhile, and have a plan of their own
          setAnswer({ key, plan: now, problem: null })
          if (!now.folder) return null
          const question =
            `${replaces(now)} ${noun}(s) with the same names already in\n${folder}\nwill be replaced ` +
            '(read-only / checked-in files are left alone).\n\nContinue?'
          if (replaces(now) > 0 && !window.confirm(question)) return null
        }
        return await kind.start(wanted, folder, replace)
      } catch (e) {
        setError({ key, text: message(e) })
        return null
      }
    })

  return { plan, count, start, error: bad ? UNREADABLE : ((error?.key === key ? error.text : null) ?? current?.problem ?? null), asking: open && !occupied && !bad && current === null }
}

export type Planned = ReturnType<typeof useBatchPlan>
