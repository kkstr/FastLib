import type { RefObject } from 'react'
import { useCad } from './cad'
import { RibbonButton, RibbonGroup, RibbonStack } from './Ribbon'

/** Scrolls the PropertyManager to the Save or Batch box, opens it and, for Save, presses its button. */
function reveal(panel: HTMLElement | null, what: 'save' | 'batch') {
  const box = panel?.querySelector<HTMLElement>(what === 'save' ? '.save' : 'details.batch')
  if (!box) return
  if (box instanceof HTMLDetailsElement) box.open = true
  box.scrollIntoView({ block: 'nearest' })
  if (what === 'batch') return
  const button = box.querySelector('button')
  if (button && !button.disabled) button.click()
  else box.querySelector('input')?.focus()
}

/** The commands every kind of part has. */
export function CommandButtons(props: {
  panel: RefObject<HTMLElement | null>
  canBuild: boolean
  building: boolean
  /** A part has been built and can be saved. */
  canSave: boolean
  /** There is a drawing to print. */
  canPrint: boolean
  onBuild: () => void
  onReset: () => void
  /** Leave out the batch command: this kind of part has no library to build. */
  noBatch?: boolean
}) {
  const cad = useCad()
  return (
    <RibbonGroup label="Create">
      <RibbonButton
        icon="FEATURES_EXTRUDE_BOSS"
        label={props.building ? 'Building…' : 'Build Part'}
        title={`Build a new, unsaved part in ${cad.name}`}
        disabled={!props.canBuild}
        onClick={props.onBuild}
      />
      <RibbonStack
        commands={[
          { key: 'save', icon: 'STANDARD_SAVE', label: 'Save', title: 'Save the part just built', disabled: !props.canSave, onClick: () => reveal(props.panel.current, 'save') },
          ...(props.noBatch ? [] : [{ key: 'batch', icon: 'DRAWING_BATCH', label: 'Batch Library', title: 'Build and save many sizes', onClick: () => reveal(props.panel.current, 'batch') }]),
          { key: 'reset', icon: 'STANDARD_UNDO', label: 'Reset', title: 'Back to the default settings', onClick: props.onReset },
          { key: 'print', icon: 'STANDARD_PRINT', label: 'Print', title: 'Print the drawing (or save it as PDF)', disabled: !props.canPrint, onClick: () => window.print() },
        ]}
      />
    </RibbonGroup>
  )
}
