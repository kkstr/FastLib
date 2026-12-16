import { useEffect, useState } from 'react'
import {
  api,
  type Evaluation,
  type FastenerBuildResult,
  type FastenerRequest,
  type FastenerType,
  type PreviewMesh,
  type SizeOptions,
  type ThreadMode,
} from './api'
import { BatchPanel } from './BatchPanel'
import type { Batch } from './batch'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { SavePanel } from './SavePanel'
import { Viewer } from './Viewer'
import { FeatureTree, Group, PropertyHeader, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))


const OPTIONS = [
  ['tip', 'tipChamfer', 'Tip chamfer'],
  ['head', 'headChamfer', 'Head chamfer'],
  ['headFinish', 'headChamfer', 'Socket chamfer and head round'],
  ['nutChamfer', 'nutChamfer', 'Face chamfers'],
  ['countersink', 'nutCountersink', 'Bore countersinks'],
  ['washerFace', 'washerFace', 'Washer face'],
] as const

/** The checkboxes a type offers (the server says which), plus left-hand thread. */
const optionsFor = (type: FastenerType) => [
  ...OPTIONS.filter(([flag]) => type.optionFlags.includes(flag)).map(([, key, label]) => [key, label] as const),
  ...(type.hasThread ? [['leftHand', 'Left-hand thread'] as const] : []),
]

/** Screws, bolts, nuts and washers. Every list and value comes from the server (core). */
const DEFAULTS: FastenerRequest = {
  typeId: 'iso4017',
  size: 'M10',
  threadMode: 'Modelled',
  leftHand: false,
  tipChamfer: true,
  headChamfer: true,
  nutChamfer: true,
  nutCountersink: true,
  washerFace: false,
}

export function FastenerPanel(props: { connected: boolean; busy: Busy; setBusy: (b: Busy) => void; batch: Batch }) {
  const [types, setTypes] = useState<FastenerType[]>([])
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<FastenerRequest>(DEFAULTS)
  const [options, setOptions] = useState<SizeOptions | null>(null)
  const [evaluation, setEvaluation] = useState<Evaluation | null>(null)
  const [result, setResult] = useState<FastenerBuildResult | null>(null)
  const [buildError, setBuildError] = useState<string | null>(null)
  const [preview, setPreview] = useState<PreviewMesh | null>(null)
  const [exact, setExact] = useState<PreviewMesh | null>(null)
  const [exactError, setExactError] = useState<string | null>(null)

  const type = types.find((t) => t.id === request.typeId)

  useEffect(() => {
    api.fastenerTypes().then(setTypes, (e: unknown) => setLoadError(message(e)))
  }, [])

  // Pitches and lengths for the chosen type and size
  useEffect(() => {
    let active = true
    api.sizeOptions(request.typeId, request.size).then(
      (o) => {
        if (active) setOptions(o)
      },
      () => {
        if (active) setOptions(null)
      },
    )
    return () => {
      active = false
    }
  }, [request.typeId, request.size])

  // Live check: standard, file name, problems
  useEffect(() => {
    let active = true
    const timer = setTimeout(() => {
      api.evaluate(request).then(
        (e) => {
          if (!active) return
          setEvaluation(e)
          if (e.valid)
            api.preview(request).then(
              (m) => {
                if (active) setPreview(m)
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
  }, [request])

  const update = (patch: Partial<FastenerRequest>) => {
    setResult(null)
    setBuildError(null)
    setExact(null)
    setExactError(null)
    setRequest((r) => ({ ...r, ...patch }))
  }

  const changeType = (typeId: string) => {
    const next = types.find((t) => t.id === typeId)
    // Pins are sized "10", screws "M10": keep the same diameter when switching between them.
    const other = request.size.startsWith('M') ? request.size.slice(1) : `M${request.size}`
    const size = !next || next.sizes.includes(request.size) ? request.size : next.sizes.includes(other) ? other : next.sizes[0]
    update({ typeId, size, grade: undefined, length: undefined, pitch: undefined, dimensions: undefined })
  }

  const setDimension = (key: string, text: string) => {
    const dims = { ...request.dimensions }
    const v = Number(text)
    if (text.trim() === '' || !Number.isFinite(v) || v <= 0) delete dims[key]
    else dims[key] = v
    update({ dimensions: dims })
  }

  const build = async () => {
    props.setBusy('build')
    setResult(null)
    setBuildError(null)
    setExact(null)
    setExactError(null)
    try {
      setResult(await api.buildFastener(request))
    } catch (e) {
      setBuildError(message(e))
    } finally {
      props.setBusy(null)
    }
  }

  if (loadError && types.length === 0) return <p className="status bad page-message">{loadError}</p>
  if (!type) return <p className="status idle page-message">Loading…</p>

  const allPass = result ? result.checks.length > 0 && result.checks.every((c) => c.pass) : false
  const canBuild = props.connected && props.busy === null && (evaluation?.valid ?? false)

  const showExact = async (documentTitle: string) => {
    setExactError(null)
    try {
      setExact(await api.exactMesh(documentTitle))
    } catch (e) {
      setExactError(message(e))
    }
  }

  const panel = (
    <>
      <PropertyHeader
        title={type.name}
        okTitle="Build in SOLIDWORKS"
        okDisabled={!canBuild}
        onOk={() => void build()}
        onReset={() => update({ ...DEFAULTS, grade: undefined, length: undefined, pitch: undefined, material: undefined, dimensions: undefined })}
      />

      {evaluation && (
        <div className="summary">
          {evaluation.valid ? (
            <p className={`status ${evaluation.isCustom ? 'idle' : 'ok'}`}>
              {evaluation.isCustom ? `Custom (based on ${evaluation.standard})` : evaluation.standard}
              {' · '}<strong>{evaluation.fileName}</strong>
              <br />
              <span className="hint">{evaluation.description} · {evaluation.material}</span>
            </p>
          ) : (
            <div className="status bad" role="alert">
              {evaluation.problems.map((p) => <div key={p}>{p}</div>)}
              {evaluation.suggestion && (
                <button type="button" onClick={() => changeType(evaluation.suggestion!.typeId)}>
                  {evaluation.suggestion.message}
                </button>
              )}
            </div>
          )}
        </div>
      )}

      <Group title="Fastener">
        <label className="field">
          Type
          <select value={request.typeId} onChange={(e) => changeType(e.target.value)}>
            {types.map((t) => (
              <option key={t.id} value={t.id}>{t.label}</option>
            ))}
          </select>
        </label>
        <label className="field">
          Size
          <select value={request.size} onChange={(e) => update({ size: e.target.value, pitch: undefined, length: undefined, dimensions: undefined })}>
            {type.sizes.map((s) => (
              <option key={s}>{s}</option>
            ))}
          </select>
        </label>
        {type.hasThread && (
          <label className="field">
            Pitch (mm)
            <select
              value={String(request.pitch ?? options?.pitches.find((p) => p.kind === 'Coarse')?.value ?? '')}
              onChange={(e) => update({ pitch: Number(e.target.value) })}
            >
              {options?.pitches.map((p) => (
                <option key={p.value} value={p.value}>{p.label}</option>
              ))}
            </select>
          </label>
        )}
        {type.needsLength && (
          <label className="field">
            Length (mm)
            <input
              type="number"
              step="any"
              list="lengths"
              value={request.length ?? options?.defaultLength ?? ''}
              onChange={(e) => update({ length: e.target.value === '' ? undefined : Number(e.target.value) })}
            />
            <datalist id="lengths">
              {options?.lengths.map((l) => <option key={l} value={l} />)}
            </datalist>
          </label>
        )}
        <label className="field">
          Grade
          <select value={request.grade ?? type.defaultGrade} onChange={(e) => update({ grade: e.target.value })}>
            {type.grades.map((g) => (
              <option key={g} value={g}>{g}{g === type.defaultGrade ? ' (usual)' : ''}</option>
            ))}
          </select>
        </label>
        <label className="field">
          Material
          <input
            type="text"
            placeholder={evaluation?.material ?? ''}
            value={request.material ?? ''}
            onChange={(e) => update({ material: e.target.value || undefined })}
          />
        </label>
      </Group>

      <Group title="Options">
        {type.hasThread && (
          <label className="field">
            Thread
            <select value={request.threadMode} onChange={(e) => update({ threadMode: e.target.value as ThreadMode })}>
              <option value="Modelled">Modelled (real geometry)</option>
              <option value="Cosmetic">Cosmetic (light)</option>
              <option value="None">None</option>
            </select>
          </label>
        )}
        {optionsFor(type).map(([key, label]) => (
          <label key={key} className="check">
            <input type="checkbox" checked={request[key]} onChange={(e) => update({ [key]: e.target.checked })} />
            {label}
          </label>
        ))}
      </Group>

      <Group title="Dimensions" closed>
        <p className="hint">Any change marks the part CUSTOM.</p>
        <table>
          <thead>
            <tr><th>Dimension</th><th>Value</th><th>Standard</th></tr>
          </thead>
          <tbody>
            {evaluation?.dimensions.map((d) => (
              <tr key={d.key} className={d.applies ? '' : 'muted'}>
                <td>{d.label}</td>
                <td>
                  <input
                    type="number"
                    step="any"
                    disabled={!d.applies}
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

      <button type="button" className="primary build" onClick={() => void build()} disabled={!canBuild}>
        {props.busy === 'build' ? 'Building…' : 'Build in SOLIDWORKS'}
      </button>
      <p className="hint">Builds a new part and leaves it open, unsaved.</p>
      {buildError && <p className="status bad" role="alert">{buildError}</p>}

      {result && (
        <Group title="Result">
          <p className={`status ${allPass ? 'ok' : 'bad'}`}>
            Built <strong>{result.document}</strong> ({result.fileName}):{' '}
            {allPass ? 'geometry matches the core.' : 'geometry check FAILED, see below.'}
          </p>
          {result.warnings.map((w) => <p key={w} className="status idle">{w}</p>)}
          <SavePanel
            key={result.document}
            label="Save to folder"
            placeholder="C:\Fasteners"
            remembered="outputFolder"
            fileName={result.fileName}
            save={(folder, overwrite) => api.save(result.document, folder, result.fileName, overwrite)}
          />
          <CheckTable checks={result.checks} />
        </Group>
      )}

      <BatchPanel type={type} request={request} connected={props.connected} busy={props.busy} batch={props.batch} />
    </>
  )

  return (
    <Workspace panel={panel}>
      <Viewer mesh={exact ?? (evaluation?.valid ? preview : null)} />
      {result && <FeatureTree name={result.document} features={result.featureTree} />}
      <div className="graphics-note">
        {exact
          ? `Exact shape from SOLIDWORKS (${result?.document ?? ''})`
          : preview?.approximate
            ? 'Instant preview: cuts (chamfers, sockets) and thread not shown'
            : 'Instant preview'}
        {result && !exact && (
          <button type="button" onClick={() => void showExact(result.document)}>Show exact shape</button>
        )}
        {exactError && <span className="bad-text"> {exactError}</span>}
      </div>
    </Workspace>
  )
}
