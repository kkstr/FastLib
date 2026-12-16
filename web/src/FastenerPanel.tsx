import { useEffect, useRef, useState } from 'react'
import {
  api,
  type DrawingSheet,
  type Evaluation,
  type FastenerBuildResult,
  type FastenerRequest,
  type FastenerType,
  type SizeOptions,
  type ThreadMode,
} from './api'
import { BatchPanel } from './BatchPanel'
import type { Batch } from './batch'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { CommandButtons } from './CommandButtons'
import { DrawingView } from './DrawingView'
import { Ribbon, RibbonButton, RibbonGroup, RibbonStack } from './Ribbon'
import { SavePanel } from './SavePanel'
import { FeatureTree, Field, Group, PropertyHeader, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

/** The ribbon's picture for a type, by its group. */
const GROUP_ICONS: Record<string, string> = {
  'Hex head': 'TBSTC_BOLT_COMPONENT',
  'Socket head': 'ASSEMBLY_MATE_SCREW',
  'Set screws': 'ASSEMBLIES_FASTENER_STACK',
  Nuts: 'TBSTC_NUT_COMPONENT',
  Washers: 'TBSTC_WASHER_COMPONENT',
  Pins: 'ANNOTATIONS_DOWEL_PIN',
}

/** The common types get a large button; the rest of their group sit beside them as small ones. */
const LARGE = ['iso4017', 'iso4014', 'iso4162', 'iso4762', 'iso10642', 'iso4029', 'iso4032', 'iso4161', 'iso7040',
  'iso7089', 'iso7090', 'iso2338', 'iso8734']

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

/** One tab's screws, nuts, washers or pins. Every list and value comes from the server (core). */
export function FastenerPanel(props: {
  active: boolean
  /** Which of the core's type groups this tab offers, and the type it starts on. */
  groups: string[]
  startType: string
  startSize: string
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
  batch: Batch
}) {
  const start: FastenerRequest = { ...DEFAULTS, typeId: props.startType, size: props.startSize }
  const [types, setTypes] = useState<FastenerType[]>([])
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<FastenerRequest>(start)
  const [options, setOptions] = useState<SizeOptions | null>(null)
  const [evaluation, setEvaluation] = useState<Evaluation | null>(null)
  const [result, setResult] = useState<FastenerBuildResult | null>(null)
  const [buildError, setBuildError] = useState<string | null>(null)
  const [sheet, setSheet] = useState<DrawingSheet | null>(null)
  const panelRef = useRef<HTMLElement>(null)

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

  // Live check: standard, file name, problems, drawing
  useEffect(() => {
    let active = true
    const timer = setTimeout(() => {
      api.evaluate(request).then(
        (e) => {
          if (!active) return
          setEvaluation(e)
          if (!e.valid) return setSheet(null)
          api.fastenerDrawing(request).then(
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
  }, [request])

  const update = (patch: Partial<FastenerRequest>) => {
    setResult(null)
    setBuildError(null)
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

  const reset = () => update({ ...start, grade: undefined, length: undefined, pitch: undefined, material: undefined, dimensions: undefined })

  const panel = (
    <>
      <PropertyHeader
        icon={GROUP_ICONS[type.group]}
        title={type.name}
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
        </Group>
      )}

      <Group title="Fastener">
        <Field icon="FEAT_CYLINDRICAL_FACE" label="Size">
          <select aria-label="Size" value={request.size} onChange={(e) => update({ size: e.target.value, pitch: undefined, length: undefined, dimensions: undefined })}>
            {type.sizes.map((s) => (
              <option key={s} value={s}>{s.startsWith('M') ? s : `⌀${s}`}</option>
            ))}
          </select>
        </Field>
        {type.hasThread && (
          <Field icon="FEATURES_THREAD_WIZARD" label="Pitch (mm)">
            <select
              aria-label="Pitch (mm)"
              value={String(request.pitch ?? options?.pitches.find((p) => p.kind === 'Coarse')?.value ?? '')}
              onChange={(e) => update({ pitch: Number(e.target.value) })}
            >
              {options?.pitches.map((p) => (
                <option key={p.value} value={p.value}>Pitch {p.label}</option>
              ))}
            </select>
          </Field>
        )}
        {type.needsLength && (
          <Field icon="FEAT_DEPTHD" label="Length (mm)" unit="mm">
            <input
              aria-label="Length (mm)"
              type="number"
              step="any"
              list="lengths"
              value={request.length ?? options?.defaultLength ?? ''}
              onChange={(e) => update({ length: e.target.value === '' ? undefined : Number(e.target.value) })}
            />
            <datalist id="lengths">
              {options?.lengths.map((l) => <option key={l} value={l} />)}
            </datalist>
          </Field>
        )}
        <Field icon="NUMERICAL_PARAMETERS" label="Grade">
          <select aria-label="Grade" value={request.grade ?? type.defaultGrade} onChange={(e) => update({ grade: e.target.value })}>
            {type.grades.map((g) => (
              <option key={g} value={g}>Grade {g}{g === type.defaultGrade ? ' (usual)' : ''}</option>
            ))}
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

      {(type.hasThread || optionsFor(type).length > 0) && <Group title="Options">
        {type.hasThread && (
          <Field icon="ANNOTATIONS_COSMETIC_THREAD" label="Thread">
            <select aria-label="Thread" value={request.threadMode} onChange={(e) => update({ threadMode: e.target.value as ThreadMode })}>
              <option value="Modelled">Modelled thread</option>
              <option value="Cosmetic">Cosmetic thread</option>
              <option value="None">No thread</option>
            </select>
          </Field>
        )}
        {optionsFor(type).map(([key, label]) => (
          <label key={key} className="check">
            <input type="checkbox" checked={request[key]} onChange={(e) => update({ [key]: e.target.checked })} />
            {label}
          </label>
        ))}
      </Group>}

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
    <Workspace panel={panel} panelRef={panelRef}>
      <Ribbon active={props.active}>
        {props.groups.map((group) => {
          const offered = types.filter((t) => t.group === group)
          return (
            <RibbonGroup key={group}>
              {offered.filter((t) => LARGE.includes(t.id)).map((t) => (
                <RibbonButton key={t.id} icon={GROUP_ICONS[group]} label={t.shortName} title={t.label} pressed={t.id === request.typeId} onClick={() => changeType(t.id)} />
              ))}
              <RibbonStack
                commands={offered.filter((t) => !LARGE.includes(t.id)).map((t) => ({
                  key: t.id, icon: GROUP_ICONS[group], label: t.shortName, title: t.label, pressed: t.id === request.typeId, onClick: () => changeType(t.id),
                }))}
              />
            </RibbonGroup>
          )
        })}
        <CommandButtons panel={panelRef} canBuild={canBuild} building={props.busy === 'build'} canSave={result !== null} onBuild={() => void build()} onReset={reset} />
      </Ribbon>
      <DrawingView sheet={evaluation?.valid ? sheet : null} />
      {result && <FeatureTree name={result.document} features={result.featureTree} />}
    </Workspace>
  )
}
