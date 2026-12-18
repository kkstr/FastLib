import { useEffect, useState } from 'react'
import { api, type FitResult, type FitsPage, type HoleAnswer, type HolesPage } from './api'
import { Ribbon, RibbonButton, RibbonGroup } from './Ribbon'
import { Group, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))
const um = (v: number) => `${v > 0 ? '+' : ''}${Number(v.toFixed(2))}`
const mm = (v: number) => v.toFixed(3)

type Tool = 'fit' | 'hole'

/** Calculators that need no CAD system. Every figure comes from the program; this only asks and shows. */
export function ToolsPanel(props: { active: boolean }) {
  const [tool, setTool] = useState<Tool>('fit')
  const [state, setState] = useState<FitState>({ size: '25', hole: 'H7', shaft: 'g6' })
  const { result, error } = useFit(state)
  return (
    <Workspace panel={tool === 'fit' ? <FitControls state={state} setState={(next) => setState((s) => ({ ...s, ...next }))} result={result} error={error} /> : <HoleControls />}>
      <Ribbon active={props.active}>
        <RibbonGroup label="Fits">
          <RibbonButton icon="part:tool-fit" label="Limits & Fits" title="ISO 286 tolerances of a hole and shaft, and what the fit is" pressed={tool === 'fit'} onClick={() => setTool('fit')} />
        </RibbonGroup>
        <RibbonGroup label="Holes">
          <RibbonButton icon="part:tool-hole" label="Holes" title="Clearance holes (ISO 273) and tapped hole sizes" pressed={tool === 'hole'} onClick={() => setTool('hole')} />
        </RibbonGroup>
      </Ribbon>
      {tool === 'fit' ? <FitDiagram result={result} /> : <HoleHint />}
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
            <table>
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
            <table>
              <tbody>
                <tr><th scope="row">Fine, H12</th><td>{note(answer.fine)}</td></tr>
                <tr><th scope="row">Medium, H13</th><td>{note(answer.medium)}</td></tr>
                <tr><th scope="row">Coarse, H14</th><td>{note(answer.coarse)}</td></tr>
              </tbody>
            </table>
          </Group>
          <Group title="Tapped hole">
            <table>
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
