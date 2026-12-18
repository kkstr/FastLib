import { useEffect, useState } from 'react'
import { api, type BatchProgress } from './api'
import type { Busy } from './busy'
import { message } from './message'

/** Progress of the one batch the program can run. Held once, above the panels that can start one, so they
 * agree on whether SOLIDWORKS is busy. */
export function useBatch(busy: Busy, setBusy: (b: Busy) => void) {
  const [progress, setProgress] = useState<BatchProgress | null>(null)
  const [error, setError] = useState<string | null>(null)
  const running = progress?.state === 'Running'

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
    if (running && busy !== 'batch') setBusy('batch')
    else if (!running && busy === 'batch') setBusy(null)
  }, [running, busy, setBusy])

  return { progress, setProgress, running, error }
}

export type Batch = ReturnType<typeof useBatch>
