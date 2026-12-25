import { useEffect, useImperativeHandle, useMemo, useRef, useState, type ReactNode, type Ref } from 'react'
import {
  api,
  type FastenerBuildResult,
  type FastenerRequest,
  type FastenerType,
  type Jump,
  type SizeOptions,
  type ThreadMode,
} from './api'
import { BatchPanel } from './BatchPanel'
import type { Batch } from './batch'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { CommandButtons } from './CommandButtons'
import { DrawingView } from './DrawingView'
import { MaterialField } from './MaterialField'
import { useForCad } from './forCad'
import { buttonTypes } from './hardened'
import { useLiveCheck } from './liveCheck'
import { useCad } from './cad'
import { Ribbon, RibbonButton, RibbonGroup, RibbonStack } from './Ribbon'
import { SavePanel } from './SavePanel'
import type { TypeChooser } from './typeChooser'
import { DesignChecker, Field, Group, Workspace } from './Workspace'
import { message } from './message'

/** The ribbon's picture for a type, by its group. */
/** The common types get a large button; the rest of their group sit beside them as small ones. */
const LARGE = ['iso4017', 'iso4014', 'iso4162', 'iso4762', 'iso10642', 'iso4029', 'iso4032', 'iso4161', 'iso7040',
  'iso7089', 'iso7090', 'iso2338']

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

/** One page's screws, nuts, washers or pins. Every list and value comes from the server (core). */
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
  ref?: Ref<TypeChooser>
  /** Buttons for the ribbon before this page's types. */
  ribbonStart?: ReactNode
  /** A part the search chose: opened with its size and length once the types are known. */
  jump?: Jump
}) {
  const cad = useCad()
  const start: FastenerRequest = { ...DEFAULTS, typeId: props.startType, size: props.startSize }
  const [types, setTypes] = useState<FastenerType[]>([])
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<FastenerRequest>(start)
  const [options, setOptions] = useState<SizeOptions | null>(null)
  const [result, setResult] = useForCad<FastenerBuildResult>()
  const [buildError, setBuildError] = useForCad<string>()
  const panelRef = useRef<HTMLElement>(null)

  const type = types.find((t) => t.id === request.typeId)
  // The plain type this one is chosen under, and its hardened version, where there is such a pair
  const plain = types.find((t) => t.id === request.typeId && t.hardenedId) ?? types.find((t) => t.hardenedId === request.typeId)
  const hardened = types.find((t) => t.id === plain?.hardenedId)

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

  // What is asked for: a CAD system without modelled threads gets cosmetic ones. The choice itself is kept
  // for when the other system is back.
  const wanted = useMemo<FastenerRequest>(
    () => (cad.modelledThreads || request.threadMode !== 'Modelled' ? request : { ...request, threadMode: 'Cosmetic' }),
    [request, cad.modelledThreads],
  )

  // Live check: standard, file name, problems, drawing
  const checked = useLiveCheck(wanted, api.checkFastener, setLoadError)
  const evaluation = checked?.evaluation ?? null
  const sheet = checked?.sheet ?? null

  const update = (patch: Partial<FastenerRequest>) => {
    setResult(null)
    setBuildError(null)
    setRequest((r) => ({ ...r, ...patch }))
  }

  // A search result opens its part: the type, then the size, length and pitch it was written with
  const [jumped, setJumped] = useState(0)
  const jump = props.jump
  if (jump && jump.seq !== jumped && types.length > 0) {
    setJumped(jump.seq)
    const target = types.find((t) => t.id === jump.typeId)
    if (target) {
      const size = jump.size && target.sizes.includes(jump.size) ? jump.size : target.sizes.includes(request.size) ? request.size : target.sizes[0]
      setResult(null)
      setBuildError(null)
      setRequest((r) => ({ ...r, typeId: target.id, size, length: jump.length ?? undefined, pitch: jump.pitch ?? undefined, grade: undefined, material: undefined, dimensions: undefined }))
    }
  }

  const changeType = (typeId: string) => {
    // Its button, pressed again, leaves a hardened part hardened
    if (typeId === plain?.id && request.typeId === hardened?.id) return
    const next = types.find((t) => t.id === typeId)
    // Pins are sized "10", screws "M10": keep the same diameter when switching between them.
    const other = request.size.startsWith('M') ? request.size.slice(1) : `M${request.size}`
    const size = !next || next.sizes.includes(request.size) ? request.size : next.sizes.includes(other) ? other : next.sizes[0]
    update({ typeId, size, grade: undefined, length: undefined, pitch: undefined, dimensions: undefined })
  }
  useImperativeHandle(props.ref, () => ({ choose: changeType }))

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
      setResult(await api.buildFastener(wanted))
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
      {evaluation && (
        <DesignChecker
          problems={evaluation.problems}
          deviations={evaluation.deviations}
          standard={evaluation.standard}
          details={
            <>
              {evaluation.isCustom && 'Custom part · '}<strong>{evaluation.fileName}</strong>
              <br />
              {evaluation.description} · {evaluation.material}
            </>
          }
          action={evaluation.suggestion && (
            <button type="button" onClick={() => changeType(evaluation.suggestion!.typeId)}>
              {evaluation.suggestion.message}
            </button>
          )}
        />
      )}

      <Group title="Fastener">
        {plain && hardened && (
          <>
            <label className="check">
              <input
                type="checkbox"
                checked={request.typeId === hardened.id}
                disabled={request.typeId === plain.id && !hardened.sizes.includes(request.size)}
                // Size, length and dimensions stay: the grades and material are the other standard's
                onChange={(e) => update({ typeId: e.target.checked ? hardened.id : plain.id, grade: undefined, material: undefined })}
              />
              Hardened ({hardened.coarseStandard})
            </label>
            {!hardened.sizes.includes(request.size) && <p className="hint">{hardened.coarseStandard} stops at ⌀{hardened.sizes[hardened.sizes.length - 1]}.</p>}
          </>
        )}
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
        <MaterialField value={request.material} usual={evaluation?.material ?? undefined} onChange={(material) => update({ material })} />
      </Group>

      {(type.hasThread || optionsFor(type).length > 0) && <Group title="Options">
        {type.hasThread && (
          <Field icon="ANNOTATIONS_COSMETIC_THREAD" label="Thread">
            <select aria-label="Thread" value={wanted.threadMode} onChange={(e) => update({ threadMode: e.target.value as ThreadMode })}>
              {cad.modelledThreads && <option value="Modelled">Modelled thread</option>}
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
            page={type.page}
            fileName={result.fileName}
            save={(folder, overwrite, title) => api.save(title ?? result.document, folder, result.fileName, overwrite)}
          />
          <CheckTable checks={result.checks} />
        </Group>
      )}

      <BatchPanel type={type} request={wanted} connected={props.connected} busy={props.busy} batch={props.batch} />
    </>
  )

  return (
    <Workspace panel={panel} panelRef={panelRef}>
      <Ribbon active={props.active}>
        {props.ribbonStart}
        {props.groups.map((group) => {
          const offered = buttonTypes(types).filter((t) => t.group === group)
          const pressed = (t: FastenerType) => t.id === request.typeId || t.hardenedId === request.typeId
          // A hardened part shows its own picture on its plain type's button
          const picture = (t: FastenerType) => `part:${t.hardenedId === request.typeId ? request.typeId : t.id}`
          return (
            <RibbonGroup key={group} label={group}>
              {offered.filter((t) => LARGE.includes(t.id)).map((t) => (
                <RibbonButton key={t.id} icon={picture(t)} label={t.shortName} title={t.label} pressed={pressed(t)} onClick={() => changeType(t.id)} />
              ))}
              <RibbonStack
                commands={offered.filter((t) => !LARGE.includes(t.id)).map((t) => ({
                  key: t.id, icon: picture(t), label: t.shortName, title: t.label, pressed: pressed(t), onClick: () => changeType(t.id),
                }))}
              />
            </RibbonGroup>
          )
        })}
        <CommandButtons panel={panelRef} canBuild={canBuild} building={props.busy === 'build'} canSave={result !== null} canPrint={evaluation?.valid === true && sheet !== null} sheet={evaluation?.valid ? sheet : null} onBuild={() => void build()} onReset={reset} />
      </Ribbon>
      <DrawingView sheet={evaluation?.valid ? sheet : null} />
    </Workspace>
  )
}
