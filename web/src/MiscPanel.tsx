import { useEffect, useRef, useState } from 'react'
import { api, type BearingBuildResult, type MiscPage, type MiscRequest } from './api'
import type { Batch } from './batch'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { CommandButtons } from './CommandButtons'
import { DrawingView } from './DrawingView'
import { useForCad } from './forCad'
import { useLiveCheck } from './liveCheck'
import { useCad } from './cad'
import { MiscBatchPanel } from './MiscBatchPanel'
import { Ribbon, RibbonButton, RibbonGroup } from './Ribbon'
import { SavePanel } from './SavePanel'
import { DesignChecker, FeatureTree, Field, Group, PropertyHeader, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

// SOLIDWORKS commands that look most like each part
const ICONS: Record<string, string> = {
  din471: 'FEATURES_CIRCULAR_PATTERN',
  din472: 'FEATURES_HOLE_WIZARD',
  iso3601: 'FEATURES_REVOLVED_BOSS_BASE',
  iso6194: 'CW_BEARING_CONNECTION',
}

const defaults: MiscRequest = { typeId: 'din471', size: '20' }

// Where each type starts when first chosen
const START: Record<string, string> = { din471: '20', din472: '40', iso3601: '011', iso6194: '30x47x7' }

/** Circlips, O-rings and shaft seals. Sizes, names and checks all come from the program. */
export function MiscPanel(props: { active: boolean; connected: boolean; busy: Busy; setBusy: (b: Busy) => void; batch: Batch }) {
  const [page, setPage] = useState<MiscPage | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<MiscRequest>(defaults)
  const panelRef = useRef<HTMLElement>(null)
  const cad = useCad()
  const [result, setResult] = useForCad<BearingBuildResult>()
  const [buildError, setBuildError] = useForCad<string>()

  useEffect(() => {
    api.miscPage().then(setPage, (e: unknown) => setLoadError(message(e)))
  }, [])

  const checked = useLiveCheck(request, api.checkMisc, setLoadError, 0)
  const evaluation = checked?.evaluation ?? null
  const sheet = checked?.sheet ?? null

  const update = (patch: Partial<MiscRequest>) => {
    setResult(null)
    setBuildError(null)
    setRequest((r) => ({ ...r, ...patch }))
  }

  const type = page?.types.find((t) => t.id === request.typeId)

  if (loadError && !page) return <p className="status bad page-message">{loadError}</p>
  if (!page || !type) return <p className="status idle page-message">Loading…</p>

  const choose = (typeId: string) => {
    const next = page.types.find((t) => t.id === typeId)!
    update({ typeId, size: START[typeId] ?? next.sizes[0].key, dimensions: undefined, material: undefined })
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
      setResult(await api.buildMisc(request))
    } catch (e) {
      setBuildError(message(e))
    } finally {
      props.setBusy(null)
    }
  }

  const allPass = result ? result.checks.length > 0 && result.checks.every((c) => c.pass) : false
  const canBuild = props.connected && props.busy === null && (evaluation?.valid ?? false)
  const reset = () => update({ typeId: request.typeId, size: START[request.typeId], dimensions: undefined, material: undefined })
  const icon = ICONS[type.id] ?? 'FEAT_CYLINDRICAL_FACE'

  const panel = (
    <>
      <PropertyHeader icon={icon} title={type.shortName} okTitle={`Build in ${cad.name}`} okDisabled={!canBuild} onOk={() => void build()} onReset={reset} />

      {evaluation && (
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
        <Field icon="CW_MATERIAL_SELECTED_ITEMS" label="Material">
          <select aria-label="Material" value={request.material ?? type.materials[0].id} onChange={(e) => update({ material: e.target.value })}>
            {type.materials.map((m) => <option key={m.id} value={m.id}>{m.label}</option>)}
          </select>
        </Field>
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

      <MiscBatchPanel type={type} request={request} connected={props.connected} busy={props.busy} batch={props.batch} />
    </>
  )

  return (
    <Workspace panel={panel} panelRef={panelRef}>
      <Ribbon active={props.active}>
        <RibbonGroup label="Hardware">
          {page.types.map((t) => (
            <RibbonButton
              key={t.id}
              icon={ICONS[t.id] ?? 'FEAT_CYLINDRICAL_FACE'}
              label={t.shortName}
              title={t.label}
              pressed={t.id === request.typeId}
              onClick={() => choose(t.id)}
            />
          ))}
        </RibbonGroup>
        <CommandButtons panel={panelRef} canBuild={canBuild} building={props.busy === 'build'} canSave={result !== null} onBuild={() => void build()} onReset={reset} />
      </Ribbon>
      <DrawingView sheet={evaluation?.valid ? sheet : null} />
      {result && <FeatureTree name={result.document} features={result.featureTree} />}
    </Workspace>
  )
}
