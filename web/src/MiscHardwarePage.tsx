import { useEffect, useRef, useState } from 'react'
import { api, type FastenerType, type MiscPage } from './api'
import type { Batch } from './batch'
import type { Busy } from './busy'
import { FastenerPanel } from './FastenerPanel'
import { MiscPanel } from './MiscPanel'
import { RibbonButton, RibbonGroup } from './Ribbon'
import type { TypeChooser } from './typeChooser'

/** The Misc Hardware tab: circlips and seals, and the pins, which are built as fasteners are. Each keeps its
 * own page, and each page's ribbon carries the other's types so they are one row of buttons. */
export function MiscHardwarePage(props: {
  active: boolean
  connected: boolean
  busy: Busy
  setBusy: (b: Busy) => void
  batch: Batch
}) {
  const [view, setView] = useState<'misc' | 'pins'>('misc')
  // The pins page is loaded when first opened (on the pin asked for) and then kept.
  const [firstPin, setFirstPin] = useState<string | null>(null)
  const [hardware, setHardware] = useState<MiscPage['types']>([])
  const [pins, setPins] = useState<FastenerType[]>([])
  const misc = useRef<TypeChooser>(null)
  const pinPage = useRef<TypeChooser>(null)

  useEffect(() => {
    // Should either fail, its page says why
    api.miscPage().then((p) => setHardware(p.types), () => {})
    api.fastenerTypes().then((t) => setPins(t.filter((x) => x.group === 'Pins')), () => {})
  }, [])

  const pinButtons = (
    <RibbonGroup label="Pins">
      {pins.map((t) => (
        <RibbonButton
          key={t.id}
          icon={`part:${t.id}`}
          label={t.shortName}
          title={t.label}
          onClick={() => {
            if (firstPin === null) setFirstPin(t.id)
            else pinPage.current?.choose(t.id)
            setView('pins')
          }}
        />
      ))}
    </RibbonGroup>
  )

  const hardwareButtons = (
    <RibbonGroup label="Hardware">
      {hardware.map((t) => (
        <RibbonButton
          key={t.id}
          icon={`part:${t.id}`}
          label={t.shortName}
          title={t.label}
          onClick={() => {
            misc.current?.choose(t.id)
            setView('misc')
          }}
        />
      ))}
    </RibbonGroup>
  )

  return (
    <>
      <div className="page" hidden={view !== 'misc'}>
        <MiscPanel {...props} ref={misc} active={props.active && view === 'misc'} ribbonEnd={pinButtons} />
      </div>
      {firstPin !== null && (
        <div className="page" hidden={view !== 'pins'}>
          <FastenerPanel {...props} ref={pinPage} active={props.active && view === 'pins'} groups={['Pins']} startType={firstPin} startSize="6" ribbonStart={hardwareButtons} />
        </div>
      )}
    </>
  )
}
