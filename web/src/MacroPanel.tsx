import { useEffect, useRef, useState } from 'react'
import { api, type Macro, type MacroDetail, type MacroLibrary, type MacroSetting } from './api'
import { isOpen, type CadStatuses } from './backend'
import type { Busy } from './busy'
import { useCad } from './cad'
import { Ribbon, RibbonButton, RibbonGroup, RibbonStack } from './Ribbon'
import { Field, Group, Workspace } from './Workspace'
import { message } from './message'
import { readNumber, UNREADABLE } from './number'

// LAYER_NAME -> "Layer name"
const words = (name: string) => {
  const text = name.replaceAll('_', ' ')
  return text === text.toUpperCase() ? text.charAt(0) + text.slice(1).toLowerCase() : text
}

const short = (choice: string) => choice.slice(choice.indexOf('.') + 1)

/** The CAD systems to show macros for. */
const SYSTEMS = [
  { id: 'solidworks', name: 'SOLIDWORKS' },
  { id: 'inventor', name: 'Inventor' },
  { id: 'nx', name: 'NX' },
]

/** Our own picture for a category (PartIcon). */
const picture = (group: string) => `part:macro-${group.toLowerCase().replace(/[^a-z]+/g, '-')}`

/** A number that can't be read. */
const misread = (setting: MacroSetting, value: string) => setting.type === 'number' && value !== setting.value && !Number.isFinite(readNumber(value))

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
            <input type="text" inputMode={setting.type === 'number' ? 'decimal' : undefined} aria-invalid={misread(setting, value) || undefined} value={value} onChange={(e) => change(e.target.value)} />
          )}
        </label>
      )}
      {setting.note && <small>{setting.note}</small>}
    </div>
  )
}

const NONE: MacroLibrary = { macros: [] }

/** Where a library's macros come from. */
const credit = (library: MacroLibrary) => library.credit ?? `From CodeStack (Xarial, MIT licence), ${library.date ?? ''}`

/** One macro in the list: its name, what it does, and what to know before picking it. */
function Listed({ macro, chosen, choose }: { macro: Macro; chosen: boolean; choose: () => void }) {
  return (
    <li>
      <button type="button" className={macro.blocked ? 'blocked' : undefined} aria-pressed={chosen} onClick={choose}>
        <strong>{macro.name}</strong>
        <span>{macro.summary}</span>
        {macro.cautions.length > 0 && <small>{macro.cautions.join(' · ')}</small>}
        {macro.blocked && <small>Can’t be run from here. {macro.blocked}</small>}
      </button>
    </li>
  )
}

/** The macro library: a button on the ribbon for each category lists its macros; pick one to set what it asks
 * for and run it on what is open. */
export function MacroPanel(props: { active: boolean; statuses: CadStatuses; busy: Busy; setBusy: (b: Busy) => void }) {
  const cad = useCad()
  const [libraries, setLibraries] = useState<Record<string, MacroLibrary>>({})
  const [error, setError] = useState<string | null>(null)
  // The system whose macros are shown; until one is picked, the one that builds
  const [picked, setPicked] = useState<string | null>(null)
  const [text, setText] = useState('')
  const [group, setGroup] = useState('')
  const [detail, setDetail] = useState<MacroDetail | null>(null)
  // Only the settings that have been changed
  const [values, setValues] = useState<Record<string, string>>({})
  const [outcome, setOutcome] = useState<{ ok: boolean; text: string } | null>(null)
  const [showSource, setShowSource] = useState(false)
  const chosenRef = useRef('')

  const system = SYSTEMS.find((s) => s.id === (picked ?? cad.id)) ?? SYSTEMS[0]
  // SOLIDWORKS has CodeStack's own macros; Inventor has them ported; NX has none yet
  const library = system.id === 'nx' ? NONE : (libraries[system.id] ?? null)

  useEffect(() => {
    if (system.id === 'nx' || libraries[system.id]) return
    const load = system.id === 'solidworks' ? api.macros() : api.cadMacros(system.id)
    load.then((l) => setLibraries((now) => ({ ...now, [system.id]: l })), (e: unknown) => setError(message(e)))
  }, [system.id, libraries])

  const select = (id: string) => {
    if (chosenRef.current === id) return
    chosenRef.current = id
    setDetail(null)
    setValues({})
    setOutcome(null)
    if (id === '') return
    const fetched = system.id === 'solidworks' ? api.macro(id) : api.cadMacro(id, system.id)
    fetched.then(
      (d) => {
        if (chosenRef.current === id) setDetail(d)
      },
      (e: unknown) => setError(message(e)),
    )
  }

  const pick = (id: string) => {
    setPicked(id)
    setGroup('')
    setText('')
    select('')
  }

  // A category's list; a macro chosen from another one is put down
  const list = (name: string) => {
    setGroup(name)
    setText('')
    if (detail?.macro.group !== name) select('')
  }

  const macros = library?.macros ?? []
  const looked = text.trim().toLowerCase()
  // A search looks through every category; without one, the chosen category is listed
  const listed = macros.filter((m) => (looked === '' ? m.group === group : `${m.name} ${m.summary}`.toLowerCase().includes(looked)))

  const shown = detail
  const chosen = shown?.macro
  // The macros run in the system they are shown for, whichever one builds parts
  const isRunning = isOpen(props.statuses[system.id])
  const bad = shown?.settings.some((s) => misread(s, values[s.name] ?? s.value)) ?? false
  const canRun = !bad && chosen !== undefined && chosen.blocked === null && isRunning && props.busy === null

  const categories = [...new Set(macros.map((m) => m.group))].sort().map((name) => ({
    key: name,
    icon: picture(name),
    label: name,
    title: `List the ${name} macros`,
    pressed: looked === '' && group === name,
    onClick: () => list(name),
  }))

  const run = async () => {
    if (!shown) return
    const { macro } = shown
    // A comma for the decimals is as good here; a macro takes a point
    const numbers = shown.settings.filter((s) => s.type === 'number' && values[s.name] !== undefined && values[s.name] !== s.value)
    const settings = { ...values, ...Object.fromEntries(numbers.map((s) => [s.name, String(readNumber(values[s.name]))])) }
    if (
      macro.cautions.length > 0 &&
      !window.confirm(`${macro.name}\n\nThis macro: ${macro.cautions.join(', ').toLowerCase()}.\nIt works on what is open in ${system.name}, and not everything can be undone. Run it?`)
    ) {
      return
    }
    props.setBusy('macro')
    setOutcome(null)
    try {
      if (system.id === 'solidworks') {
        await api.runMacro(macro.id, settings)
        setOutcome({ ok: true, text: `${macro.name} has run. ${system.name} doesn’t report what a macro did: check there.` })
      } else {
        const done = await api.runCadMacro(macro.id, settings, system.id)
        setOutcome({ ok: true, text: done.report || `${macro.name} has run.` })
      }
    } catch (e) {
      setOutcome({ ok: false, text: message(e) })
    } finally {
      props.setBusy(null)
    }
  }

  const panel = (
    <>
      {error && <p className="status bad" role="alert">{error}</p>}
      {library !== null && macros.length === 0 ? (
        <p className="status idle">There are no {system.name} macros yet.</p>
      ) : (
        <>
          {!isRunning && macros.length > 0 && <p className="status idle">{system.name} isn’t open. Open it to run these macros.</p>}

          <Group title="Find">
            <Field icon="NUMERICAL_PARAMETERS" label="Search">
              <input type="text" aria-label="Search" placeholder="Search all macros" value={text} onChange={(e) => setText(e.target.value)} />
            </Field>
          </Group>

          {outcome && (
            <div className={`status ${outcome.ok ? 'ok' : 'bad'} macro-outcome`} role="status">
              <p>{outcome.text}</p>
              {outcome.ok && outcome.text.includes('\n') && (
                <button type="button" onClick={() => void navigator.clipboard.writeText(outcome.text)}>Copy</button>
              )}
            </div>
          )}

          {shown && shown.macro.blocked === null && shown.settings.length > 0 && (
            <Group title="Settings">
              {shown.settings.map((s) => (
                <Setting key={`${shown.macro.id} ${s.name}`} setting={s} value={values[s.name] ?? s.value} change={(v) => setValues((now) => ({ ...now, [s.name]: v }))} />
              ))}
              {bad && <p className="status bad" role="alert">{UNREADABLE}</p>}
              <button type="button" disabled={Object.keys(values).length === 0} onClick={() => setValues({})}>
                Back to the macro’s own
              </button>
            </Group>
          )}
        </>
      )}
    </>
  )

  return (
    <Workspace panel={panel}>
      <Ribbon active={props.active}>
        <div className="rb-group rb-suppliers rb-systems" role="group" aria-label="CAD system">
          <div className="rb-row">
            {SYSTEMS.map((s) => (
              <button key={s.id} type="button" className="rb-supplier" aria-pressed={s.id === system.id} onClick={() => pick(s.id)}>
                {s.name}
              </button>
            ))}
          </div>
          <span className="rb-caption" aria-hidden="true">Macros for</span>
        </div>
        <RibbonGroup label="Macro">
          <RibbonButton icon="FLYOUT_MACROS" label={props.busy === 'macro' ? 'Running…' : 'Run'} title={`Run the chosen macro in ${system.name}`} disabled={!canRun} onClick={() => void run()} />
          <RibbonButton icon="STANDARD_OPEN" label="Source" title="Show the chosen macro’s code" pressed={showSource} disabled={!shown?.source} onClick={() => setShowSource((s) => !s)} />
        </RibbonGroup>
        {categories.length > 0 && (
          <RibbonGroup label="Library">
            <RibbonStack commands={categories} />
          </RibbonGroup>
        )}
      </Ribbon>

      <div className="results">
        {library !== null && macros.length === 0 ? (
          <p className="sheet-empty">There are no {system.name} macros yet.</p>
        ) : library === null ? (
          <p className="sheet-empty">{error ?? 'Loading…'}</p>
        ) : looked === '' && group === '' ? (
          <p className="sheet-empty">
            Choose a category on the ribbon to list its macros.
            <br />
            {macros.length} macros. {credit(library)}.
          </p>
        ) : (
          <div className="macro-browse">
            <div className="macro-list" key={looked === '' ? group : 'search'}>
              <p className="macro-count" role="status">
                <strong>{listed.length}</strong> {looked === '' ? `${group} ` : ''}{listed.length === 1 ? 'macro' : 'macros'}
                {looked === '' ? '' : ' found'}
              </p>
              <ul>
                {listed.map((m) => (
                  <Listed key={m.id} macro={m} chosen={chosen?.id === m.id} choose={() => {
                    setGroup(m.group)
                    select(m.id)
                  }} />
                ))}
              </ul>
            </div>

            <div className="macro-detail">
              {!shown || !chosen ? (
                <p className="sheet-empty">Pick a macro from the list to read how it is used and to run it.</p>
              ) : showSource && shown.source ? (
                <pre className="macro-source">{shown.source}</pre>
              ) : (
                <article className="macro-about">
                  <p className="macro-where">{chosen.group}</p>
                  <h2>{chosen.name}</h2>
                  <p>{chosen.summary}</p>
                  {chosen.blocked && <p className="macro-warn">Can’t be run from here. {chosen.blocked}</p>}
                  {chosen.cautions.length > 0 && <p className="macro-warn">{chosen.cautions.join(' · ')}</p>}
                  {chosen.notes && (
                    <>
                      <h3>How to use</h3>
                      <p className="macro-notes">{chosen.notes}</p>
                    </>
                  )}
                  <p className="macro-where">
                    {credit(library)} · <a href={chosen.url} target="_blank" rel="noreferrer">Open on codestack.net</a>
                  </p>
                </article>
              )}
            </div>
          </div>
        )}
      </div>
    </Workspace>
  )
}
