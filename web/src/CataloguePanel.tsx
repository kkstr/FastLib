import { useEffect, useRef, useState, type ReactNode } from 'react'
import { api, type BearingBuildResult, type CatalogueDetail, type CatalogueItem, type CatalogueMatches, type CatalogueModel, type CatalogueQuery, type CatalogueSort, type CatalogueState, type FoundBearing, type IdentifiedBearings } from './api'
import type { Busy } from './busy'
import { CheckTable } from './CheckTable'
import { DrawingView } from './DrawingView'
import { useCad } from './cad'
import { useForCad } from './forCad'
import { Ribbon, RibbonButton, RibbonGroup } from './Ribbon'
import { SavePanel } from './SavePanel'
import { ScanResults } from './ScanResults'
import { skfPage } from './skf'
import { FeatureTree, Field, Group, Workspace } from './Workspace'

const message = (e: unknown) => (e instanceof Error ? e.message : String(e))

const PAGE = 100

// What is typed: figures stay as text so that "12,5" and a half-typed number are possible
const EMPTY = {
  style: '',
  text: '',
  boreMin: '',
  boreMax: '',
  outsideMin: '',
  outsideMax: '',
  widthMin: '',
  widthMax: '',
  closure: '',
  snapRingGroove: false,
  popularOnly: false,
}
type Filters = typeof EMPTY

const COLUMNS: { key: CatalogueSort; label: string; title: string }[] = [
  { key: 'designation', label: 'Designation', title: 'SKF designation' },
  { key: 'bore', label: 'd', title: 'Bore, mm' },
  { key: 'outside', label: 'D', title: 'Outside diameter, mm' },
  { key: 'width', label: 'B', title: 'Width or height, mm' },
  { key: 'dynamic', label: 'C', title: 'Dynamic load rating, kN' },
  { key: 'static', label: 'C0', title: 'Static load rating, kN' },
  { key: 'speed', label: 'r/min', title: 'Limiting speed' },
  { key: 'mass', label: 'kg', title: 'Mass' },
]

const number = (text: string) => {
  const value = Number(text.trim().replace(',', '.'))
  return text.trim() !== '' && Number.isFinite(value) ? value : undefined
}

const query = (f: Filters): CatalogueQuery => ({
  chapter: f.style.startsWith('c') ? Number(f.style.slice(1)) : undefined,
  section: f.style.startsWith('c') ? undefined : f.style || undefined,
  text: f.text || undefined,
  boreMin: number(f.boreMin),
  boreMax: number(f.boreMax),
  outsideMin: number(f.outsideMin),
  outsideMax: number(f.outsideMax),
  widthMin: number(f.widthMin),
  widthMax: number(f.widthMax),
  closure: f.closure || undefined,
  snapRingGroove: f.snapRingGroove,
  popularOnly: f.popularOnly,
})

// The catalogue writes decimals with a comma; the page uses a point, as the list does
const printed = (value: string) => value.replace(/(\d),(\d)/g, '$1.$2')

const show = (value: number | null) => (value === null ? '—' : value.toLocaleString('en-AU', { maximumFractionDigits: 5 }))

/** Search of the SKF catalogue read from the owner's PDF, and building what is found. */
export function CataloguePanel(props: {
  active: boolean
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
  ribbonStart: ReactNode
}) {
  const { active, ribbonStart } = props
  const [catalogue, setCatalogue] = useState<CatalogueState | null>(null)
  const [reading, setReading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [filters, setFilters] = useState<Filters>(EMPTY)
  const [order, setOrder] = useState<{ sort: CatalogueSort; descending: boolean }>({ sort: 'bore', descending: false })
  const [take, setTake] = useState(PAGE)
  const [matches, setMatches] = useState<CatalogueMatches | null>(null)
  const [detail, setDetail] = useState<CatalogueDetail | null>(null)
  const [model, setModel] = useState<CatalogueModel | null>(null)
  // What to build besides the outside: off unless asked for
  const [internals, setInternals] = useState(false)
  const [seals, setSeals] = useState(false)
  const [view, setView] = useState<'list' | 'drawing' | 'scan'>('list') // what the graphics area shows
  const drawing = view === 'drawing'
  const cad = useCad()
  const withInternals = internals && cad.bearingInternals
  const [scan, setScan] = useForCad<IdentifiedBearings>()
  const [result, setResult] = useForCad<BearingBuildResult>()
  const [buildError, setBuildError] = useForCad<string>()
  const chosenRef = useRef('')
  const file = useRef<HTMLInputElement>(null)

  useEffect(() => {
    api.skfCatalogue().then(setCatalogue, (e: unknown) => setError(message(e)))
  }, [])

  // The drawing shows what would be built, so it follows the options
  useEffect(() => {
    if (!detail) return
    let stale = false
    api.catalogueModel(detail.bearing, { internals: withInternals, seals }).then(
      (m) => {
        if (!stale) setModel(m)
      },
      () => {}, // no bore, outside diameter and width to build from
    )
    return () => {
      stale = true
    }
  }, [detail, withInternals, seals])

  const loaded = catalogue?.loaded === true
  const imported = catalogue?.imported
  useEffect(() => {
    if (!loaded) return
    let stale = false
    // Typing waits a moment; an answer that has been overtaken is dropped
    const timer = setTimeout(() => {
      api.searchCatalogue({ ...query(filters), ...order, take }).then(
        (found) => {
          if (!stale) setMatches(found)
        },
        (e: unknown) => {
          if (!stale) setError(message(e))
        },
      )
    }, 150)
    return () => {
      stale = true
      clearTimeout(timer)
    }
  }, [filters, order, take, loaded, imported])

  const update = (patch: Partial<Filters>) => {
    setTake(PAGE)
    setFilters((f) => ({ ...f, ...patch }))
  }

  const read = async (pdf: File) => {
    setReading(true)
    setError(null)
    try {
      setCatalogue(await api.readCatalogue(pdf))
      setDetail(null)
      setModel(null)
      setView('list')
      setScan(null)
    } catch (e) {
      setError(message(e))
    } finally {
      setReading(false)
    }
  }

  const select = (item: CatalogueItem) => {
    const key = `${item.table} ${item.row} ${item.index}`
    chosenRef.current = key
    setResult(null)
    setBuildError(null)
    setModel(null)
    // An answer for a bearing that is no longer the chosen one is dropped
    api.catalogueBearing(item).then(
      (d) => {
        if (chosenRef.current === key) setDetail(d)
      },
      (e: unknown) => setError(message(e)),
    )
  }

  const scanAssembly = async () => {
    setError(null)
    props.setBusy('scan')
    try {
      setScan(await api.scanAssembly())
      setView('scan')
    } catch (e) {
      setError(message(e))
    } finally {
      props.setBusy(null)
    }
  }

  const listSize = (found: FoundBearing) => {
    const s = found.size!
    const around = (v: number) => ({ min: String(Math.round((v - 0.05) * 1000) / 1000), max: String(Math.round((v + 0.05) * 1000) / 1000) })
    const [d, outside, width] = [around(s.bore), around(s.outside), around(s.width)]
    update({ ...EMPTY, boreMin: d.min, boreMax: d.max, outsideMin: outside.min, outsideMax: outside.max, widthMin: width.min, widthMax: width.max })
    setView('list')
  }

  const build = async () => {
    if (!detail) return
    props.setBusy('build')
    setResult(null)
    setBuildError(null)
    try {
      setResult(await api.buildCatalogueBearing(detail.bearing, { internals: withInternals, seals }))
    } catch (e) {
      setBuildError(message(e))
    } finally {
      props.setBusy(null)
    }
  }

  const canBuild = props.connected && props.busy === null && model !== null
  const allPass = result ? result.checks.length > 0 && result.checks.every((c) => c.pass) : false

  const sortBy = (sort: CatalogueSort) => setOrder((o) => ({ sort, descending: o.sort === sort && !o.descending }))

  const range = (icon: string, label: string, symbol: string, min: keyof Filters, max: keyof Filters) => (
    <Field icon={icon} label={`${label} ${symbol}, mm`}>
      {([min, max] as const).map((key, i) => (
        <input
          key={key}
          type="text"
          inputMode="decimal"
          aria-label={`${label} ${i === 0 ? 'from' : 'to'}`}
          placeholder={`${symbol} ${i === 0 ? 'from' : 'to'}`}
          value={String(filters[key])}
          onChange={(e) => update({ [key]: e.target.value })}
        />
      ))}
    </Field>
  )

  const panel = (
    <>
      <Group title="SKF catalogue">
        <p className="hint">
          {reading
            ? 'Reading the catalogue… this takes about half a minute.'
            : loaded
              ? `${catalogue.count.toLocaleString('en-AU')} bearings, read from your PDF on ${new Date(imported!).toLocaleDateString('en-AU')}.`
              : 'Choose SKF’s “Rolling bearings” catalogue (PDF). Its figures are kept on this computer only.'}
        </p>
        <button type="button" disabled={reading} onClick={() => file.current?.click()}>
          {reading ? 'Reading…' : loaded ? 'Read another PDF' : 'Read the catalogue PDF…'}
        </button>
        <input
          ref={file}
          type="file"
          accept="application/pdf,.pdf"
          hidden
          onChange={(e) => {
            const chosen = e.target.files?.[0]
            e.target.value = ''
            if (chosen) void read(chosen)
          }}
        />
        {error && <p className="status bad" role="alert">{error}</p>}
      </Group>

      {loaded && (
        <Group title="Filter">
          <Field icon="CONFIGURATION_TABLE" label="Style">
            <select aria-label="Style" value={filters.style} onChange={(e) => update({ style: e.target.value })}>
              <option value="">All styles</option>
              {catalogue.chapters.map((c) => (
                <optgroup key={c.number} label={c.name}>
                  <option value={`c${c.number}`}>All {c.name.toLowerCase()}</option>
                  {c.styles.map((s) => <option key={s.section} value={s.section}>{s.section} {s.title} ({s.count})</option>)}
                </optgroup>
              ))}
            </select>
          </Field>
          {range('FEAT_CYLINDRICAL_FACE', 'Bore', 'd', 'boreMin', 'boreMax')}
          {range('DIMENSIONS_HORIZ', 'Outside diameter', 'D', 'outsideMin', 'outsideMax')}
          {range('FEAT_DEPTHD', 'Width', 'B', 'widthMin', 'widthMax')}
          <Field icon="NUMERICAL_PARAMETERS" label="Designation">
            <input type="text" aria-label="Designation" placeholder="Designation contains" value={filters.text} onChange={(e) => update({ text: e.target.value })} />
          </Field>
          <Field icon="CW_BEARING_CONNECTION" label="Seals and shields">
            <select aria-label="Seals and shields" value={filters.closure} onChange={(e) => update({ closure: e.target.value })}>
              <option value="">Any sealing</option>
              <option value="open">No seals or shields</option>
              <option value="shields">Shields both sides (2Z)</option>
              <option value="seals">Seals both sides</option>
              <option value="one-side">Seal or shield one side</option>
            </select>
          </Field>
          <label className="check">
            <input type="checkbox" checked={filters.snapRingGroove} onChange={(e) => update({ snapRingGroove: e.target.checked })} />
            Snap ring groove
          </label>
          <label className="check">
            <input type="checkbox" checked={filters.popularOnly} onChange={(e) => update({ popularOnly: e.target.checked })} />
            Popular items only (SKF’s ▶)
          </label>
        </Group>
      )}

      {detail && (
        <Group title="Build options">
          <label className="check">
            <input type="checkbox" checked={withInternals} disabled={!cad.bearingInternals} onChange={(e) => setInternals(e.target.checked)} />
            Internal geometry (balls or rollers, cage)
          </label>
          <label className="check">
            <input type="checkbox" checked={seals} onChange={(e) => setSeals(e.target.checked)} />
            Shaped seals and shields
          </label>
          <p className="hint">
            {cad.bearingInternals
              ? 'Both are estimates that fit the catalogue’s outside figures.'
              : `Internal geometry can’t be built in ${cad.name} yet. Seals are an estimate.`}
          </p>
        </Group>
      )}

      {detail && (
        <Group title={detail.bearing.designation}>
          <p className="hint">
            {detail.bearing.section} {detail.title} · PDF page {detail.page}
          </p>
          <p>
            <a href={skfPage(detail.bearing.designation)} target="_blank" rel="noreferrer">Open on skf.com</a>
          </p>
          {model?.notes.map((n) => <p key={n} className="status idle">{n}</p>)}
          <table className="figures">
            <tbody>
              {detail.figures.map((f, i) => (
                <tr key={`${i} ${f.symbol}`}>
                  <th scope="row">{f.label}</th>
                  <td>{f.symbol}</td>
                  <td>{printed(f.value)} {f.unit}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {detail.sameLine.length > 0 && (
            <>
              <p className="hint">Same size, on the same line:</p>
              {detail.sameLine.map((b) => (
                <button key={b.index} type="button" onClick={() => select(b)}>{b.designation}</button>
              ))}
            </>
          )}
        </Group>
      )}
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
    </>
  )

  return (
    <Workspace panel={panel}>
      <Ribbon active={active}>
        {ribbonStart}
        <RibbonGroup label="Catalogue">
          <RibbonButton icon="STANDARD_OPEN" label="Read PDF" title="Read your SKF catalogue PDF" disabled={reading} onClick={() => file.current?.click()} />
          <RibbonButton
            icon="STANDARD_UNDO"
            label="Clear"
            title="Clear the filters"
            onClick={() => {
              setTake(PAGE)
              setFilters(EMPTY)
            }}
          />
        </RibbonGroup>
        <RibbonGroup label="Assembly">
          <RibbonButton
            icon="ASSEMBLIES_FASTENER_STACK"
            label={props.busy === 'scan' ? 'Scanning…' : 'Scan'}
            title={cad.assemblyScan ? 'Find the bearings in the assembly open in ' + cad.name : `Scanning isn’t available for ${cad.name} yet`}
            pressed={view === 'scan'}
            disabled={!loaded || !cad.assemblyScan || !props.connected || props.busy !== null}
            onClick={() => void scanAssembly()}
          />
        </RibbonGroup>
        <RibbonGroup label="Create">
          <RibbonButton icon="CONFIGURATION_TABLE" label="List" title="Show the list" pressed={view === 'list'} onClick={() => setView('list')} />
          <RibbonButton icon="DIMENSIONS_HORIZ" label="Drawing" title="Show the chosen bearing’s drawing" pressed={drawing} disabled={model === null} onClick={() => setView('drawing')} />
          <RibbonButton
            icon="FEATURES_EXTRUDE_BOSS"
            label={props.busy === 'build' ? 'Building…' : 'Build Part'}
            title="Build the chosen bearing as a new, unsaved part"
            disabled={!canBuild}
            onClick={() => void build()}
          />
          <RibbonButton icon="STANDARD_PRINT" label="Print" title="Print the drawing (or save it as PDF)" disabled={!drawing || model === null} onClick={() => window.print()} />
        </RibbonGroup>
      </Ribbon>

      {drawing && model && <DrawingView sheet={model.sheet} />}
      {result && <FeatureTree name={result.document} features={result.featureTree} />}
      <div className="results" hidden={drawing && model !== null}>
        {view === 'scan' && scan ? (
          <ScanResults scan={scan} chosen={detail?.bearing} select={select} listSize={listSize} />
        ) : !loaded ? (
          <p className="sheet-empty">{catalogue === null ? 'Loading…' : 'No catalogue read yet.'}</p>
        ) : (
          <>
            <table>
              <thead>
                <tr>
                  {COLUMNS.map((c) => (
                    <th key={c.key} title={c.title} aria-sort={order.sort === c.key ? (order.descending ? 'descending' : 'ascending') : undefined}>
                      <button type="button" onClick={() => sortBy(c.key)}>
                        {c.label}{order.sort === c.key ? (order.descending ? ' ▼' : ' ▲') : ''}
                      </button>
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {matches?.items.map((b) => {
                  const chosen = detail?.bearing.table === b.table && detail.bearing.row === b.row && detail.bearing.index === b.index
                  return (
                    <tr key={`${b.table} ${b.row} ${b.index}`} aria-selected={chosen} onClick={() => select(b)}>
                      <td>
                        <button type="button">{b.designation}</button>
                      </td>
                      <td>{show(b.bore)}</td>
                      <td>{show(b.outside)}</td>
                      <td>{show(b.width)}</td>
                      <td>{show(b.dynamic)}</td>
                      <td>{show(b.static)}</td>
                      <td>{show(b.speed)}</td>
                      <td>{show(b.mass)}</td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
            {matches && (
              <p className="results-count">
                {matches.total === 0 ? 'No bearing matches.' : `${matches.items.length.toLocaleString('en-AU')} of ${matches.total.toLocaleString('en-AU')} shown.`}
                {matches.items.length < matches.total && take < 500 && (
                  <button type="button" onClick={() => setTake((n) => n + PAGE)}>Show more</button>
                )}
                {matches.items.length < matches.total && take >= 500 && ' Narrow the filter to see the rest.'}
              </p>
            )}
          </>
        )}
      </div>
    </Workspace>
  )
}
