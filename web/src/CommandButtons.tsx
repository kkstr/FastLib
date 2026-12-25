import type { ReactNode, RefObject } from 'react'
import { useCad } from './cad'
import { api, type DrawingSheet } from './api'
import { message } from './message'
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

/** The file name for a sheet: its drawing / part number, which the template puts at one place, else a plain word. */
function sheetName(sheet: DrawingSheet): string {
  const title = sheet.texts.find((t) => Math.abs(t.x - 42.2) < 0.01 && Math.abs(t.y - 22.6) < 0.01)?.text
  return (title ?? 'drawing').replace(/[\\/:*?"<>|]+/g, '_').trim() || 'drawing'
}

/** Hands the browser a file to save. */
function download(text: string, name: string) {
  const url = URL.createObjectURL(new Blob([text], { type: 'application/dxf' }))
  const link = document.createElement('a')
  link.href = url
  link.download = name
  link.click()
  URL.revokeObjectURL(url)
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
  /** The drawing shown, which can be exported; null while there is none. */
  sheet?: DrawingSheet | null
  onBuild: () => void
  onReset: () => void
  /** Leave out the batch command: this kind of part has no library to build. */
  noBatch?: boolean
  /** Buttons that come first in the group (the bearing list's List and Drawing views). */
  before?: ReactNode
}) {
  const cad = useCad()
  return (
    <RibbonGroup label="Create">
      {props.before}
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
          {
            key: 'dxf',
            icon: 'STANDARD_SAVE',
            label: 'Export DXF',
            title: 'Save the drawing as a DXF file',
            disabled: !props.sheet,
            onClick: () => {
              const sheet = props.sheet
              if (sheet) void api.exportDxf(sheet).then((text) => download(text, `${sheetName(sheet)}.dxf`)).catch((e: unknown) => window.alert(`The DXF file wasn’t made. ${message(e)}`))
            },
          },
          { key: 'print', icon: 'STANDARD_PRINT', label: 'Print', title: 'Print the drawing (or save it as PDF)', disabled: !props.canPrint, onClick: () => window.print() },
        ]}
      />
    </RibbonGroup>
  )
}
