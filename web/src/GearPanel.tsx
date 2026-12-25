import { useEffect, useRef, useState } from 'react'
import { api, type BearingBuildResult, type GearField, type GearPage, type GearRequest } from './api'
import { useBuild } from './built'
import { BuiltGroup } from './BuiltGroup'
import type { Busy } from './busy'
import { useCad } from './cad'
import { CommandButtons } from './CommandButtons'
import { DrawingView } from './DrawingView'
import { useLiveCheck } from './liveCheck'
import { MaterialField } from './MaterialField'
import { NumberBox } from './NumberBox'
import { Ribbon, RibbonButton, RibbonGroup } from './Ribbon'
import { CheckProblem, DesignChecker, Group, Workspace } from './Workspace'
import { message } from './message'

const defaults: GearRequest = { typeId: 'spur' }

/** Gears, racks and worm drives. What each asks for, and everything worked out from it, comes from the program. */
export function GearPanel(props: { active: boolean; connected: boolean; busy: Busy; setBusy: (b: Busy) => void }) {
  const [page, setPage] = useState<GearPage | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<GearRequest>(defaults)
  const panelRef = useRef<HTMLElement>(null)
  const cad = useCad()
  const { built, error: buildError, clear, build } = useBuild<BearingBuildResult>(props.setBusy)

  useEffect(() => {
    api.gearPage().then(setPage, (e: unknown) => setLoadError(message(e)))
  }, [])

  const check = useLiveCheck(request, api.checkGear)
  const { evaluation } = check
  const sheet = evaluation?.valid ? check.sheet : null

  const update = (next: GearRequest) => {
    clear()
    setRequest(next)
  }

  const type = page?.types.find((t) => t.id === request.typeId)

  const choose = (typeId: string) => {
    // Sizes that both kinds ask for stay, so a pinion and its rack share a module
    const next = page?.types.find((t) => t.id === typeId)
    if (!next) return
    const keep = (key: string) => key === 'module' || key === 'pressureAngle' || key === 'hand' || key === 'starts' || key === 'diameter'
    const values = Object.fromEntries(Object.entries(request.values ?? {}).filter(([key]) => keep(key) && next.fields.some((f) => f.key === key)))
    update({ typeId, values })
  }

  if (loadError && !page) return <p className="status bad page-message">{loadError}</p>
  if (!page || !type) return <p className="status idle page-message">Loading…</p>

  const set = (field: GearField, value: number | undefined) => {
    const values = { ...request.values }
    if (value === undefined) delete values[field.key]
    else values[field.key] = value
    update({ ...request, values })
  }

  const cut = !type.needsTeethCut || cad.gearTeeth

  const canBuild = props.connected && props.busy === null && cut && check.current && (evaluation?.valid ?? false)
  const reset = () => update({ typeId: request.typeId })

  const panel = (
    <>
      <CheckProblem check={check} />
      {evaluation && !check.error && (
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
                    <select aria-label={f.label} value={String(request.values?.[f.key] ?? f.default)} onChange={(e) => set(f, Number(e.target.value))}>
                      {f.choices.map((c) => <option key={c.value} value={String(c.value)}>{c.label}</option>)}
                    </select>
                  ) : (
                    <NumberBox label={f.label} filled usual={f.default} value={request.values?.[f.key]} onChange={(v) => set(f, v)} />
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

      <BuiltGroup built={built} error={buildError} placeholder="C:\Parts" remembered="outputFolder" page="gears" />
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
        <CommandButtons noBatch panel={panelRef} canBuild={canBuild} building={props.busy === 'build'} canSave={built !== null} canPrint={check.current && sheet !== null} sheet={check.current ? sheet : null} onBuild={() => void build(() => api.buildGear(request))} onReset={reset} />
      </Ribbon>
      <DrawingView sheet={sheet} />
    </Workspace>
  )
}
