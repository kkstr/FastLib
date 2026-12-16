import { useEffect, useRef, useState } from 'react'
import {
  api,
  type BearingBuildResult,
  type BearingDataState,
  type BearingEvaluation,
  type BearingPage,
  type BearingRequest,
  type DrawingSheet,
  type SupplierId,
} from './api'
import type { Batch } from './batch'
import { BearingBatchPanel } from './BearingBatchPanel'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { CommandButtons } from './CommandButtons'
import { DrawingView } from './DrawingView'
import { Ribbon, RibbonButton, RibbonGroup, RibbonStack } from './Ribbon'
import { SavePanel } from './SavePanel'
import { FeatureTree, Field, Group, PropertyHeader, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

const defaults = (supplier: SupplierId): BearingRequest => ({
  supplier,
  typeId: 'deep-groove',
  series: '62',
  boreCode: 4,
  closure: 'open',
})

/** One supplier's bearings. Sizes, designations and catalogue figures all come from the program. */
export function BearingPanel(props: {
  supplier: SupplierId
  active: boolean
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
  batch: Batch
}) {
  const { supplier } = props
  const [page, setPage] = useState<BearingPage | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<BearingRequest>(() => defaults(supplier))
  const [evaluation, setEvaluation] = useState<BearingEvaluation | null>(null)
  const [sheet, setSheet] = useState<DrawingSheet | null>(null)
  const panelRef = useRef<HTMLElement>(null)
  const [result, setResult] = useState<BearingBuildResult | null>(null)
  const [buildError, setBuildError] = useState<string | null>(null)
  const [dataError, setDataError] = useState<string | null>(null)
  // Bumped to read the catalogue file again after it has been edited.
  const [reload, setReload] = useState(0)

  useEffect(() => {
    api.bearingPage(supplier).then(setPage, (e: unknown) => setLoadError(message(e)))
  }, [supplier, reload])

  useEffect(() => {
    let active = true
    const timer = setTimeout(() => {
      api.evaluateBearing(request).then(
        (e) => {
          if (!active) return
          setEvaluation(e)
          if (!e.valid) return setSheet(null)
          api.bearingDrawing(request).then(
            (d) => {
              if (active) setSheet(d)
            },
            () => {},
          )
        },
        (e: unknown) => {
          if (active) setLoadError(message(e))
        },
      )
    }, 120)
    return () => {
      active = false
      clearTimeout(timer)
    }
  }, [request, reload])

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
      dimensions: undefined,
    })
  }

  const setDimension = (key: string, text: string) => {
    const dims = { ...request.dimensions }
    const v = Number(text)
    if (text.trim() === '' || !Number.isFinite(v) || v < 0) delete dims[key]
    else dims[key] = v
    update({ dimensions: dims })
  }

  const build = async () => {
    props.setBusy('build')
    setResult(null)
    setBuildError(null)
    try {
      setResult(await api.buildBearing(request))
    } catch (e) {
      setBuildError(message(e))
    } finally {
      props.setBusy(null)
    }
  }

  const createDataFile = async () => {
    setDataError(null)
    try {
      const data = await api.createBearingDataFile(supplier)
      setPage({ ...page, data })
    } catch (e) {
      setDataError(message(e))
    }
  }

  const allPass = result ? result.checks.length > 0 && result.checks.every((c) => c.pass) : false
  const canBuild = props.connected && props.busy === null && (evaluation?.valid ?? false)

  const reset = () => update({ ...defaults(supplier), dimensions: undefined, material: undefined })

  const panel = (
    <>
      <PropertyHeader
        icon="CW_BEARING_CONNECTION"
        title={`${page.name} Bearing`}
        okTitle="Build in SOLIDWORKS"
        okDisabled={!canBuild}
        onOk={() => void build()}
        onReset={reset}
      />

      {evaluation && (
        <Group title="Message">
          {evaluation.valid ? (
            <p className={`status ${evaluation.isCustom ? 'idle' : 'ok'}`}>
              {evaluation.isCustom ? `Custom (based on ${evaluation.standard})` : evaluation.standard}
              {' · '}<strong>{page.name} {evaluation.designation}</strong>
              <br />
              <span className="hint">{evaluation.fileName} · {evaluation.material}</span>
            </p>
          ) : (
            <div className="status bad" role="alert">
              {evaluation.problems.map((p) => <div key={p}>{p}</div>)}
            </div>
          )}
        </Group>
      )}

      <Group title="Bearing">
        <Field icon="CW_BEARING_CONNECTION" label="Series">
          <select aria-label="Series" value={request.series} onChange={(e) => choose(request.typeId, e.target.value)}>
            {type.series.map((s) => <option key={s.key} value={s.key}>{s.label}</option>)}
          </select>
        </Field>
        <Field icon="FEAT_CYLINDRICAL_FACE" label="Size">
          <select aria-label="Size" value={request.boreCode} onChange={(e) => update({ boreCode: Number(e.target.value), dimensions: undefined })}>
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

      <Group title={`${page.name} catalogue data`}>
        <CatalogueData name={page.name} data={page.data} evaluation={evaluation} />
        {!page.data.exists && (
          <button type="button" onClick={() => void createDataFile()}>Create the blank {page.name} file</button>
        )}
        <button type="button" onClick={() => setReload((n) => n + 1)}>Read the file again</button>
        <p className="hint data-path">{page.data.path}</p>
        {dataError && <p className="status bad" role="alert">{dataError}</p>}
      </Group>

      <Group title="Dimensions" closed>
        <p className="hint">ISO boundary dimensions, mm. Any change marks the part CUSTOM.</p>
        <table>
          <thead>
            <tr><th>Dimension</th><th>Value</th><th>Standard</th></tr>
          </thead>
          <tbody>
            {evaluation?.dimensions.map((d) => (
              <tr key={d.key}>
                <td>{d.label}</td>
                <td>
                  <input
                    type="number"
                    step="any"
                    placeholder={String(d.standardValue)}
                    value={request.dimensions?.[d.key] ?? ''}
                    onChange={(e) => setDimension(d.key, e.target.value)}
                  />
                </td>
                <td>{d.standardValue}</td>
              </tr>
            ))}
          </tbody>
        </table>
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

      <BearingBatchPanel type={type} request={request} connected={props.connected} busy={props.busy} batch={props.batch} />
    </>
  )

  return (
    <Workspace panel={panel} panelRef={panelRef}>
      <Ribbon active={props.active}>
        <RibbonGroup>
          {page.types.map((t) => (
            <RibbonButton key={t.id} icon="CW_BEARING_CONNECTION" label={t.shortName} title={t.label} pressed={t.id === request.typeId} onClick={() => choose(t.id)} />
          ))}
        </RibbonGroup>
        {type.closures.length > 1 && (
          <RibbonGroup>
            <RibbonStack
              commands={type.closures.map((c) => ({
                key: c.id, icon: 'ASSEMBLY_MATE_CONCENTRIC', label: c.label, pressed: c.id === request.closure, onClick: () => update({ closure: c.id }),
              }))}
            />
          </RibbonGroup>
        )}
        <CommandButtons panel={panelRef} canBuild={canBuild} building={props.busy === 'build'} canSave={result !== null} onBuild={() => void build()} onReset={reset} />
      </Ribbon>
      <DrawingView sheet={evaluation?.valid ? sheet : null} />
      {result && <FeatureTree name={result.document} features={result.featureTree} />}
    </Workspace>
  )
}

/** The figures the owner's file holds for the chosen designation. */
function CatalogueData(props: { name: string; data: BearingDataState; evaluation: BearingEvaluation | null }) {
  const { name, data, evaluation } = props
  const rating = evaluation?.rating
  const rows: [string, string | number | null | undefined][] = [
    ['Order code', rating?.orderCode],
    ['Dynamic load C (kN)', rating?.dynamicKn],
    ['Static load C0 (kN)', rating?.staticKn],
    ['Reference speed (r/min)', rating?.referenceRpm],
    ['Limiting speed (r/min)', rating?.limitingRpm],
    ['Mass (kg)', rating?.massKg],
  ]

  return (
    <>
      {rating ? (
        <table>
          <tbody>
            {rows.map(([label, value]) => (
              <tr key={label}><th scope="row">{label}</th><td>{value ?? '—'}</td></tr>
            ))}
          </tbody>
        </table>
      ) : (
        <p className="hint">
          {!data.exists
            ? `No ${name} figures yet. Create the blank file, fill in what you use from the ${name} catalogue (Excel is fine), save it, then read it again.`
            : evaluation?.isCustom
              ? 'Catalogue figures are not used for custom dimensions.'
              : `No figures for ${evaluation?.designation ?? 'this bearing'} in the file yet (${data.listed} designations filled in).`}
        </p>
      )}
      {data.problems.map((p) => <p key={p} className="status bad">{p}</p>)}
    </>
  )
}
