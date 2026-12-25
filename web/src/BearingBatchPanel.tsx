import { useEffect, useState } from 'react'
import { api, type BatchPlan, type BearingBatchRequest, type BearingRequest, type BearingType } from './api'
import type { Batch } from './batch'
import { useCad } from './cad'
import { BatchReport } from './BatchReport'
import { PdmPlanLine } from './PdmPlanLine'
import type { Busy } from './busy'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'
import { message } from './message'

/** Every size of the chosen series, or of every series of the type, with the closure chosen above. */
export function BearingBatchPanel(props: {
  type: BearingType
  request: BearingRequest
  connected: boolean
  busy: Busy
  batch: Batch
}) {
  const { type, request, busy } = props
  const { progress, setProgress, running } = props.batch
  const cad = useCad().id // which files count as already there
  const [open, setOpen] = useState(false)
  const [folder, setFolder] = useRememberedFolder('bearingFolder', 'bearings')
  const [whole, setWhole] = useState(false)
  const [replace, setReplace] = useState(false)
  const [plan, setPlan] = useState<BatchPlan | null>(null)
  const [error, setError] = useState<string | null>(null)

  const { supplier, typeId, series, closure, material, internals, seals } = request

  const batch = (): BearingBatchRequest => ({ supplier, typeId, series: whole ? undefined : series, closure, material, internals, seals })

  // What the batch would do, kept up to date while the panel is open
  useEffect(() => {
    if (!open || running) return
    let active = true
    const timer = setTimeout(() => {
      const wanted = { supplier, typeId, series: whole ? undefined : series, closure, material, internals, seals }
      api.bearingBatchPlan(wanted, folder).then(
        (p) => {
          if (active) setPlan(p)
        },
        () => {
          if (active) setPlan(null)
        },
      )
    }, 250)
    return () => {
      active = false
      clearTimeout(timer)
    }
  }, [open, running, supplier, typeId, series, closure, material, internals, seals, whole, folder, progress?.done, cad])

  const existing = plan?.folder ? plan.folder.replaceable + plan.folder.readOnly : 0
  const count = plan?.folder ? plan.folder.new + (replace ? plan.folder.replaceable : 0) : 0

  const start = async () => {
    if (replace && plan?.folder && plan.folder.replaceable > 0) {
      const question =
        `${plan.folder.replaceable} part(s) with the same names already in\n${folder}\nwill be replaced ` +
        '(read-only / checked-in files are left alone).\n\nContinue?'
      if (!window.confirm(question)) return
    }
    setError(null)
    try {
      setProgress((await api.bearingBatchStart(batch(), folder, replace)).progress)
    } catch (e) {
      setError(message(e))
    }
  }

  return (
    <details className="group batch" open={open || running} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary>Batch: build a series</summary>
      <div className="group-body">
        <p className="hint">Standard sizes only, with the seals, material and detail chosen above, saved to one folder.</p>
        <Field icon="CONFIGURATION_TABLE" label="Sizes">
          <select aria-label="Sizes" value={whole ? 'type' : 'series'} disabled={running} onChange={(e) => setWhole(e.target.value === 'type')}>
            <option value="series">Every size of this series</option>
            {type.series.length > 1 && <option value="type">Every series of this type</option>}
          </select>
        </Field>
        <Field icon="STANDARD_OPEN" label="Save to folder">
          <input aria-label="Save to folder" type="text" value={folder} placeholder="C:\Bearings" disabled={running} onChange={(e) => setFolder(e.target.value)} />
        </Field>
        <label className="check">
          <input type="checkbox" checked={replace} disabled={running} onChange={(e) => setReplace(e.target.checked)} />
          Replace existing files
        </label>

        {!running && plan && (
          <p className="status idle">
            {plan.total} parts
            {plan.folder
              ? `. In this folder: ${plan.folder.new} new, ${existing} already there${
                  plan.folder.readOnly > 0 ? ` (${plan.folder.readOnly} read-only, never replaced)` : ''
                }.`
              : '. Enter the full path of an existing folder.'}
          </p>
        )}

        {!running && plan && <PdmPlanLine plan={plan} />}

        {!running && (
          <button type="button" className="primary" onClick={() => void start()} disabled={!props.connected || busy !== null || count === 0}>
            Build and save {count} part{count === 1 ? '' : 's'}
          </button>
        )}
        {error && <p className="status bad" role="alert">{error}</p>}

        <BatchReport batch={props.batch} />
      </div>
    </details>
  )
}
