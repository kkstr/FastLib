import { useEffect, useState } from 'react'
import { activity } from './activity'
import { api, type CadSystem } from './api'
import type { Backend } from './backend'
import { report } from './report'
import { message } from './message'

/** Copies the diagnostics report; "copied" is true for a moment afterwards. */
export function useCopyReport(systems: CadSystem[], backend: Backend, look: string) {
  const [copied, setCopied] = useState(false)
  useEffect(() => {
    if (!copied) return
    const timer = setTimeout(() => setCopied(false), 2000)
    return () => clearTimeout(timer)
  }, [copied])

  const copy = () => {
    api.manage()
      .then((info) => navigator.clipboard.writeText(report(info, systems, backend, look, activity.get())))
      .then(() => setCopied(true), (e: unknown) => window.alert(`The report could not be copied: ${message(e)}`))
  }
  return { copy, copied }
}
