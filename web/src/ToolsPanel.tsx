import { useEffect, useState } from 'react'
import { api, type FitResult, type Jump, type FitsPage, type HoleAnswer, type HolesPage, type JointPage, type JointRequest, type JointResult } from './api'
import { Ribbon, RibbonButton, RibbonGroup } from './Ribbon'
import { Group, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))
const um = (v: number) => `${v > 0 ? '+' : ''}${Number(v.toFixed(2))}`
const mm = (v: number) => v.toFixed(3)

type Tool = 'fit' | 'hole' | 'joint'

/** Calculators that need no CAD system. Every figure comes from the program; this only asks and shows. */
export function ToolsPanel(props: { active: boolean; jump?: Jump }) {
  const [tool, setTool] = useState<Tool>('fit')
  // A search result names the tool to open
  const [handled, setHandled] = useState(0)
  if (props.jump && props.jump.seq !== handled) {
    setHandled(props.jump.seq)
    if (props.jump.typeId === 'fit' || props.jump.typeId === 'joint' || props.jump.typeId === 'hole') setTool(props.jump.typeId)
  }
  const [state, setState] = useState<FitState>({ size: '25', hole: 'H7', shaft: 'g6' })
  const { result, error } = useFit(state)
  const [joint, setJoint] = useState<JointResult | null>(null)
  const panel =
    tool === 'fit' ? <FitControls state={state} setState={(next) => setState((s) => ({ ...s, ...next }))} result={result} error={error} />
    : tool === 'hole' ? <HoleControls />
    : <JointControls onResult={setJoint} />
  return (
    <Workspace panel={panel}>
      <Ribbon active={props.active}>
        <RibbonGroup label="Fits">
          <RibbonButton icon="part:tool-fit" label="Limits & Fits" title="ISO 286 tolerances of a hole and shaft, and what the fit is" pressed={tool === 'fit'} onClick={() => setTool('fit')} />
        </RibbonGroup>
        <RibbonGroup label="Joints">
          <RibbonButton icon="part:tool-joint" label="Joint Check" title="Preload, tightening torque and screw length for a bolted joint" pressed={tool === 'joint'} onClick={() => setTool('joint')} />
        </RibbonGroup>
        <RibbonGroup label="Holes">
          <RibbonButton icon="part:tool-hole" label="Holes" title="Clearance holes (ISO 273) and tapped hole sizes" pressed={tool === 'hole'} onClick={() => setTool('hole')} />
        </RibbonGroup>
      </Ribbon>
      {tool === 'fit' ? <FitDiagram result={result} /> : tool === 'joint' ? <JointDiagram result={joint} /> : <HoleHint />}
    </Workspace>
  )
}

type FitState = { size: string; hole: string; shaft: string }

/** The answer for what is typed; nothing is asked while the size isn't a number. */
function useFit(state: FitState) {
  const [answer, setAnswer] = useState<{ key: string; result: FitResult } | null>(null)
  const [error, setError] = useState<string | null>(null)
  const size = Number(state.size)
  const key = `${state.size}|${state.hole}|${state.shaft}`
  const askable = state.size.trim() !== '' && Number.isFinite(size)
  useEffect(() => {
    if (!askable) return
    const timer = setTimeout(() => {
      api.checkFit(size, state.hole, state.shaft).then(
        (result) => {
          setAnswer({ key, result })
          setError(null)
        },
        (e: unknown) => setError(message(e)),
      )
    }, 150)
    return () => clearTimeout(timer)
  }, [askable, size, state.hole, state.shaft, key])
  return { result: askable && answer?.key === key ? answer.result : null, error }
}

function Code(props: { label: string; letters: string[]; grades: number[]; value: string; onChange: (v: string) => void }) {
  const match = /^([A-Za-z]+)(\d+)$/.exec(props.value)
  const letter = match?.[1] ?? props.letters[0]
  const grade = Number(match?.[2] ?? 7)
  return (
    <div className="tool-pair">
      <select aria-label={`${props.label} letter`} value={letter} onChange={(e) => props.onChange(`${e.target.value}${grade}`)}>
        {props.letters.map((l) => <option key={l} value={l}>{l}</option>)}
      </select>
      <select aria-label={`${props.label} grade`} value={grade} onChange={(e) => props.onChange(`${letter}${e.target.value}`)}>
        {props.grades.map((g) => <option key={g} value={g}>IT{g}</option>)}
      </select>
    </div>
  )
}

function FitControls({ state, setState: setFit, result, error }: { state: FitState; setState: (next: Partial<FitState>) => void; result: FitResult | null; error: string | null }) {
  const [page, setPage] = useState<FitsPage | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  useEffect(() => {
    api.fitsPage().then(setPage, (e: unknown) => setLoadError(message(e)))
  }, [])
  if (loadError && !page) return <p className="status bad page-message">{loadError}</p>
  if (!page) return <p className="status idle page-message">Loading…</p>
  const grades = Array.from({ length: page.lastGrade - page.firstGrade + 1 }, (_, i) => page.firstGrade + i)
  const common = `${state.hole}/${state.shaft}`
  return (
    <>
      <Group title="Limits & Fits (ISO 286-1)">
        <table className="gear-values">
          <tbody>
            <tr>
              <th scope="row">Basic size</th>
              <td><input aria-label="Basic size" type="number" step="any" min="0" max={page.maxSize} value={state.size} onChange={(e) => setFit({ size: e.target.value })} /></td>
              <td>mm</td>
            </tr>
            <tr>
              <th scope="row">Hole</th>
              <td><Code label="Hole" letters={page.holeLetters} grades={grades} value={state.hole} onChange={(hole) => setFit({ hole })} /></td>
              <td />
            </tr>
            <tr>
              <th scope="row">Shaft</th>
              <td><Code label="Shaft" letters={page.shaftLetters} grades={grades} value={state.shaft} onChange={(shaft) => setFit({ shaft })} /></td>
              <td />
            </tr>
            <tr>
              <th scope="row">Common fits</th>
              <td>
                <select aria-label="Common fits" value={page.common.some((f) => `${f.hole}/${f.shaft}` === common) ? common : ''} onChange={(e) => {
                  const [hole, shaft] = e.target.value.split('/')
                  if (hole && shaft) setFit({ hole, shaft })
                }}>
                  <option value="">Pick a pair…</option>
                  {page.common.map((f) => <option key={`${f.hole}/${f.shaft}`} value={`${f.hole}/${f.shaft}`}>{f.hole}/{f.shaft}</option>)}
                </select>
              </td>
              <td />
            </tr>
          </tbody>
        </table>
      </Group>

      {error && <p className="status bad" role="alert">{error}</p>}
      {result && !result.isValid && (
        <div className="status bad" role="alert">
          <strong>✖ Can’t work this out</strong>
          <ul>{result.problems.map((p) => <li key={p}>{p}</li>)}</ul>
        </div>
      )}
      {result?.isValid && result.hole && result.shaft && (
        <>
          <Group title={`${result.size} ${result.hole.designation}/${result.shaft.designation}`}>
            <p className="status idle"><strong>{result.kind}</strong></p>
            <table className="tool-values">
              <tbody>
                <tr><th scope="row">Hole {result.hole.designation}</th><td>{mm(result.holeMin)} to {mm(result.holeMax)} mm</td></tr>
                <tr><th scope="row">&nbsp;&nbsp;deviations</th><td>{um(result.hole.lower)} / {um(result.hole.upper)} µm</td></tr>
                <tr><th scope="row">Shaft {result.shaft.designation}</th><td>{mm(result.shaftMin)} to {mm(result.shaftMax)} mm</td></tr>
                <tr><th scope="row">&nbsp;&nbsp;deviations</th><td>{um(result.shaft.lower)} / {um(result.shaft.upper)} µm</td></tr>
                <tr><th scope="row">Smallest clearance</th><td>{um(result.minClearance)} µm</td></tr>
                <tr><th scope="row">Largest clearance</th><td>{um(result.maxClearance)} µm</td></tr>
              </tbody>
            </table>
            <p className="hint">A minus clearance is interference.</p>
            {result.notes.map((n) => <p key={n} className="status warn">⚠ {n}</p>)}
          </Group>
        </>
      )}
      <Group title="About these figures" closed>
        <p className="hint">
          ISO 286-1:1988 tables for basic sizes up to 500 mm, with the letters c d e f g h js k m n p r s u (holes in capitals).
          Check anything critical against your copy of the standard.
        </p>
      </Group>
    </>
  )
}

/** The tolerance zones drawn against the zero line, to scale. */
function FitDiagram({ result }: { result: FitResult | null }) {
  if (!result?.isValid || !result.hole || !result.shaft) {
    return <p className="status idle page-message">Pick a hole and a shaft.</p>
  }
  const { hole, shaft } = result
  const top = Math.max(hole.upper, shaft.upper, 0)
  const bottom = Math.min(hole.lower, shaft.lower, 0)
  const span = Math.max(top - bottom, 1)
  const pad = span * 0.25
  const hi = top + pad
  const lo = bottom - pad
  const H = 520
  const W = 720
  const y = (v: number) => 30 + ((hi - v) / (hi - lo)) * (H - 70)
  const step = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000].find((s) => (hi - lo) / s <= 8) ?? 5000
  const ticks: number[] = []
  for (let v = Math.ceil(lo / step) * step; v <= hi; v += step) ticks.push(v)
  const zone = (z: { upper: number; lower: number }, x0: number, cls: string) => (
    <rect className={cls} x={x0} y={y(z.upper)} width={150} height={Math.max(y(z.lower) - y(z.upper), 1.5)} />
  )
  return (
    <svg className="tool-diagram" viewBox={`0 0 ${W} ${H}`} role="img" aria-label={`Tolerance zones of ${hole.designation} and ${shaft.designation}`}>
      {ticks.map((v) => (
        <g key={v}>
          <line className="grid" x1={90} x2={W - 30} y1={y(v)} y2={y(v)} />
          <text x={84} y={y(v) + 4} textAnchor="end">{v}</text>
        </g>
      ))}
      <line className="zero" x1={90} x2={W - 30} y1={y(0)} y2={y(0)} />
      <text x={90} y={18}>µm from the basic size {result.size} mm</text>
      {zone(hole, 180, 'zone-hole')}
      {zone(shaft, 430, 'zone-shaft')}
      <text x={255} y={H - 16} textAnchor="middle">Hole {hole.designation}</text>
      <text x={505} y={H - 16} textAnchor="middle">Shaft {shaft.designation}</text>
      <text x={255} y={y(hole.upper) - 6} textAnchor="middle">{um(hole.upper)}</text>
      <text x={255} y={y(hole.lower) + 16} textAnchor="middle">{um(hole.lower)}</text>
      <text x={505} y={y(shaft.upper) - 6} textAnchor="middle">{um(shaft.upper)}</text>
      <text x={505} y={y(shaft.lower) + 16} textAnchor="middle">{um(shaft.lower)}</text>
    </svg>
  )
}

function HoleControls() {
  const [page, setPage] = useState<HolesPage | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [size, setSize] = useState('M8')
  const [pitch, setPitch] = useState<number | null>(null)
  const [answer, setAnswer] = useState<HoleAnswer | null>(null)
  useEffect(() => {
    api.holesPage().then(setPage, (e: unknown) => setLoadError(message(e)))
  }, [])
  useEffect(() => {
    api.holeSizes(size, pitch ?? undefined).then(setAnswer, (e: unknown) => setLoadError(message(e)))
  }, [size, pitch])
  if (loadError && !page) return <p className="status bad page-message">{loadError}</p>
  if (!page) return <p className="status idle page-message">Loading…</p>
  const entry = page.sizes.find((s) => s.label === size)
  const pitches = entry ? [entry.coarse, ...entry.fine] : []
  const note = (v: number | null) => (v === null ? '–' : `${v.toFixed(1)} mm`)
  return (
    <>
      <Group title="Holes for a metric screw">
        <table className="gear-values">
          <tbody>
            <tr>
              <th scope="row">Thread</th>
              <td>
                <select aria-label="Thread" value={size} onChange={(e) => { setSize(e.target.value); setPitch(null) }}>
                  {page.sizes.map((s) => <option key={s.label} value={s.label}>{s.label}</option>)}
                </select>
              </td>
              <td />
            </tr>
            <tr>
              <th scope="row">Pitch</th>
              <td>
                <select aria-label="Pitch" value={pitch ?? entry?.coarse ?? ''} onChange={(e) => setPitch(Number(e.target.value))}>
                  {pitches.map((p, i) => <option key={p} value={p}>{p}{i === 0 ? ' (coarse)' : ''}</option>)}
                </select>
              </td>
              <td>mm</td>
            </tr>
          </tbody>
        </table>
      </Group>
      {answer && (
        <>
          <Group title="Clearance hole (ISO 273)">
            <table className="tool-values">
              <tbody>
                <tr><th scope="row">Fine, H12</th><td>{note(answer.fine)}</td></tr>
                <tr><th scope="row">Medium, H13</th><td>{note(answer.medium)}</td></tr>
                <tr><th scope="row">Coarse, H14</th><td>{note(answer.coarse)}</td></tr>
              </tbody>
            </table>
          </Group>
          <Group title="Tapped hole">
            <table className="tool-values">
              <tbody>
                <tr><th scope="row">Minor diameter D1</th><td>{answer.minorDiameter.toFixed(3)} mm</td></tr>
                <tr><th scope="row">Tap drill</th><td>{answer.tapDrill.toFixed(1)} mm</td></tr>
              </tbody>
            </table>
            <p className="hint">D1 is the basic minor diameter of the internal thread (d − 1.0825 P). The tap drill is the usual d − P: common practice, not a figure of the standard.</p>
          </Group>
          {answer.notes.map((n) => <p key={n} className="status warn">⚠ {n}</p>)}
        </>
      )}
    </>
  )
}

function HoleHint() {
  return <p className="status idle page-message">Clearance and tapped hole sizes for the thread chosen on the left.</p>
}

const JOINT_START: JointRequest = {
  size: 'M8', classId: '8.8', kind: 'nut', grip: 20, washerUnderHead: true, washerUnderNut: true, material: 'steel', utilisation: 0.75, k: 0.2,
}

function JointControls({ onResult }: { onResult: (r: JointResult | null) => void }) {
  const [page, setPage] = useState<JointPage | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<JointRequest>(JOINT_START)
  // What is typed in the boxes with a number: a half-typed one isn't sent
  const [typed, setTyped] = useState({ grip: '20', share: '75', k: '0.2' })
  const [result, setResult] = useState<JointResult | null>(null)
  useEffect(() => {
    api.jointPage().then(setPage, (e: unknown) => setLoadError(message(e)))
  }, [])
  useEffect(() => {
    const timer = setTimeout(() => {
      api.checkJoint(request).then(
        (r) => {
          setResult(r)
          onResult(r)
        },
        (e: unknown) => setLoadError(message(e)),
      )
    }, 150)
    return () => clearTimeout(timer)
  }, [request, onResult])
  if (loadError && !page) return <p className="status bad page-message">{loadError}</p>
  if (!page) return <p className="status idle page-message">Loading…</p>
  const entry = page.sizes.find((s) => s.label === request.size)
  const pitches = entry ? [entry.coarse, ...entry.fine] : []
  const set = (next: Partial<JointRequest>) => setRequest((r) => ({ ...r, ...next }))
  const number = (key: 'grip' | 'share' | 'k', text: string, apply: (v: number) => Partial<JointRequest>) => {
    setTyped((t) => ({ ...t, [key]: text }))
    const v = Number(text)
    if (text.trim() !== '' && Number.isFinite(v)) set(apply(v))
  }
  const friction = page.friction.find((f) => f.k === request.k)
  return (
    <>
      <Group title="Bolted joint">
        <table className="gear-values">
          <tbody>
            <tr>
              <th scope="row">Thread</th>
              <td>
                <select aria-label="Thread" value={request.size} onChange={(e) => set({ size: e.target.value, pitch: undefined })}>
                  {page.sizes.map((s) => <option key={s.label} value={s.label}>{s.label}</option>)}
                </select>
              </td>
              <td />
            </tr>
            <tr>
              <th scope="row">Pitch</th>
              <td>
                <select aria-label="Pitch" value={request.pitch ?? entry?.coarse ?? ''} onChange={(e) => set({ pitch: Number(e.target.value) })}>
                  {pitches.map((p, i) => <option key={p} value={p}>{p}{i === 0 ? ' (coarse)' : ''}</option>)}
                </select>
              </td>
              <td>mm</td>
            </tr>
            <tr>
              <th scope="row">Property class</th>
              <td>
                <select aria-label="Property class" value={request.classId} onChange={(e) => set({ classId: e.target.value })}>
                  {page.classes.map((c) => <option key={c.id} value={c.id}>{c.id}</option>)}
                </select>
              </td>
              <td />
            </tr>
            <tr>
              <th scope="row">Joint</th>
              <td>
                <select aria-label="Joint" value={request.kind} onChange={(e) => set({ kind: e.target.value as 'nut' | 'tapped' })}>
                  <option value="nut">Through bolt and nut</option>
                  <option value="tapped">Screw into a tapped hole</option>
                </select>
              </td>
              <td />
            </tr>
            <tr>
              <th scope="row">Clamped parts</th>
              <td><input aria-label="Clamped thickness" type="number" step="any" min="0" value={typed.grip} onChange={(e) => number('grip', e.target.value, (v) => ({ grip: v }))} /></td>
              <td>mm</td>
            </tr>
            {request.kind === 'tapped' && (
              <tr>
                <th scope="row">Hole material</th>
                <td>
                  <select aria-label="Hole material" value={request.material} onChange={(e) => set({ material: e.target.value })}>
                    {page.materials.map((m) => <option key={m.id} value={m.id}>{m.label}</option>)}
                  </select>
                </td>
                <td />
              </tr>
            )}
            <tr>
              <th scope="row">Washer, head</th>
              <td><input aria-label="Washer under the head" type="checkbox" checked={request.washerUnderHead} onChange={(e) => set({ washerUnderHead: e.target.checked })} /></td>
              <td />
            </tr>
            {request.kind === 'nut' && (
              <tr>
                <th scope="row">Washer, nut</th>
                <td><input aria-label="Washer under the nut" type="checkbox" checked={request.washerUnderNut} onChange={(e) => set({ washerUnderNut: e.target.checked })} /></td>
                <td />
              </tr>
            )}
            <tr>
              <th scope="row">Of test load</th>
              <td><input aria-label="Share of the test load" type="number" step="any" min="0" max="100" value={typed.share} onChange={(e) => number('share', e.target.value, (v) => ({ utilisation: v / 100 }))} /></td>
              <td>%</td>
            </tr>
            <tr>
              <th scope="row">Friction</th>
              <td>
                <select aria-label="Friction preset" value={friction ? String(friction.k) : ''} onChange={(e) => {
                  if (e.target.value === '') return
                  setTyped((t) => ({ ...t, k: e.target.value }))
                  set({ k: Number(e.target.value) })
                }}>
                  <option value="">Own value</option>
                  {page.friction.map((f) => <option key={f.k} value={String(f.k)}>{f.label}</option>)}
                </select>
              </td>
              <td />
            </tr>
            <tr>
              <th scope="row">Nut factor K</th>
              <td><input aria-label="Nut factor K" type="number" step="any" min="0" max="1" value={typed.k} onChange={(e) => number('k', e.target.value, (v) => ({ k: v }))} /></td>
              <td />
            </tr>
          </tbody>
        </table>
      </Group>

      {result && !result.isValid && (
        <div className="status bad" role="alert">
          <strong>✖ Can’t work this out</strong>
          <ul>{result.problems.map((p) => <li key={p}>{p}</li>)}</ul>
        </div>
      )}
      {result?.isValid && (
        <>
          <Group title={`${result.size} × ${result.pitch}, class ${request.classId}`}>
            <table className="tool-values">
              <tbody>
                <tr><th scope="row">Stress area</th><td>{result.stressArea.toFixed(1)} mm²</td></tr>
                <tr><th scope="row">Test load</th><td>{(result.testLoad / 1000).toFixed(2)} kN</td></tr>
                <tr><th scope="row">Preload</th><td>{(result.preload / 1000).toFixed(2)} kN</td></tr>
                <tr><th scope="row">Tightening torque</th><td>{result.torque.toFixed(1)} N·m</td></tr>
              </tbody>
            </table>
          </Group>
          <Group title="Screw length">
            <table className="tool-values">
              <tbody>
                {result.lines.map((l) => <tr key={l.label}><th scope="row">{l.label}</th><td>{l.value}</td></tr>)}
                <tr><th scope="row">Needed at least</th><td>{result.requiredLength.toFixed(1)} mm</td></tr>
                <tr><th scope="row">Standard length</th><td>{result.standardLength === null ? 'none long enough' : `${result.standardLength} mm`}</td></tr>
              </tbody>
            </table>
          </Group>
          {result.warnings.map((w) => <p key={w} className="status warn">⚠ {w}</p>)}
        </>
      )}
      <Group title="About these figures" closed>
        <p className="hint">
          Stress area is from the thread’s pitch and minor diameters (ISO 898-1); the test stresses are ISO 898-1’s for the class (as tabulated
          by T R Fastenings: check against your copy). Torque is T = K F d. The nut factor, the share of the test load, the 2-pitch protrusion
          and the engagement lengths (1 d steel, 1.5 d cast iron, 2 d aluminium) are common practice, not figures of a standard. This is a
          starting point, not a joint analysis (VDI 2230).
        </p>
      </Group>
    </>
  )
}

/** The joint from under the head down, to scale: head, washers, clamped parts, nut or tapped engagement. */
function JointDiagram({ result }: { result: JointResult | null }) {
  if (!result?.isValid) return <p className="status idle page-message">Fill in the joint on the left.</p>
  const length = result.standardLength ?? result.requiredLength
  const top = 90
  const bottom = 470
  const scale = (bottom - top) / Math.max(length, result.requiredLength) * 0.85
  const head = Math.min(60, Math.max(24, length * scale * 0.12))
  const colours: Record<string, string> = { washer: '#b9c2cc', plates: '#9fb4d2', nut: '#d2b36a', protrusion: 'none', hole: '#9fb4d2' }
  const layers = result.stack.map((s, i) => {
    const before = result.stack.slice(0, i).reduce((sum, p) => sum + p.thickness, 0)
    return { ...s, y: top + head + before * scale, h: s.thickness * scale }
  })
  const shankEnd = top + head + length * scale
  const x = 250
  return (
    <svg className="tool-diagram" viewBox="0 0 720 520" role="img" aria-label="The joint to scale">
      <text x={20} y={26}>{result.size} × {result.requiredLength.toFixed(1)} mm needed, {result.standardLength === null ? 'no standard length' : `${result.standardLength} mm standard`}</text>
      <rect x={x - 60} y={top} width={120 + 120} height={head} fill="#cfd6de" stroke="#15191e" />
      <text x={x + 190} y={top + head / 2 + 5}>Head</text>
      {layers.map((l) => (
        <g key={`${l.kind}${l.y}`}>
          <rect x={x - 60} y={l.y} width={240} height={Math.max(l.h, 1)} fill={colours[l.kind] ?? '#ccc'} fillOpacity={l.kind === 'protrusion' ? 0 : 0.55} stroke={l.kind === 'protrusion' ? 'none' : '#15191e'} />
          <text x={x + 190} y={l.y + Math.max(l.h, 14) / 2 + 4}>{l.label}, {l.thickness.toFixed(1)} mm</text>
        </g>
      ))}
      <rect x={x + 30} y={top + head} width={60} height={Math.max(shankEnd - top - head, 1)} fill="#e4e8ec" stroke="#15191e" />
    </svg>
  )
}
