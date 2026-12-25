import { useEffect, useImperativeHandle, useRef, useState, type ReactNode, type Ref } from 'react'
import { api, type BearingBuildResult, type Jump, type MiscPage, type MiscRequest } from './api'
import type { Batch } from './batch'
import { useBuild } from './built'
import { BuiltGroup } from './BuiltGroup'
import type { Busy } from './busy'
import { CommandButtons } from './CommandButtons'
import { DrawingView } from './DrawingView'
import { HardwareButtons } from './HardwareButtons'
import { MaterialField } from './MaterialField'
import { useLiveCheck } from './liveCheck'
import { useCad } from './cad'
import { MiscBatchPanel } from './MiscBatchPanel'
import { NumberBox } from './NumberBox'
import { Ribbon } from './Ribbon'
import type { TypeChooser } from './typeChooser'
import { CheckProblem, DesignChecker, Field, Group, Workspace } from './Workspace'
import { message } from './message'

// SOLIDWORKS commands that look most like each part
const defaults: MiscRequest = { typeId: 'din471', size: '20' }

// Where each type starts when first chosen
const START: Record<string, string> = { din471: '20', din472: '40', iso3601: '011', iso6194: '30x47x7' }

/** Circlips, O-rings and shaft seals. Sizes, names and checks all come from the program. */
export function MiscPanel(props: {
  active: boolean
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
  batch: Batch
  ref?: Ref<TypeChooser>
  /** Buttons for the ribbon after this page's types. */
  ribbonEnd?: ReactNode
  /** A part the search chose: opened once the types are known. */
  jump?: Jump
}) {
  const [page, setPage] = useState<MiscPage | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<MiscRequest>(defaults)
  const panelRef = useRef<HTMLElement>(null)
  const cad = useCad()
  const { built, error: buildError, clear, build } = useBuild<BearingBuildResult>(props.setBusy)

  useEffect(() => {
    api.miscPage().then(setPage, (e: unknown) => setLoadError(message(e)))
  }, [])

  const check = useLiveCheck(request, api.checkMisc)
  const { evaluation } = check
  const sheet = evaluation?.valid ? check.sheet : null

  const update = (patch: Partial<MiscRequest>) => {
    clear()
    setRequest((r) => ({ ...r, ...patch }))
  }

  const type = page?.types.find((t) => t.id === request.typeId)

  const choose = (typeId: string) => {
    const next = page?.types.find((t) => t.id === typeId)
    if (next) update({ typeId, size: START[typeId] ?? next.sizes[0].key, dimensions: undefined, material: undefined })
  }
  useImperativeHandle(props.ref, () => ({ choose }))

  const [jumped, setJumped] = useState(0)
  if (props.jump && props.jump.seq !== jumped && page) {
    setJumped(props.jump.seq)
    choose(props.jump.typeId)
  }

  if (loadError && !page) return <p className="status bad page-message">{loadError}</p>
  if (!page || !type) return <p className="status idle page-message">Loading…</p>

  const setDimension = (key: string, value: number | undefined) => {
    const dims = { ...request.dimensions }
    if (value === undefined) delete dims[key]
    else dims[key] = value
    update({ dimensions: dims })
  }

  const canBuild = props.connected && props.busy === null && check.current && (evaluation?.valid ?? false)
  const reset = () => update({ typeId: request.typeId, size: START[request.typeId], dimensions: undefined, material: undefined })
  const icon = `part:${type.id}`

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
              {evaluation.isCustom && 'Custom part · '}<strong>{evaluation.designation}</strong>
              <br />
              {evaluation.fileName} · {evaluation.material}
            </>
          }
        />
      )}

      <Group title={type.label}>
        <Field icon={icon} label="Size">
          <select aria-label="Size" value={request.size} onChange={(e) => update({ size: e.target.value, dimensions: undefined })}>
            {type.sizes.map((s) => <option key={s.key} value={s.key}>{s.label}</option>)}
          </select>
        </Field>
        <MaterialField value={request.material} own={type.materials} onChange={(material) => update({ material })} />
        {evaluation && evaluation.cadMaterial && (
          <p className="hint">
            {cad.id === 'solidworks' ? `Built with the SOLIDWORKS material "${evaluation.cadMaterial}".` : `Built with the nearest ${cad.name} material.`}
          </p>
        )}
      </Group>

      <Group title="Dimensions" closed>
        <p className="hint">{type.standard} values, mm. Any change marks the part CUSTOM.</p>
        <table>
          <thead>
            <tr><th>Dimension</th><th>Value</th><th>Standard</th></tr>
          </thead>
          <tbody>
            {evaluation?.dimensions.map((d) => (
              <tr key={d.key}>
                <td>{d.label}</td>
                <td>
                  <NumberBox label={d.label} usual={d.standardValue} value={request.dimensions?.[d.key]} onChange={(v) => setDimension(d.key, v)} />
                </td>
                <td>{d.standardValue}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {evaluation && evaluation.groove.length > 0 && (
          <>
            <p className="hint">Groove, from the standard:</p>
            <table>
              <tbody>
                {evaluation.groove.map((d) => (
                  <tr key={d.key}><th scope="row">{d.label}</th><td>{d.value}</td></tr>
                ))}
              </tbody>
            </table>
          </>
        )}
      </Group>

      <Group title="Properties written to the part" closed>
        <table>
          <tbody>
            {evaluation?.properties.map((p) => (
              <tr key={p.name}><th scope="row">{p.name}</th><td>{p.value}</td></tr>
            ))}
          </tbody>
        </table>
      </Group>

      <BuiltGroup built={built} error={buildError} placeholder="C:\Parts" remembered="outputFolder" page="misc" />

      <MiscBatchPanel type={type} request={request} connected={props.connected} busy={props.busy} batch={props.batch} />
    </>
  )

  return (
    <Workspace panel={panel} panelRef={panelRef}>
      <Ribbon active={props.active}>
        <HardwareButtons types={page.types} pressed={request.typeId} choose={choose} />
        {props.ribbonEnd}
        <CommandButtons panel={panelRef} canBuild={canBuild} building={props.busy === 'build'} canSave={built !== null} canPrint={check.current && sheet !== null} sheet={check.current ? sheet : null} onBuild={() => void build(() => api.buildMisc(request))} onReset={reset} />
      </Ribbon>
      <DrawingView sheet={sheet} />
    </Workspace>
  )
}
