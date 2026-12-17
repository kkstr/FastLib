import type { CatalogueItem, FoundBearing, IdentifiedBearings } from './api'
import type { BearingList } from './bearingLists'

/** The bearings found in the open assembly. Choosing one shows its figures in the panel. */
export function ScanResults(props: {
  list: BearingList
  scan: IdentifiedBearings
  chosen: CatalogueItem | undefined
  select: (item: CatalogueItem) => void
  /** Lists every bearing of a size */
  listSize: (found: FoundBearing) => void
}) {
  const { list, scan, chosen } = props
  const same = (a: CatalogueItem) => chosen !== undefined && a.table === chosen.table && a.row === chosen.row && a.index === chosen.index

  return (
    <>
      <p className="results-count">
        <strong>{scan.assembly}</strong>: {scan.bearings.length === 0 ? 'no bearings found' : `${scan.bearings.length} found`} in {scan.checked} components.
      </p>
      {scan.warnings.map((w) => <p key={w} className="status idle">{w}</p>)}
      {scan.bearings.length > 0 && (
        <table className="scan">
          <thead>
            <tr>
              <th>Component</th>
              <th title="How many places it is used">Qty</th>
              <th>{list.name} bearing</th>
              <th title="Measured in the model, mm">d × D × B</th>
              <th>Found by</th>
            </tr>
          </thead>
          <tbody>
            {scan.bearings.map((f) => (
              <tr key={`${f.file} ${f.foundBy} ${f.candidates[0].designation}`}>
                <td title={f.instances.join(', ')}>{f.file}</td>
                <td>{f.instances.length}</td>
                <td>
                  {f.candidates.slice(0, f.certain ? 1 : 4).map((c) => (
                    <span key={c.designation} className="candidate" aria-current={same(c)}>
                      <button type="button" title="Show its figures" onClick={() => props.select(c)}>{c.designation}</button>
                      {list.page && (
                        <a href={list.page(c.designation)} target="_blank" rel="noreferrer" title={`${c.designation} on skf.com`}>skf.com</a>
                      )}
                    </span>
                  ))}
                  {f.size && f.totalCandidates > (f.certain ? 1 : 4) && (
                    <button type="button" className="more" onClick={() => props.listSize(f)}>All of this size…</button>
                  )}
                </td>
                <td>{f.size ? `${f.size.bore} × ${f.size.outside} × ${f.size.width}` : '—'}</td>
                <td className={f.certain ? undefined : 'unsure'}>
                  {f.foundBy}
                  {f.note && <small>{f.note}</small>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </>
  )
}
