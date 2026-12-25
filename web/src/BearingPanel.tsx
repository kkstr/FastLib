import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import {
  api,
  type BearingBuildResult,
  type BearingPage,
  type BearingRequest,
  type SupplierId,
} from './api'
import type { Batch } from './batch'
import { BearingBatchPanel } from './BearingBatchPanel'
import { useBuild } from './built'
import { BuiltGroup } from './BuiltGroup'
import type { Busy } from './busy'
import { useCad } from './cad'
import { CommandButtons } from './CommandButtons'
import { DrawingView } from './DrawingView'
import { MaterialField } from './MaterialField'
import { useLiveCheck } from './liveCheck'
import { Ribbon, RibbonButton, RibbonGroup, RibbonStack } from './Ribbon'
import { CheckProblem, DesignChecker, Field, Group, Workspace } from './Workspace'
import { message } from './message'

const defaults = (supplier: SupplierId): BearingRequest => ({
  supplier,
  typeId: 'deep-groove',
  series: '62',
  boreCode: 4,
  closure: 'open',
  internals: true,
  seals: true,
})

/** One supplier's bearings. Sizes and designations all come from the program. */
export function BearingPanel(props: {
  supplier: SupplierId
  active: boolean
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
  batch: Batch
  /** Buttons to put before this page's own on the ribbon. */
  ribbonStart?: ReactNode
}) {
  const { supplier } = props
  const [page, setPage] = useState<BearingPage | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<BearingRequest>(() => defaults(supplier))
  const panelRef = useRef<HTMLElement>(null)
  const cad = useCad()
  const { built, error: buildError, clear, build } = useBuild<BearingBuildResult>(props.setBusy)

  useEffect(() => {
    api.bearingPage(supplier).then(setPage, (e: unknown) => setLoadError(message(e)))
  }, [supplier])

  // What is asked of the program: a CAD system that can't build the balls or rollers isn't asked for them
  const wanted = useMemo(
    () => ({ ...request, internals: request.internals === true && cad.bearingInternals }),
    [request, cad.bearingInternals],
  )
  const check = useLiveCheck(wanted, api.checkBearing)
  const { evaluation } = check
  const sheet = evaluation?.valid ? check.sheet : null

  const update = (patch: Partial<BearingRequest>) => {
    clear()
    setRequest((r) => ({ ...r, ...patch }))
  }

  const type = page?.types.find((t) => t.id === request.typeId)
  const series = type?.series.find((s) => s.key === request.series)

  if (loadError && !page) return <p className="status bad page-message">{loadError}</p>
  if (!page || !type || !series) return <p className="status idle page-message">Loading…</p>

  /** A new type or series: keep the bore and the seals when the new choice has them. */
  const choose = (typeId: string, seriesKey?: string) => {
    const nextType = page.types.find((t) => t.id === typeId)!
    const next = nextType.series.find((s) => s.key === seriesKey) ?? nextType.series[0]
    update({
      typeId,
      series: next.key,
      boreCode: next.sizes.some((s) => s.boreCode === request.boreCode) ? request.boreCode : next.sizes[0].boreCode,
      closure: nextType.closures.some((c) => c.id === request.closure) ? request.closure : 'open',
    })
  }

  const canBuild = props.connected && props.busy === null && check.current && (evaluation?.valid ?? false)

  const reset = () => update({ ...defaults(supplier), material: undefined })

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
              <strong>{page.name} {evaluation.designation}</strong>
              <br />
              {evaluation.fileName} · {evaluation.material}
            </>
          }
        />
      )}

      <Group title="Bearing">
        <Field icon="CW_BEARING_CONNECTION" label="Series">
          <select aria-label="Series" value={request.series} onChange={(e) => choose(request.typeId, e.target.value)}>
            {type.series.map((s) => <option key={s.key} value={s.key}>{s.label}</option>)}
          </select>
        </Field>
        <Field icon="FEAT_CYLINDRICAL_FACE" label="Size">
          <select aria-label="Size" value={request.boreCode} onChange={(e) => update({ boreCode: Number(e.target.value) })}>
            {series.sizes.map((s) => <option key={s.boreCode} value={s.boreCode}>{s.label}</option>)}
          </select>
        </Field>
        <MaterialField value={request.material} usual={evaluation?.material ?? undefined} onChange={(material) => update({ material })} />
      </Group>

      <Group title="Build options">
        <label className="check">
          <input type="checkbox" checked={wanted.internals} disabled={!cad.bearingInternals} onChange={(e) => update({ internals: e.target.checked })} />
          Internal geometry (balls or rollers, cage)
        </label>
        <label className="check">
          <input type="checkbox" checked={request.seals === true} onChange={(e) => update({ seals: e.target.checked })} />
          Shaped seals and shields
        </label>
        <p className="hint">
          {wanted.internals || request.seals
            ? `ISO gives only the outside sizes: the inside is representative, not ${page.name}’s design.`
            : 'Neither ticked: the plain envelope, one solid ring.'}
          {cad.bearingInternals ? '' : ` Internal geometry can’t be built in ${cad.name} yet.`}
        </p>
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

      <BuiltGroup built={built} error={buildError} placeholder="C:\Bearings" remembered="bearingFolder" page="bearings" />

      <BearingBatchPanel type={type} request={wanted} connected={props.connected} busy={props.busy} batch={props.batch} />
    </>
  )

  return (
    <Workspace panel={panel} panelRef={panelRef}>
      <Ribbon active={props.active}>
        {props.ribbonStart}
        <RibbonGroup label="Bearing">
          {page.types.map((t) => (
            <RibbonButton key={t.id} icon={`part:${t.id}`} label={t.shortName} title={t.label} pressed={t.id === request.typeId} onClick={() => choose(t.id)} />
          ))}
        </RibbonGroup>
        {type.closures.length > 1 && (
          <RibbonGroup label="Seals">
            <RibbonStack
              commands={type.closures.map((c) => ({
                key: c.id, icon: `part:${c.id}`, label: c.label, pressed: c.id === request.closure, onClick: () => update({ closure: c.id }),
              }))}
            />
          </RibbonGroup>
        )}
        <CommandButtons panel={panelRef} canBuild={canBuild} building={props.busy === 'build'} canSave={built !== null} canPrint={check.current && sheet !== null} sheet={check.current ? sheet : null} onBuild={() => void build(() => api.buildBearing(wanted))} onReset={reset} />
      </Ribbon>
      <DrawingView sheet={sheet} />
    </Workspace>
  )
}

