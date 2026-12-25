import { useEffect, useState } from 'react'
import { api, type BatchPlan, type BatchRequest, type FastenerRequest, type FastenerType } from './api'
import type { Batch } from './batch'
import { useCad } from './cad'
import { BatchReport } from './BatchReport'
import { PdmPlanLine } from './PdmPlanLine'
import type { Busy } from './busy'
import { useRememberedFolder } from './folders'
import { Field } from './Workspace'
import { message } from './message'

/** Generates a library of the chosen type with the current settings. The batch runs in the program, so
 * reloading the page shows it still running. */
export function BatchPanel(props: {
  type: FastenerType
  request: FastenerRequest
  connected: boolean
  busy: Busy
  batch: Batch
}) {
  const { type, request, busy } = props
  const { progress, setProgress, running } = props.batch
  const cad = useCad().id // which files count as already there
  const [open, setOpen] = useState(false)
  const [folder, setFolder] = useRememberedFolder('batchFolder', type.page)
  const [range, setRange] = useState({ typeId: '', from: '', to: '' })
  const [includeFine, setIncludeFine] = useState(false)
  const [replace, setReplace] = useState(false)
  const [plan, setPlan] = useState<BatchPlan | null>(null)
  const [error, setError] = useState<string | null>(null)

  // The size range belongs to the type it was chosen for.
  const { from, to } = range.typeId === type.id ? range : { from: '', to: '' }
  const fine = includeFine && type.fineStandard !== null

  const batch = (): BatchRequest => ({ template: request, includeFine: fine, fromSize: from || undefined, toSize: to || undefined })

  // What the batch would do, kept up to date while the panel is open
  useEffect(() => {
    if (!open || running) return
    let active = true
    const timer = setTimeout(() => {
      const wanted = { template: request, includeFine: fine, fromSize: from || undefined, toSize: to || undefined }
      api.batchPlan(wanted, folder).then(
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
  }, [open, running, request, fine, from, to, folder, progress?.done, cad])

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
      setProgress((await api.batchStart(batch(), folder, replace)).progress)
    } catch (e) {
      setError(message(e))
    }
  }

  const sizeSelect = (label: string, value: string, key: 'from' | 'to', fallback: string | undefined) => (
    <Field icon="FEAT_CYLINDRICAL_FACE" label={`${label} size`}>
      <select aria-label={`${label} size`} value={value || fallback} disabled={running} onChange={(e) => setRange({ typeId: type.id, from, to, [key]: e.target.value })}>
        {type.sizes.map((s) => (
          <option key={s} value={s}>{label} {s}</option>
        ))}
      </select>
    </Field>
  )

  return (
    <details className="group batch" open={open || running} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary>Batch: build a library of this type</summary>
      <div className="group-body">
      <p className="hint">
        Every size{type.needsLength ? ' and standard length' : ''} of {type.coarseStandard} with the settings above
        (grade{type.hasThread ? ', thread' : ''}, options, material), saved to one folder. Changed dimensions are not used.
      </p>

      <div>
        {sizeSelect('From', from, 'from', type.sizes[0])}
        {sizeSelect('To', to, 'to', type.sizes[type.sizes.length - 1])}
        <Field icon="STANDARD_OPEN" label="Save to folder">
          <input aria-label="Save to folder" type="text" value={folder} placeholder="C:\Fasteners" disabled={running} onChange={(e) => setFolder(e.target.value)} />
        </Field>
      </div>

      <div>
        {type.fineStandard && (
          <label className="check">
            <input type="checkbox" checked={includeFine} disabled={running} onChange={(e) => setIncludeFine(e.target.checked)} />
            Also the fine pitches ({type.fineStandard})
          </label>
        )}
        <label className="check">
          <input type="checkbox" checked={replace} disabled={running} onChange={(e) => setReplace(e.target.checked)} />
          Replace existing files
        </label>
      </div>

      {!running && plan && (
        <p className="status idle">
          {plan.total} parts
          {plan.invalid.length > 0 && `, ${plan.invalid.length} not a valid size / length combination`}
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
