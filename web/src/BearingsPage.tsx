import { useState } from 'react'
import type { SupplierId } from './api'
import type { Batch } from './batch'
import { NSK_LIST, SKF_LIST } from './bearingLists'
import { BearingPanel } from './BearingPanel'
import type { Busy } from './busy'
import { CataloguePanel } from './CataloguePanel'
import { PagePane } from './PagePane'
import { RibbonButton, RibbonGroup } from './Ribbon'

const LISTS = [SKF_LIST, NSK_LIST]
type View = 'catalogue' | 'simplified'

/** The Bearings tab: a tab on its ribbon for each supplier, and for each the search of its list or the
 * simplified bearings. */
export function BearingsPage(props: {
  active: boolean
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
  batch: Batch
}) {
  const [supplier, setSupplier] = useState<SupplierId>('skf')
  // One choice for both suppliers: changing supplier stays on the catalogue, or on the simplified bearings
  const [view, setView] = useState<View>('catalogue')
  // A page is loaded when first opened and then kept, so switching doesn't lose what was chosen.
  const [opened, setOpened] = useState<string[]>(['skf catalogue'])

  const show = (next: SupplierId, as: View) => {
    setSupplier(next)
    setView(as)
    setOpened((pages) => (pages.includes(`${next} ${as}`) ? pages : [...pages, `${next} ${as}`]))
  }

  const ribbonStart = (
    <>
      <div className="rb-group rb-suppliers" role="group" aria-label="Supplier">
        <div className="rb-row">
          {LISTS.map((l) => (
            <button key={l.supplier} type="button" className="rb-supplier" aria-pressed={l.supplier === supplier} onClick={() => show(l.supplier, view)}>
              {l.name}
            </button>
          ))}
        </div>
        <span className="rb-caption" aria-hidden="true">Supplier</span>
      </div>
      <RibbonGroup label={supplier.toUpperCase()}>
        <RibbonButton icon="part:catalogue" label="Catalogue" title={`Search ${supplier.toUpperCase()}’s bearings`} pressed={view === 'catalogue'} onClick={() => show(supplier, 'catalogue')} />
        <RibbonButton icon="part:deep-groove" label="Simplified" title="Build a simplified bearing" pressed={view === 'simplified'} onClick={() => show(supplier, 'simplified')} />
      </RibbonGroup>
    </>
  )

  return (
    <>
      {LISTS.flatMap((list) =>
        (['catalogue', 'simplified'] as const)
          .filter((as) => opened.includes(`${list.supplier} ${as}`))
          .map((as) => {
            const shown = supplier === list.supplier && view === as
            return (
              <PagePane key={`${list.supplier} ${as}`} shown={shown}>
                {as === 'catalogue' ? (
                  <CataloguePanel list={list} active={props.active && shown} connected={props.connected} busy={props.busy} setBusy={props.setBusy} ribbonStart={ribbonStart} />
                ) : (
                  <BearingPanel {...props} supplier={list.supplier} active={props.active && shown} ribbonStart={ribbonStart} />
                )}
              </PagePane>
            )
          }),
      )}
    </>
  )
}
