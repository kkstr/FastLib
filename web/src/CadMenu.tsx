import { useState } from 'react'
import type { CadSystem } from './api'
import { isOpen, type Backend } from './backend'

/** The menu at the top right: which CAD system builds the parts. When several are open and it hasn't been
 * said which to use, it asks. */
export function CadMenu({ systems, backend, busy }: { systems: CadSystem[]; backend: Backend; busy: boolean }) {
  const [shown, setShown] = useState(false)
  const status = backend.statuses[backend.id]
  const current = systems.find((s) => s.id === backend.id)
  const open = systems.filter((s) => backend.open.includes(s.id))

  const choose = (choice: string | null) => {
    backend.choose(choice)
    setShown(false)
  }

  return (
    <div
      className="cad-menu"
      onBlur={(e) => {
        if (!e.currentTarget.contains(e.relatedTarget)) setShown(false)
      }}
      onKeyDown={(e) => {
        if (e.key === 'Escape') setShown(false)
      }}
    >
      <button type="button" className="cad-button" aria-haspopup="menu" aria-expanded={shown} disabled={busy} title="The CAD system that builds the parts" onClick={() => setShown((s) => !s)}>
        <span className={`lamp ${isOpen(status) ? 'ok' : ''}`} />
        <span>Build in <strong>{current?.name}</strong>{backend.choice === null && ' (auto)'} ▾</span>
      </button>

      {shown && !busy && (
        <div className="cad-list" role="menu">
          <button type="button" role="menuitemradio" aria-checked={backend.choice === null} onClick={() => choose(null)}>
            <span>Automatic</span>
            <small>Whichever CAD system is open</small>
          </button>
          {systems.map((s) => {
            const answer = backend.statuses[s.id]
            return (
              <button key={s.id} type="button" role="menuitemradio" aria-checked={backend.choice === s.id} onClick={() => choose(s.id)}>
                <span><span className={`lamp ${isOpen(answer) ? 'ok' : ''}`} /> {s.name}</span>
                <small>{answer === undefined ? 'Checking…' : typeof answer === 'string' ? answer : answer.message}</small>
              </button>
            )
          })}
        </div>
      )}

      {!shown && !busy && backend.unsure && (
        <div className="cad-list cad-question" role="alertdialog" aria-label="Which CAD system?">
          <p>{open.map((s) => s.name).join(' and ')} are both open. Which should build the parts?</p>
          {open.map((s) => (
            <button key={s.id} type="button" className={s.id === backend.id ? 'primary' : undefined} onClick={() => backend.use(s.id)}>
              Use {s.name}
            </button>
          ))}
        </div>
      )}
    </div>
  )
}
