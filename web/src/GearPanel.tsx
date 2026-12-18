import { useEffect, useRef, useState } from 'react'
import { api, type BearingBuildResult, type GearField, type GearPage, type GearRequest } from './api'
import type { Busy } from './busy'
import { useCad } from './cad'
import { CheckTable } from './CheckTable'
import { CommandButtons } from './CommandButtons'
import { DrawingView } from './DrawingView'
import { useForCad } from './forCad'
import { useLiveCheck } from './liveCheck'
import { MaterialField } from './MaterialField'
import { Ribbon, RibbonButton, RibbonGroup } from './Ribbon'
import { SavePanel } from './SavePanel'
import { DesignChecker, Group, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

const defaults: GearRequest = { typeId: 'spur' }

/** Gears, racks and worm drives. What each asks for, and everything worked out from it, comes from the program. */
export function GearPanel(props: { active: boolean; connected: boolean; busy: Busy; setBusy: (b: Busy) => void }) {
  const [page, setPage] = useState<GearPage | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<GearRequest>(defaults)
  // What is in each box, as typed: a half-typed number isn't sent
  const [typed, setTyped] = useState<Record<string, string>>({})
  const panelRef = useRef<HTMLElement>(null)
  const cad = useCad()
  const [result, setResult] = useForCad<BearingBuildResult>()
  const [buildError, setBuildError] = useForCad<string>()

  useEffect(() => {
    api.gearPage().then(setPage, (e: unknown) => setLoadError(message(e)))
  }, [])

  const checked = useLiveCheck(request, api.checkGear, setLoadError, 150)
  const evaluation = checked?.evaluation ?? null
  const sheet = checked?.sheet ?? null

  const update = (next: GearRequest) => {
    setResult(null)
    setBuildError(null)
    setRequest(next)
  }

  const type = page?.types.find((t) => t.id === request.typeId)

  const choose = (typeId: string) => {
    // Sizes that both kinds ask for stay, so a pinion and its rack share a module
    const next = page?.types.find((t) => t.id === typeId)
    if (!next) return
    const keep = (key: string) => key === 'module' || key === 'pressureAngle' || key === 'hand' || key === 'starts' || key === 'diameter'
    const values = Object.fromEntries(Object.entries(request.values ?? {}).filter(([key]) => keep(key) && next.fields.some((f) => f.key === key)))
    setTyped(Object.fromEntries(Object.entries(typed).filter(([key]) => key in values)))
    update({ typeId, values })
  }

  if (loadError && !page) return <p className="status bad page-message">{loadError}</p>
  if (!page || !type) return <p className="status idle page-message">Loading…</p>

  const set = (field: GearField, text: string) => {
    setTyped((t) => ({ ...t, [field.key]: text }))
    const values = { ...request.values }
    const v = Number(text)
    if (text.trim() === '' || !Number.isFinite(v)) delete values[field.key]
    else values[field.key] = v
    update({ ...request, values })
  }

  const cut = !type.needsTeethCut || cad.gearTeeth

  const build = async () => {
    props.setBusy('build')
    setResult(null)
    setBuildError(null)
    try {
      setResult(await api.buildGear(request))
    } catch (e) {
      setBuildError(message(e))
    } finally {
      props.setBusy(null)
    }
  }

  const allPass = result ? result.checks.length > 0 && result.checks.every((c) => c.pass) : false
  const canBuild = props.connected && props.busy === null && cut && (evaluation?.valid ?? false)
  const reset = () => {
    setTyped({})
    update({ typeId: request.typeId })
  }

  const panel = (
    <>
      {evaluation && (
        <DesignChecker
          problems={evaluation.problems}
          deviations={evaluation.deviations}
          standard={evaluation.standard}
          details={
            <>
              <strong>{evaluation.designation}</strong>
              <br />
              {evaluation.fileName} · {evaluation.material}
            </>
          }
        />
      )}

      <Group title={type.label}>
        <table className="gear-values">
          <tbody>
            {type.fields.map((f) => (
              <tr key={f.key}>
                <th scope="row">{f.label}</th>
                <td>
                  {f.choices ? (
                    <select aria-label={f.label} value={String(request.values?.[f.key] ?? f.default)} onChange={(e) => set(f, e.target.value)}>
                      {f.choices.map((c) => <option key={c.value} value={String(c.value)}>{c.label}</option>)}
                    </select>
                  ) : (
                    <input aria-label={f.label} type="number" step="any" min="0" value={typed[f.key] ?? String(f.default)} onChange={(e) => set(f, e.target.value)} />
                  )}
                </td>
                <td>{f.choices ? '' : f.unit}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <MaterialField value={request.material} own={type.materials} onChange={(material) => update({ ...request, material })} />
        {!cut && <p className="hint">Gear teeth can’t be cut in {cad.name} yet: build this in SOLIDWORKS (a rack builds in either).</p>}
        {cut && type.needsTeethCut && <p className="hint">A gear takes about 10 to 60 seconds: longer with more teeth.</p>}
      </Group>

      {evaluation && evaluation.data.length > 0 && (
        <Group title="Gear data, mm">
          <table>
            <tbody>
              {evaluation.data.map((d) => (
                <tr key={d.label}><th scope="row">{d.label}</th><td>{d.value}</td></tr>
              ))}
            </tbody>
          </table>
        </Group>
      )}

      <Group title="Properties written to the part" closed>
        <table>
          <tbody>
            {evaluation?.properties.map((p) => (
              <tr key={p.name}><th scope="row">{p.name}</th><td>{p.value}</td></tr>
            ))}
          </tbody>
        </table>
      </Group>

      {buildError && <p className="status bad" role="alert">{buildError}</p>}

      {result && (
        <Group title="Result">
          <p className={`status ${allPass ? 'ok' : 'bad'}`}>
            Built <strong>{result.document}</strong>:{' '}
            {allPass ? 'geometry matches the core.' : 'geometry check FAILED, see below.'}
          </p>
          {result.warnings.map((w) => <p key={w} className="status idle">{w}</p>)}
          <SavePanel
            key={result.document}
            label="Save to folder"
            placeholder="C:\Parts"
            remembered="outputFolder"
            fileName={result.fileName}
            save={(folder, overwrite) => api.save(result.document, folder, result.fileName, overwrite)}
          />
          <CheckTable checks={result.checks} />
        </Group>
      )}
    </>
  )

  return (
    <Workspace panel={panel} panelRef={panelRef}>
      <Ribbon active={props.active}>
        {[...new Set(page.types.map((t) => t.group))].map((group) => (
          <RibbonGroup key={group} label={group}>
            {page.types.filter((t) => t.group === group).map((t) => (
              <RibbonButton key={t.id} icon={`part:${t.id}`} label={t.shortName} title={t.label} pressed={t.id === request.typeId} onClick={() => choose(t.id)} />
            ))}
          </RibbonGroup>
        ))}
        <CommandButtons noBatch panel={panelRef} canBuild={canBuild} building={props.busy === 'build'} canSave={result !== null} canPrint={evaluation?.valid === true && sheet !== null} sheet={evaluation?.valid ? sheet : null} onBuild={() => void build()} onReset={reset} />
      </Ribbon>
      <DrawingView sheet={evaluation?.valid ? sheet : null} />
    </Workspace>
  )
}
