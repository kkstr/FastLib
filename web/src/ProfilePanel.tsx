import { useEffect, useRef, useState } from 'react'
import { api, type CheckResult, type ProfileBuildResult, type ProfileRequest, type ProfileType } from './api'
import type { Batch } from './batch'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { useCad } from './cad'
import { CommandButtons } from './CommandButtons'
import { DrawingView } from './DrawingView'
import { useForCad } from './forCad'
import { useLiveCheck } from './liveCheck'
import { ProfileBatchPanel } from './ProfileBatchPanel'
import { ProfileCsvBox } from './ProfileCsvBox'
import { Ribbon, RibbonButton, RibbonGroup } from './Ribbon'
import { SavePanel } from './SavePanel'
import { DesignChecker, Field, Group, Workspace } from './Workspace'
import { message } from './message'

const DEFAULTS: ProfileRequest = { typeKey: 'AU_SHS', size: '50 x 50 x 3.0' }

/** The picture for a region's button (see PartIcon), by how its name starts. */
const regionIcon = (region: string) =>
  `part:region-${region.startsWith('Australia') ? 'au' : region.startsWith('Europe') ? 'eu' : region.startsWith('USA') ? 'us' : region.startsWith('Aluminium') ? 'al' : 'own'}`

/** Weldment profiles. Every list, value and name comes from the server (core). */
export function ProfilePanel(props: { active: boolean; connected: boolean; busy: Busy; setBusy: (b: Busy) => void; batch: Batch }) {
  const [types, setTypes] = useState<ProfileType[]>([])
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<ProfileRequest>(DEFAULTS)
  const cad = useCad()
  const [result, setResult] = useForCad<ProfileBuildResult>()
  const [buildError, setBuildError] = useForCad<string>()
  const [testSaved, setTestSaved] = useState(true)
  const [member, setMember] = useForCad<CheckResult>()
  const panelRef = useRef<HTMLElement>(null)

  const type = types.find((t) => t.key === request.typeKey)

  useEffect(() => {
    api.profileTypes().then(setTypes, (e: unknown) => setLoadError(message(e)))
  }, [])

  // Your own sizes were loaded or removed: the lists change, and a choice that went with them goes back to the default
  const reloadTypes = () => {
    api.profileTypes().then((list) => {
      setTypes(list)
      setRequest((r) => (list.find((t) => t.key === r.typeKey)?.sizes.includes(r.size) ? { ...r } : DEFAULTS))
      setResult(null)
    }, (e: unknown) => setLoadError(message(e)))
  }

  // Live check: standard, file name, problems, drawing
  const checked = useLiveCheck(request, api.checkProfile, setLoadError)
  const evaluation = checked?.evaluation ?? null
  const sheet = checked?.sheet ?? null

  const update = (patch: Partial<ProfileRequest>) => {
    setResult(null)
    setBuildError(null)
    setMember(null)
    setRequest((r) => ({ ...r, ...patch }))
  }

  const changeType = (typeKey: string) => {
    const next = types.find((t) => t.key === typeKey)
    if (!next) return
    const size = next.sizes.includes(request.size) ? request.size : next.sizes[0]
    update({ typeKey, size, grade: undefined, dimensions: undefined, fileName: undefined })
  }

  const setDimension = (key: string, text: string) => {
    const dims = { ...request.dimensions }
    const v = Number(text)
    if (text.trim() === '' || !Number.isFinite(v)) delete dims[key]
    else dims[key] = v
    update({ dimensions: dims })
  }

  const build = async () => {
    props.setBusy('build')
    setResult(null)
    setBuildError(null)
    setMember(null)
    try {
      setResult(await api.buildProfile(request))
    } catch (e) {
      setBuildError(message(e))
    } finally {
      props.setBusy(null)
    }
  }

  if (loadError && types.length === 0) return <p className="status bad page-message">{loadError}</p>
  if (!type) return <p className="status idle page-message">Loading…</p>

  const regions = [...new Set(types.map((t) => t.region))]
  // The last check may still be for the previous choice
  const current = evaluation?.typeKey === request.typeKey && evaluation.size === request.size ? evaluation : null
  const allPass = result ? result.checks.length > 0 && result.checks.every((c) => c.pass) : false
  const connected = props.connected && cad.profiles
  const canBuild = connected && props.busy === null && (current?.isValid ?? false)

  const reset = () => update({ ...DEFAULTS, grade: undefined, dimensions: undefined, fileName: undefined })

  const panel = (
    <>
      {!cad.profiles && (
        <p className="status bad" role="status">Weldment profiles can only be made in SOLIDWORKS: choose it at the top right.</p>
      )}

      {current && (
        <DesignChecker
          problems={current.problems}
          deviations={current.deviations}
          standard={current.isCustom ? 'the catalogue' : current.standard}
          details={
            <>
              {current.isCustom && 'Custom profile · '}<strong>{current.description}</strong>
              <br />
              {current.regionFolder}\{current.typeFolder}\{current.fileStem}.SLDLFP
              {current.massPerMetreKg !== null && ` · ${Math.round(current.massPerMetreKg * 1000).toLocaleString('en-AU')} g/m`}
            </>
          }
        />
      )}

      <Group title="Profile">
        <Field icon="WELDMENT_STRUCT_MEMBER" label="Type">
          <select aria-label="Type" value={type.key} onChange={(e) => changeType(e.target.value)}>
            {types.filter((t) => t.region === type.region).map((t) => (
              <option key={t.key} value={t.key}>{t.label} ({t.standard})</option>
            ))}
          </select>
        </Field>
        <Field icon="DIMENSIONS_HORIZ" label="Size" unit={type.unit}>
          <select aria-label="Size" value={request.size} onChange={(e) => update({ size: e.target.value, dimensions: undefined, fileName: undefined })}>
            {type.sizes.map((s) => <option key={s} value={s}>{s}</option>)}
          </select>
        </Field>
        <Field icon="CW_MATERIAL_SELECTED_ITEMS" label="Grade">
          <select aria-label="Grade" value={current?.grade ?? ''} onChange={(e) => update({ grade: e.target.value })}>
            {current?.grades.map((g) => <option key={g} value={g}>Grade {g}</option>)}
          </select>
        </Field>
        <Field icon="STANDARD_SAVE" label="File name">
          <input
            aria-label="File name"
            type="text"
            placeholder={current?.defaultFileStem ?? ''}
            value={request.fileName ?? ''}
            onChange={(e) => update({ fileName: e.target.value || undefined })}
          />
        </Field>
      </Group>

      <Group title="Dimensions" closed>
        <p className="hint">Any change marks the profile CUSTOM.</p>
        <table>
          <thead>
            <tr><th>Dimension</th><th>Value</th><th>Catalogue</th></tr>
          </thead>
          <tbody>
            {current?.dimensions.map((d) => (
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

      {current?.isValid && (
        <Group title="Properties written to the file" closed>
          <table>
            <tbody>
              {current.properties.map((p) => (
                <tr key={p.name}>
                  <td>{p.name}</td>
                  <td>{p.value}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Group>
      )}

      {buildError && <p className="status bad" role="alert">{buildError}</p>}

      {result && (
        <Group title="Result">
          <p className={`status ${allPass ? 'ok' : 'bad'}`}>
            Built <strong>{result.document}</strong>:{' '}
            {allPass ? 'sketch matches the core.' : 'sketch check FAILED, see below.'}
          </p>
          {result.warnings.map((w) => <p key={w} className="status idle">{w}</p>)}
          <label className="check">
            <input type="checkbox" checked={testSaved} onChange={(e) => setTestSaved(e.target.checked)} />
            After saving, test it as a structural member
          </label>
          <SavePanel
            key={result.document}
            label={`Weldment profiles folder (saved under ${result.subFolder})`}
            placeholder="C:\Weldment Profiles"
            remembered="profileFolder"
            vault={false}
            fileName={result.fileName}
            save={(folder, overwrite) => api.saveProfile(result.document, folder, overwrite, testSaved)}
            onSaved={(r) => setMember(r.test)}
          />
          {member && (
            <p className={`status ${member.pass ? 'ok' : 'bad'}`}>
              {member.pass
                ? `Works as a structural member (100 mm member: ${member.actual} mm³, as expected).`
                : `Structural member test FAILED: expected ${member.expected} mm³, got ${member.actual}.`}
            </p>
          )}
          <p className="hint">
            To use saved profiles, add the folder once in SOLIDWORKS: Tools &gt; Options &gt; File Locations &gt; Weldment Profiles.
          </p>
          <CheckTable checks={result.checks} />
        </Group>
      )}

      <ProfileCsvBox onChanged={reloadTypes} />

      <ProfileBatchPanel type={type} grade={request.grade} connected={connected} busy={props.busy} batch={props.batch} />
    </>
  )

  return (
    <Workspace panel={panel} panelRef={panelRef}>
      <Ribbon active={props.active}>
        <RibbonGroup label="Profiles">
          {regions.map((r) => (
            <RibbonButton key={r} icon={regionIcon(r)} label={r.split(' (')[0]} title={`${r} profiles`} pressed={r === type.region} onClick={() => changeType(types.find((t) => t.region === r)!.key)} />
          ))}
        </RibbonGroup>
        <CommandButtons panel={panelRef} canBuild={canBuild} building={props.busy === 'build'} canSave={result !== null} canPrint={current?.isValid === true && sheet !== null} sheet={current?.isValid ? sheet : null} onBuild={() => void build()} onReset={reset} />
      </Ribbon>
      <DrawingView sheet={current?.isValid ? sheet : null} />
    </Workspace>
  )
}
