import { useEffect, useState } from 'react'
import { api, type BatchPlan, type MiscBatchRequest, type MiscRequest, type MiscType } from './api'
import type { Batch } from './batch'
import { useCad } from './cad'
import { BatchReport } from './BatchReport'
import { PdmPlanLine } from './PdmPlanLine'
import type { Busy } from './busy'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'
import { message } from './message'

/** A range of standard sizes of one type, in the material chosen above. */
export function MiscBatchPanel(props: { type: MiscType; request: MiscRequest; connected: boolean; busy: Busy; batch: Batch }) {
  const { type, request, busy } = props
  const { progress, setProgress, running } = props.batch
  const cad = useCad().id // which files count as already there
  const [open, setOpen] = useState(false)
  const [folder, setFolder] = useRememberedFolder('batchFolder', 'misc')
  const [range, setRange] = useState<{ typeId: string; from: string; to: string } | null>(null)
  const [replace, setReplace] = useState(false)
  const [plan, setPlan] = useState<BatchPlan | null>(null)
  const [error, setError] = useState<string | null>(null)

  // Every size of the type until a range is chosen; a new type starts again with all of them
  const sizes = type.sizes.map((s) => s.key)
  const mine = range?.typeId === type.id ? range : null
  const from = mine?.from ?? sizes[0]
  const to = mine?.to ?? sizes[sizes.length - 1]
  const material = request.material
  const typeId = type.id

  useEffect(() => {
    if (!open || running) return
    let active = true
    const timer = setTimeout(() => {
      const wanted: MiscBatchRequest = { typeId, from, to, material }
      api.miscBatchPlan(wanted, folder).then(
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
  }, [open, running, typeId, from, to, material, folder, progress?.done, cad])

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
      setProgress((await api.miscBatchStart({ typeId, from, to, material }, folder, replace)).progress)
    } catch (e) {
      setError(message(e))
    }
  }

  return (
    <details className="group batch" open={open || running} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary>Batch: build a range of sizes</summary>
      <div className="group-body">
        <p className="hint">Standard sizes only, in the material chosen above, saved to one folder.</p>
        <Field icon="CONFIGURATION_TABLE" label="From size">
          <select aria-label="From size" value={from} disabled={running} onChange={(e) => setRange({ typeId, from: e.target.value, to })}>
            {type.sizes.map((s) => <option key={s.key} value={s.key}>From {s.label}</option>)}
          </select>
        </Field>
        <Field icon="CONFIGURATION_TABLE" label="To size">
          <select aria-label="To size" value={to} disabled={running} onChange={(e) => setRange({ typeId, from, to: e.target.value })}>
            {type.sizes.map((s) => <option key={s.key} value={s.key}>To {s.label}</option>)}
          </select>
        </Field>
        <Field icon="STANDARD_OPEN" label="Save to folder">
          <input aria-label="Save to folder" type="text" value={folder} placeholder="C:\Parts" disabled={running} onChange={(e) => setFolder(e.target.value)} />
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
