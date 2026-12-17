import type { CadSystem } from './api'
import { isOpen, type Backend } from './backend'
import { TitleMenu } from './TitleMenu'

/** The menu at the top right: which CAD system builds the parts. When several are open and it hasn't been
 * said which to use, it asks. */
export function CadMenu({ systems, backend, busy }: { systems: CadSystem[]; backend: Backend; busy: boolean }) {
  const current = systems.find((s) => s.id === backend.id)
  const open = systems.filter((s) => backend.open.includes(s.id))

  const question = !busy && backend.unsure && (
    <div className="title-list cad-question" role="alertdialog" aria-label="Which CAD system?">
      <p>{open.map((s) => s.name).join(' and ')} are both open. Which should build the parts?</p>
      {open.map((s) => (
        <button key={s.id} type="button" className={s.id === backend.id ? 'primary' : undefined} onClick={() => backend.use(s.id)}>
          Use {s.name}
        </button>
      ))}
    </div>
  )

  return (
    <TitleMenu
      title="The CAD system that builds the parts"
      disabled={busy}
      below={question}
      label={
        <>
          <span className={`lamp ${isOpen(backend.statuses[backend.id]) ? 'ok' : ''}`} />
          <span className="cad-label">Build in <strong>{current?.name}</strong>{backend.choice === null && ' (auto)'}</span>
        </>
      }
    >
      {(close) => {
        const choose = (choice: string | null) => {
          backend.choose(choice)
          close()
        }
        return (
          <>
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
          </>
        )
      }}
    </TitleMenu>
  )
}
