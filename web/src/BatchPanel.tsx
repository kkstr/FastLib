import { useEffect, useState } from 'react'
import { api, type BatchPlan, type BatchProgress, type BatchRequest, type FastenerRequest, type FastenerType } from './api'
import type { Busy } from './busy'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

/** Generates a library of the chosen type with the current settings. The batch runs in the program, so
 * reloading the page shows it still running. */
export function BatchPanel(props: {
  type: FastenerType
  request: FastenerRequest
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
}) {
  const { type, request, busy, setBusy } = props
  const [open, setOpen] = useState(false)
  const [folder, setFolder] = useState('')
  const [range, setRange] = useState({ typeId: '', from: '', to: '' })
  const [includeFine, setIncludeFine] = useState(false)
  const [replace, setReplace] = useState(false)
  const [plan, setPlan] = useState<BatchPlan | null>(null)
  const [progress, setProgress] = useState<BatchProgress | null>(null)
  const [error, setError] = useState<string | null>(null)

  const running = progress?.state === 'Running'
  // The size range belongs to the type it was chosen for.
  const { from, to } = range.typeId === type.id ? range : { from: '', to: '' }
  const fine = includeFine && type.fineStandard !== null

  useEffect(() => {
    api.settings().then(
      (s) => setFolder((f) => f || s.batchFolder || ''),
      () => {},
    )
    api.batchProgress().then(
      (r) => setProgress(r.progress),
      () => {},
    )
  }, [])

  useEffect(() => {
    if (!running) return
    const timer = setInterval(() => {
      api.batchProgress().then(
        (r) => setProgress(r.progress),
        (e: unknown) => setError(message(e)),
      )
    }, 1000)
    return () => clearInterval(timer)
  }, [running])

  useEffect(() => {
    if (running && busy !== 'batch') setBusy('batch')
    else if (!running && busy === 'batch') setBusy(null)
  }, [running, busy, setBusy])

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
  }, [open, running, request, fine, from, to, folder, progress?.done])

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

  const cancel = async () => {
    try {
      setProgress((await api.batchCancel()).progress)
    } catch (e) {
      setError(message(e))
    }
  }

  const sizeSelect = (label: string, value: string, key: 'from' | 'to', fallback: string | undefined) => (
    <label>
      {label}
      <select value={value || fallback} disabled={running} onChange={(e) => setRange({ typeId: type.id, from, to, [key]: e.target.value })}>
        {type.sizes.map((s) => (
          <option key={s}>{s}</option>
        ))}
      </select>
    </label>
  )

  return (
    <details className="batch" open={open || running} onToggle={(e) => setOpen(e.currentTarget.open)}>
      <summary>Batch: build a library of this type</summary>
      <p className="hint">
        Every size{type.needsLength ? ' and standard length' : ''} of {type.coarseStandard} with the settings above
        (grade{type.hasThread ? ', thread' : ''}, options, material), saved to one folder. Changed dimensions are not used.
      </p>

      <div className="row">
        {sizeSelect('From size', from, 'from', type.sizes[0])}
        {sizeSelect('To size', to, 'to', type.sizes[type.sizes.length - 1])}
        <label className="grow">
          Save to folder
          <input type="text" value={folder} placeholder="C:\Fasteners" disabled={running} onChange={(e) => setFolder(e.target.value)} />
        </label>
      </div>

      <div className="checks">
        {type.fineStandard && (
          <label className="inline">
            <input type="checkbox" checked={includeFine} disabled={running} onChange={(e) => setIncludeFine(e.target.checked)} />
            Also the fine pitches ({type.fineStandard})
          </label>
        )}
        <label className="inline">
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

      {!running && (
        <button type="button" onClick={() => void start()} disabled={!props.connected || busy !== null || count === 0}>
          Build and save {count} part{count === 1 ? '' : 's'}
        </button>
      )}
      {error && <p className="status bad" role="alert">{error}</p>}

      {progress && <Report progress={progress} onCancel={() => void cancel()} />}
    </details>
  )
}

function Report({ progress, onCancel }: { progress: BatchProgress; onCancel: () => void }) {
  const running = progress.state === 'Running'
  const c = progress.counts
  const ok = progress.state === 'Finished' && c.failed === 0 && c.readOnly === 0
  const headline = {
    Running: `Building ${progress.current || '…'}`,
    Finished: 'Batch complete.',
    Cancelled: 'Batch cancelled.',
    Stopped: `Batch stopped: ${progress.stopReason}`,
  }[progress.state]

  return (
    <div className="result">
      <p className={`status ${running ? 'idle' : ok ? 'ok' : 'bad'}`} role="status">
        {headline} {progress.done} of {progress.total} done, in {progress.folder}
      </p>
      <progress max={progress.total} value={progress.done} />
      <p>
        Created {c.created} · Replaced {c.replaced} · Skipped (already there) {c.skipped} · Read-only {c.readOnly} · Not valid{' '}
        {c.invalid} · Failed {c.failed}
      </p>
      {running && (
        <>
          <button type="button" onClick={onCancel}>Cancel after this part</button>
          <span className="hint"> Leave SOLIDWORKS alone while it runs.</span>
        </>
      )}
      {progress.warnings.map((w) => (
        <p key={w.message} className="status idle">{w.message} ({w.parts} part{w.parts === 1 ? '' : 's'})</p>
      ))}
      {progress.problems.length > 0 && (
        <table>
          <thead>
            <tr><th>Part</th><th>Result</th><th>Why</th></tr>
          </thead>
          <tbody>
            {progress.problems.map((p) => (
              <tr key={p.label}>
                <td>{p.label}</td>
                <td>{p.outcome === 'ReadOnly' ? 'Read-only' : p.outcome === 'Invalid' ? 'Not valid' : 'Failed'}</td>
                <td>{p.message}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  )
}
