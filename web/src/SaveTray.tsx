import { dismissSave, done, startSave, useOtherSaves, went } from './saves'

/** What became of the parts whose Save box has gone, because another part or tab was chosen since. */
export function SaveTray({ busy }: { busy: boolean }) {
  const saves = useOtherSaves()
  if (saves.length === 0) return null
  return (
    <section className="save-tray" aria-label="Saving">
      {saves.map((s) => (
        <div key={s.id} className={`status ${s.running ? 'idle' : went(s) ? 'ok' : 'bad'}`} role={s.running || went(s) ? 'status' : 'alert'}>
          <span>
            <strong>{s.fileName}</strong>: {s.running ? 'Saving…' : (s.error ?? s.outcome?.message)}
          </span>
          {!s.running && !done(s) && (
            <button type="button" disabled={busy} onClick={() => void startSave(s, s.waiting !== null)}>
              {s.waiting ? 'Check in again' : 'Try again'}
            </button>
          )}
          {!s.running && <button type="button" onClick={() => dismissSave(s.id)}>Dismiss</button>}
        </div>
      ))}
    </section>
  )
}
