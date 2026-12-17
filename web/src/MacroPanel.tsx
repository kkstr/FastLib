import { useEffect, useRef, useState } from 'react'
import { api, type MacroDetail, type MacroLibrary, type MacroSetting } from './api'
import type { Busy } from './busy'
import { useCad } from './cad'
import { Ribbon, RibbonButton, RibbonGroup, RibbonMenus, type Menu } from './Ribbon'
import { Field, Group, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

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

/** The macro library: each category a drop-down on the ribbon; set what a macro asks for and run it on what
 * is open. */
export function MacroPanel(props: { active: boolean; connected: boolean; busy: Busy; setBusy: (b: Busy) => void }) {
  const cad = useCad()
  const [library, setLibrary] = useState<MacroLibrary | null>(null)
  const [error, setError] = useState<string | null>(null)
  // The system whose macros are shown; until one is picked, the one that builds
  const [picked, setPicked] = useState<string | null>(null)
  const [text, setText] = useState('')
  const [detail, setDetail] = useState<MacroDetail | null>(null)
  // Only the settings that have been changed
  const [values, setValues] = useState<Record<string, string>>({})
  const [outcome, setOutcome] = useState<{ ok: boolean; text: string } | null>(null)
  const [showSource, setShowSource] = useState(false)
  const chosenRef = useRef('')

  useEffect(() => {
    api.macros().then(setLibrary, (e: unknown) => setError(message(e)))
  }, [])

  const select = (id: string) => {
    setText('')
    if (chosenRef.current === id) return
    chosenRef.current = id
    setDetail(null)
    setValues({})
    setOutcome(null)
    api.macro(id).then(
      (d) => {
        if (chosenRef.current === id) setDetail(d)
      },
      (e: unknown) => setError(message(e)),
    )
  }

  const system = SYSTEMS.find((s) => s.id === (picked ?? cad.id)) ?? SYSTEMS[0]
  // The library is CodeStack's, which is all for SOLIDWORKS
  const own = system.id === 'solidworks'
  const macros = own ? (library?.macros ?? []) : []
  const looked = text.trim().toLowerCase()
  const found = looked === '' ? [] : macros.filter((m) => `${m.name} ${m.summary}`.toLowerCase().includes(looked))

  const shown = own ? detail : null
  const chosen = shown?.macro
  const canRun = chosen !== undefined && chosen.blocked === null && cad.macros && props.connected && props.busy === null

  const menus: Menu[] = [...new Set(macros.map((m) => m.group))].sort().map((group) => {
    const inGroup = macros.filter((m) => m.group === group)
    return {
      key: group,
      icon: picture(group),
      label: group,
      title: `${group}: ${inGroup.length} ${inGroup.length === 1 ? 'macro' : 'macros'}`,
      pressed: chosen?.group === group,
      items: inGroup.map((m) => ({
        key: m.id,
        label: m.name,
        title: m.blocked ? `Can’t be run from here. ${m.blocked}` : m.summary,
        muted: m.blocked !== null,
        chosen: chosen?.id === m.id,
      })),
      onChoose: select,
    }
  })

  const run = async () => {
    if (!shown) return
    const { macro } = shown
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
      {!own ? (
        <p className="status idle">There are no {system.name} macros yet.</p>
      ) : (
        <>
          {!cad.macros && <p className="status idle">These are SOLIDWORKS macros: {cad.name} can’t run them.</p>}

          <Group title="Find">
            <Field icon="NUMERICAL_PARAMETERS" label="Search">
              <input type="text" aria-label="Search" placeholder="Search all macros" value={text} onChange={(e) => setText(e.target.value)} />
            </Field>
            {looked !== '' && (
              <div className="macro-found" role="group" aria-label="Macros found">
                {found.length === 0 && <p className="hint">No macro matches.</p>}
                {found.map((m) => (
                  <button key={m.id} type="button" className={m.blocked ? 'muted' : undefined} title={m.summary} onClick={() => select(m.id)}>
                    {m.name}
                  </button>
                ))}
              </div>
            )}
          </Group>

          {outcome && <p className={`status ${outcome.ok ? 'ok' : 'bad'}`} role="status">{outcome.text}</p>}

          {shown && shown.macro.blocked === null && shown.settings.length > 0 && (
            <Group title="Settings">
              {shown.settings.map((s) => (
                <Setting key={`${shown.macro.id} ${s.name}`} setting={s} value={values[s.name] ?? s.value} change={(v) => setValues((now) => ({ ...now, [s.name]: v }))} />
              ))}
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
              <button key={s.id} type="button" className="rb-supplier" aria-pressed={s.id === system.id} onClick={() => setPicked(s.id)}>
                {s.name}
              </button>
            ))}
          </div>
          <span className="rb-caption" aria-hidden="true">Macros for</span>
        </div>
        <RibbonGroup label="Macro">
          <RibbonButton icon="FLYOUT_MACROS" label={props.busy === 'macro' ? 'Running…' : 'Run'} title={`Run the chosen macro in ${cad.name}`} disabled={!canRun} onClick={() => void run()} />
          <RibbonButton icon="STANDARD_OPEN" label="Source" title="Show the chosen macro’s code" pressed={showSource} disabled={!shown?.source} onClick={() => setShowSource((s) => !s)} />
        </RibbonGroup>
        {menus.length > 0 && (
          <RibbonGroup label="Library">
            <RibbonMenus menus={menus} />
          </RibbonGroup>
        )}
      </Ribbon>

      <div className="results">
        {!own ? (
          <p className="sheet-empty">There are no {system.name} macros yet. The library is CodeStack’s, which is written for SOLIDWORKS.</p>
        ) : library === null ? (
          <p className="sheet-empty">{error ?? 'Loading…'}</p>
        ) : !shown || !chosen ? (
          <p className="sheet-empty">
            Choose a macro from a heading on the ribbon.
            <br />
            {macros.length} macros from CodeStack (Xarial, MIT licence), {library.date}.
          </p>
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
              From CodeStack (Xarial, MIT licence), {library.date} · <a href={chosen.url} target="_blank" rel="noreferrer">Open on codestack.net</a>
            </p>
          </article>
        )}
      </div>
    </Workspace>
  )
}
