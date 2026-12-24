import { api } from './api'
import type { Batch } from './batch'

/** What the running (or last) batch has done. */
export function BatchReport({ batch }: { batch: Batch }) {
  const { progress } = batch
  if (!progress) return null

  const running = batch.running
  const c = progress.counts
  const ok = progress.state === 'Finished' && c.failed === 0 && c.readOnly === 0 && c.inUse === 0
  const headline = {
    Running: `Building ${progress.current || '…'}`,
    Finished: 'Batch complete.',
    Cancelled: 'Batch cancelled.',
    Stopped: `Batch stopped: ${progress.stopReason}`,
  }[progress.state]

  const cancel = () => {
    api.batchCancel().then(
      (r) => batch.setProgress(r.progress),
      () => {},
    )
  }

  return (
    <div className="result">
      <p className={`status ${running ? 'idle' : ok ? 'ok' : 'bad'}`} role="status">
        {headline} {progress.done} of {progress.total} done, in {progress.folder}
      </p>
      <progress max={progress.total} value={progress.done} />
      <p>
        Created {c.created} · Replaced {c.replaced} · Skipped (already there) {c.skipped} · Left alone (read-only) {c.readOnly} · Open in CAD {c.inUse} · Not valid{' '}
        {c.invalid} · Failed {c.failed}
      </p>
      {running && (
        <>
          <button type="button" onClick={cancel}>Cancel after this part</button>
          <span className="hint"> Leave the CAD system alone while it runs.</span>
        </>
      )}
      {batch.error && <p className="status bad" role="alert">{batch.error}</p>}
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
                <td>{p.outcome === 'ReadOnly' ? 'Left alone' : p.outcome === 'Invalid' ? 'Not valid' : p.outcome === 'InUse' ? 'Open' : 'Failed'}</td>
                <td>{p.message}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </div>
  )
}
