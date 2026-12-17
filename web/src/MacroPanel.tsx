import { useEffect, useRef, useState } from 'react'
import { api, type Macro, type MacroDetail, type MacroLibrary, type MacroSetting } from './api'
import type { Busy } from './busy'
import { useCad } from './cad'
import { Ribbon, RibbonButton, RibbonGroup } from './Ribbon'
import { Field, Group, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

// LAYER_NAME -> "Layer name"
const words = (name: string) => {
  const text = name.replaceAll('_', ' ')
  return text === text.toUpperCase() ? text.charAt(0) + text.slice(1).toLowerCase() : text
}

const short = (choice: string) => choice.slice(choice.indexOf('.') + 1)

/** One of a macro's settings: a tick box, a list or a box to type in. */
function Setting({ setting, value, change }: { setting: MacroSetting; value: string; change: (v: string) => void }) {
  const label = words(setting.name)
  return (
    <div className="macro-setting">
      {setting.type === 'flag' ? (
        <label className="check">
          <input type="checkbox" checked={value === 'True'} onChange={(e) => change(e.target.checked ? 'True' : 'False')} />
          {label}
        </label>
      ) : (
        <label>
          <span>{label}</span>
          {setting.type === 'choice' ? (
            <select value={value} onChange={(e) => change(e.target.value)}>
              {setting.choices.map((c) => <option key={c} value={c}>{short(c)}</option>)}
            </select>
          ) : (
            <input type="text" inputMode={setting.type === 'number' ? 'decimal' : undefined} value={value} onChange={(e) => change(e.target.value)} />
          )}
        </label>
      )}
      {setting.note && <small>{setting.note}</small>}
    </div>
  )
}

/** The macro library: find one, set what it asks for, and run it on what is open. */
export function MacroPanel(props: { active: boolean; connected: boolean; busy: Busy; setBusy: (b: Busy) => void }) {
  const cad = useCad()
  const [library, setLibrary] = useState<MacroLibrary | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [text, setText] = useState('')
  const [group, setGroup] = useState('')
  const [runnableOnly, setRunnableOnly] = useState(false)
  const [detail, setDetail] = useState<MacroDetail | null>(null)
  // Only the settings that have been changed
  const [values, setValues] = useState<Record<string, string>>({})
  const [outcome, setOutcome] = useState<{ ok: boolean; text: string } | null>(null)
  const [view, setView] = useState<'list' | 'source'>('list')
  const chosenRef = useRef('')

  useEffect(() => {
    api.macros().then(setLibrary, (e: unknown) => setError(message(e)))
  }, [])

  const select = (macro: Macro) => {
    if (chosenRef.current === macro.id) return
    chosenRef.current = macro.id
    setValues({})
    setOutcome(null)
    api.macro(macro.id).then(
      (d) => {
        if (chosenRef.current === macro.id) setDetail(d)
      },
      (e: unknown) => setError(message(e)),
    )
  }

  const macros = library?.macros ?? []
  const groups = [...new Set(macros.map((m) => m.group))]
  const looked = text.trim().toLowerCase()
  const shown = macros.filter(
    (m) =>
      (group === '' || m.group === group) &&
      (!runnableOnly || m.blocked === null) &&
      (looked === '' || `${m.name} ${m.summary}`.toLowerCase().includes(looked)),
  )

  const chosen = detail?.macro
  const canRun = chosen !== undefined && chosen.blocked === null && cad.macros && props.connected && props.busy === null

  const run = async () => {
    if (!detail) return
    const { macro } = detail
    if (
      macro.cautions.length > 0 &&
      !window.confirm(`${macro.name}\n\nThis macro: ${macro.cautions.join(', ').toLowerCase()}.\nIt works on what is open in ${cad.name}, and not everything can be undone. Run it?`)
    ) {
      return
    }
    props.setBusy('macro')
    setOutcome(null)
    try {
      await api.runMacro(macro.id, values)
      setOutcome({ ok: true, text: `${macro.name} has run. ${cad.name} doesn’t report what a macro did: check there.` })
    } catch (e) {
      setOutcome({ ok: false, text: message(e) })
    } finally {
      props.setBusy(null)
    }
  }

  const panel = (
    <>
      {error && <p className="status bad" role="alert">{error}</p>}
      {!cad.macros && <p className="status idle">These are SOLIDWORKS macros: {cad.name} can’t run them.</p>}

      <Group title="Find">
        <Field icon="NUMERICAL_PARAMETERS" label="Search">
          <input type="text" aria-label="Search" placeholder="Search macros" value={text} onChange={(e) => setText(e.target.value)} />
        </Field>
        <Field icon="CONFIGURATION_TABLE" label="Category">
          <select aria-label="Category" value={group} onChange={(e) => setGroup(e.target.value)}>
            <option value="">All categories</option>
            {groups.map((g) => <option key={g} value={g}>{g} ({macros.filter((m) => m.group === g).length})</option>)}
          </select>
        </Field>
        <label className="check">
          <input type="checkbox" checked={runnableOnly} onChange={(e) => setRunnableOnly(e.target.checked)} />
          Only ones that run from here
        </label>
      </Group>

      {chosen && (
        <Group title={chosen.name}>
          <p className="hint">{chosen.summary}</p>
          {chosen.blocked && <p className="status idle">Can’t be run from here. {chosen.blocked}</p>}
          {chosen.cautions.length > 0 && <p className="status idle">{chosen.cautions.join(' · ')}</p>}
          <p>
            <a href={chosen.url} target="_blank" rel="noreferrer">Open on codestack.net</a>
          </p>
        </Group>
      )}
      {outcome && <p className={`status ${outcome.ok ? 'ok' : 'bad'}`} role="status">{outcome.text}</p>}

      {detail && detail.macro.blocked === null && detail.settings.length > 0 && (
        <Group title="Settings">
          {detail.settings.map((s) => (
            <Setting key={`${detail.macro.id} ${s.name}`} setting={s} value={values[s.name] ?? s.value} change={(v) => setValues((now) => ({ ...now, [s.name]: v }))} />
          ))}
          <button type="button" disabled={Object.keys(values).length === 0} onClick={() => setValues({})}>
            Back to the macro’s own
          </button>
        </Group>
      )}

      {chosen?.notes && (
        <Group title="How to use">
          <p className="macro-notes">{chosen.notes}</p>
        </Group>
      )}
    </>
  )

  return (
    <Workspace panel={panel}>
      <Ribbon active={props.active}>
        <RibbonGroup label="Library">
          <RibbonButton icon="CONFIGURATION_TABLE" label="List" title="Show the macros" pressed={view === 'list'} onClick={() => setView('list')} />
          <RibbonButton icon="STANDARD_OPEN" label="Source" title="Show the chosen macro’s code" pressed={view === 'source'} disabled={!detail?.source} onClick={() => setView('source')} />
        </RibbonGroup>
        <RibbonGroup label="Macro">
          <RibbonButton icon="FLYOUT_MACROS" label={props.busy === 'macro' ? 'Running…' : 'Run'} title={`Run the chosen macro in ${cad.name}`} disabled={!canRun} onClick={() => void run()} />
        </RibbonGroup>
      </Ribbon>

      <div className="results">
        {view === 'source' && detail?.source ? (
          <pre className="macro-source">{detail.source}</pre>
        ) : library === null ? (
          <p className="sheet-empty">{error ?? 'Loading…'}</p>
        ) : (
          <>
            <p className="results-total" role="status">
              <strong>{shown.length}</strong> {shown.length === 1 ? 'macro' : 'macros'}
              {shown.length < macros.length ? ` of ${macros.length}` : ''} · from CodeStack (Xarial, MIT licence), {library.date}
            </p>
            <table className="macros">
              <thead>
                <tr>
                  <th>Macro</th>
                  <th>Category</th>
                  <th>What it does</th>
                </tr>
              </thead>
              <tbody>
                {shown.map((m) => (
                  <tr key={m.id} className={m.blocked ? 'blocked' : undefined} aria-selected={chosen?.id === m.id} onClick={() => select(m)}>
                    <td>
                      <button type="button">{m.name}</button>
                      {m.blocked && <small>Not run from here</small>}
                    </td>
                    <td>{m.group}</td>
                    <td>{m.summary}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </>
        )}
      </div>
    </Workspace>
  )
}
