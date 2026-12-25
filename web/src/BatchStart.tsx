import type { ReactNode } from 'react'
import { BatchReport } from './BatchReport'
import type { Batch, Planned } from './batch'
import type { Busy } from './busy'
import { PdmPlanLine } from './PdmPlanLine'

/** The end of every batch box: what it would do, the button that starts it, and how it goes. */
export function BatchStart({ batch, planned, noun, connected, busy, children }: {
  batch: Batch
  planned: Planned
  noun: 'part' | 'profile'
  connected: boolean
  busy: Busy
  /** More about the plan. */
  children?: ReactNode
}) {
  const { plan, count } = planned
  const existing = plan?.folder ? plan.folder.replaceable + plan.folder.readOnly : 0
  return (
    <>
      {!batch.running && planned.asking && <p className="status idle">Counting…</p>}
      {!batch.running && plan && (
        <p className="status idle">
          {plan.total} {noun}s
          {plan.invalid.length > 0 && `, ${plan.invalid.length} not a valid size / length combination`}
          {plan.folder
            ? `. In this folder: ${plan.folder.new} new, ${existing} already there${
                plan.folder.readOnly > 0 ? ` (${plan.folder.readOnly} read-only, never replaced)` : ''
              }.`
            : '. Enter the full path of an existing folder.'}
        </p>
      )}
      {!batch.running && children}
      {!batch.running && plan && <PdmPlanLine plan={plan} />}

      {!batch.running && (
        <button type="button" className="primary" onClick={() => void planned.start()} disabled={!connected || busy !== null || batch.occupied || count === 0}>
          {batch.occupied ? 'Starting…' : plan ? `Build and save ${count} ${noun}${count === 1 ? '' : 's'}` : 'Build and save'}
        </button>
      )}
      {planned.error && <p className="status bad" role="alert">{planned.error}</p>}

      <BatchReport batch={batch} />
    </>
  )
}
