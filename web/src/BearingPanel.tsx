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
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { useCad } from './cad'
import { CommandButtons } from './CommandButtons'
import { DrawingView } from './DrawingView'
import { useForCad } from './forCad'
import { useLiveCheck } from './liveCheck'
import { Ribbon, RibbonButton, RibbonGroup, RibbonStack } from './Ribbon'
import { SavePanel } from './SavePanel'
import { DesignChecker, Field, Group, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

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
  const [result, setResult] = useForCad<BearingBuildResult>()
  const [buildError, setBuildError] = useForCad<string>()

  useEffect(() => {
    api.bearingPage(supplier).then(setPage, (e: unknown) => setLoadError(message(e)))
  }, [supplier])

  // What is asked of the program: a CAD system that can't build the balls or rollers isn't asked for them
  const wanted = useMemo(
    () => ({ ...request, internals: request.internals === true && cad.bearingInternals }),
    [request, cad.bearingInternals],
  )
  const checked = useLiveCheck(wanted, api.checkBearing, setLoadError)
  const evaluation = checked?.evaluation ?? null
  const sheet = checked?.sheet ?? null

  const update = (patch: Partial<BearingRequest>) => {
    setResult(null)
    setBuildError(null)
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

  const build = async () => {
    props.setBusy('build')
    setResult(null)
    setBuildError(null)
    try {
      setResult(await api.buildBearing(wanted))
    } catch (e) {
      setBuildError(message(e))
    } finally {
      props.setBusy(null)
    }
  }

  const allPass = result ? result.checks.length > 0 && result.checks.every((c) => c.pass) : false
  const canBuild = props.connected && props.busy === null && (evaluation?.valid ?? false)

  const reset = () => update({ ...defaults(supplier), material: undefined })

  const panel = (
    <>
      {evaluation && (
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
        <Field icon="CW_MATERIAL_SELECTED_ITEMS" label="Material">
          <input
            aria-label="Material"
            type="text"
            placeholder={evaluation?.material ?? ''}
            value={request.material ?? ''}
            onChange={(e) => update({ material: e.target.value || undefined })}
          />
        </Field>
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
            placeholder="C:\Bearings"
            remembered="bearingFolder"
            fileName={result.fileName}
            save={(folder, overwrite) => api.save(result.document, folder, result.fileName, overwrite, true)}
          />
          <CheckTable checks={result.checks} />
        </Group>
      )}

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
        <CommandButtons panel={panelRef} canBuild={canBuild} building={props.busy === 'build'} canSave={result !== null} canPrint={evaluation?.valid === true && sheet !== null} onBuild={() => void build()} onReset={reset} />
      </Ribbon>
      <DrawingView sheet={evaluation?.valid ? sheet : null} />
    </Workspace>
  )
}

