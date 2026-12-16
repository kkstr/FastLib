import { useEffect, useState } from 'react'
import { api, type CheckResult, type ProfileBuildResult, type ProfileEvaluation, type ProfileRequest, type ProfileType } from './api'
import type { Batch } from './batch'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { ProfileBatchPanel } from './ProfileBatchPanel'
import { SavePanel } from './SavePanel'
import { SectionView } from './SectionView'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

/** Weldment profiles. Every list, value and name comes from the server (core). */
export function ProfilePanel(props: { connected: boolean; busy: Busy; setBusy: (b: Busy) => void; batch: Batch }) {
  const [types, setTypes] = useState<ProfileType[]>([])
  const [loadError, setLoadError] = useState<string | null>(null)
  const [request, setRequest] = useState<ProfileRequest>({ typeKey: 'AU_SHS', size: '50 x 50 x 3.0' })
  const [evaluation, setEvaluation] = useState<ProfileEvaluation | null>(null)
  const [result, setResult] = useState<ProfileBuildResult | null>(null)
  const [buildError, setBuildError] = useState<string | null>(null)
  const [testSaved, setTestSaved] = useState(true)
  const [member, setMember] = useState<CheckResult | null>(null)

  const type = types.find((t) => t.key === request.typeKey)

  useEffect(() => {
    api.profileTypes().then(setTypes, (e: unknown) => setLoadError(message(e)))
  }, [])

  // Live check: standard, file name, problems, cross-section
  useEffect(() => {
    let active = true
    const timer = setTimeout(() => {
      api.evaluateProfile(request).then(
        (e) => {
          if (active) setEvaluation(e)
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

  if (loadError && types.length === 0) return <section><p className="status bad">{loadError}</p></section>
  if (!type) return <section><p className="status idle">Loading…</p></section>

  const regions = [...new Set(types.map((t) => t.region))]
  // The last check may still be for the previous choice
  const current = evaluation?.typeKey === request.typeKey && evaluation.size === request.size ? evaluation : null
  const allPass = result ? result.checks.length > 0 && result.checks.every((c) => c.pass) : false

  return (
    <section aria-labelledby="profile-heading">
      <h2 id="profile-heading">Weldment profiles</h2>
      <div className="split">
        <div>
          <div className="grid">
            <label className="wide">
              Standard
              <select value={type.region} onChange={(e) => changeType(types.find((t) => t.region === e.target.value)!.key)}>
                {regions.map((r) => <option key={r}>{r}</option>)}
              </select>
            </label>
            <label className="wide">
              Type
              <select value={type.key} onChange={(e) => changeType(e.target.value)}>
                {types.filter((t) => t.region === type.region).map((t) => (
                  <option key={t.key} value={t.key}>{t.label} ({t.standard})</option>
                ))}
              </select>
            </label>
            <label className="wide">
              Size ({type.unit})
              <select value={request.size} onChange={(e) => update({ size: e.target.value, dimensions: undefined, fileName: undefined })}>
                {type.sizes.map((s) => <option key={s}>{s}</option>)}
              </select>
            </label>
            <label>
              Grade
              <select value={current?.grade ?? ''} onChange={(e) => update({ grade: e.target.value })}>
                {current?.grades.map((g) => <option key={g}>{g}</option>)}
              </select>
            </label>
            <label>
              File name
              <input
                type="text"
                placeholder={current?.defaultFileStem ?? ''}
                value={request.fileName ?? ''}
                onChange={(e) => update({ fileName: e.target.value || undefined })}
              />
            </label>
          </div>

          <details>
            <summary>Dimensions (any change marks the profile CUSTOM)</summary>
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
          </details>

          {current && (
            <div className="summary">
              {current.isValid ? (
                <p className={`status ${current.isCustom ? 'idle' : 'ok'}`}>
                  {current.standard} · <strong>{current.description}</strong>
                  <br />
                  <span className="hint">
                    {current.regionFolder}\{current.typeFolder}\{current.fileStem}.SLDLFP
                    {current.massPerMetreKg !== null && ` · ${current.massPerMetreKg.toFixed(2)} kg/m`}
                  </span>
                </p>
              ) : (
                <div className="status bad" role="alert">
                  {current.problems.map((p) => <div key={p}>{p}</div>)}
                </div>
              )}
            </div>
          )}

          {current?.isValid && (
            <details>
              <summary>Properties written to the file</summary>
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
            </details>
          )}

          <button type="button" onClick={() => void build()} disabled={!props.connected || props.busy !== null || !current?.isValid}>
            {props.busy === 'build' ? 'Building…' : 'Build in SOLIDWORKS'}
          </button>
          <span className="hint"> Draws the profile sketch in a new part and leaves it open, unsaved.</span>
        </div>

        <figure className="view">
          <SectionView loops={current?.previewLoops ?? []} points={current?.piercePoints ?? []} />
          <figcaption className="hint">Cross-section with the pierce points</figcaption>
        </figure>
      </div>

      {buildError && <p className="status bad" role="alert">{buildError}</p>}

      {result && (
        <div className="result">
          <p className={`status ${allPass ? 'ok' : 'bad'}`}>
            Built <strong>{result.document}</strong>:{' '}
            {allPass ? 'sketch matches the core.' : 'sketch check FAILED, see below.'}
          </p>
          {result.warnings.map((w) => <p key={w} className="status idle">{w}</p>)}
          <label className="inline">
            <input type="checkbox" checked={testSaved} onChange={(e) => setTestSaved(e.target.checked)} />
            After saving, test it as a structural member
          </label>
          <SavePanel
            key={result.document}
            label={`Weldment profiles folder (saved under ${result.subFolder})`}
            placeholder="C:\Weldment Profiles"
            remembered="profileFolder"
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
        </div>
      )}

      <ProfileBatchPanel type={type} grade={request.grade} connected={props.connected} busy={props.busy} batch={props.batch} />
    </section>
  )
}
