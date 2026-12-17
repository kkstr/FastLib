import { useState } from 'react'
import type { Batch } from './batch'
import { BearingPanel } from './BearingPanel'
import type { Busy } from './busy'
import { CataloguePanel } from './CataloguePanel'
import { RibbonButton, RibbonGroup } from './Ribbon'

/** The SKF tab: the search of the owner's catalogue, or the simplified bearings that can be built. */
export function SkfPage(props: {
  active: boolean
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
  batch: Batch
}) {
  const [view, setView] = useState<'catalogue' | 'simplified'>('catalogue')
  // The builder is loaded when first opened and then kept, so switching doesn't lose what was chosen.
  const [builder, setBuilder] = useState(false)

  const views = (
    <RibbonGroup label="SKF">
      <RibbonButton icon="part:catalogue" label="Catalogue" title="Search your SKF catalogue" pressed={view === 'catalogue'} onClick={() => setView('catalogue')} />
      <RibbonButton
        icon="part:deep-groove"
        label="Simplified"
        title="Build a simplified bearing"
        pressed={view === 'simplified'}
        onClick={() => {
          setBuilder(true)
          setView('simplified')
        }}
      />
    </RibbonGroup>
  )

  return (
    <>
      <div className="page" hidden={view !== 'catalogue'}>
        <CataloguePanel active={props.active && view === 'catalogue'} connected={props.connected} busy={props.busy} setBusy={props.setBusy} ribbonStart={views} />
      </div>
      {builder && (
        <div className="page" hidden={view !== 'simplified'}>
          <BearingPanel {...props} supplier="skf" active={props.active && view === 'simplified'} ribbonStart={views} />
        </div>
      )}
    </>
  )
}
