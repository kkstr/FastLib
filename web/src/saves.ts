import { useSyncExternalStore } from 'react'
import { note } from './activity'
import type { SaveResult } from './api'
import { message } from './message'

/** Saves a part. `title`: the document's name since it was saved before, when it is saved again. */
export type SaveCall = (folder: string, overwrite: boolean, title?: string) => Promise<SaveResult>

/** The save of one built part. It is kept here and not in the Save box, because the box goes when another part is chosen. */
export type Save = {
  /** The built part (`Built.id`). */
  id: number
  fileName: string
  folder: string
  call: SaveCall
  running: boolean
  outcome: SaveResult | null
  error: string | null
  /** The document's name once it is saved as a file that isn't checked in yet: saving again tries that again. */
  waiting: string | null
  /** Its owner chose not to replace the file, so there is nothing more to tell. */
  declined: boolean
}

let saves: Save[] = []
/** The parts whose Save box is on the screen, which tells about them itself. */
let boxes: number[] = []
const listeners = new Set<() => void>()
const subscribe = (listener: () => void) => {
  listeners.add(listener)
  return () => {
    listeners.delete(listener)
  }
}
const emit = () => listeners.forEach((l) => l())

/** It is a file, and in the vault if it was to go there. */
export const done = (s: Save | undefined) => s?.outcome?.status === 'Saved' && s.waiting === null

/** Nothing is left to tell about it: neither the save nor what was tested after it went wrong. */
export const went = (s: Save) => done(s) && !s.outcome?.problem

const set = (id: number, change: Partial<Save>) => {
  saves = saves.map((s) => (s.id === id ? { ...s, ...change } : s))
  emit()
}

export function dismissSave(id: number) {
  saves = saves.filter((s) => s.id !== id)
  emit()
}

/** Called while a Save box is on the screen. */
export function showBox(id: number) {
  boxes = [...boxes, id]
  emit()
  return () => {
    const at = boxes.indexOf(id)
    boxes = boxes.filter((_, i) => i !== at)
    emit()
  }
}

/**
 * Saves a part, once at a time. It asks before it replaces a file.
 * `byItself`: saved because of the tick box, so it never asks: it says that the file was left alone.
 */
export async function startSave(part: Pick<Save, 'id' | 'fileName' | 'folder' | 'call'>, overwrite: boolean, byItself = false): Promise<void> {
  if (saves.some((s) => s.running)) return
  const waiting = saves.find((s) => s.id === part.id)?.waiting ?? null
  // What went well is told until the next save; what didn't stays until it is dismissed or tried again
  saves = [...saves.filter((s) => s.id !== part.id && !went(s) && !s.declined), { ...part, running: true, outcome: null, error: null, waiting, declined: false }]
  emit()
  let declined = false
  try {
    let r = await part.call(part.folder, overwrite, waiting ?? undefined)
    if (r.status === 'Exists' && !overwrite) {
      if (byItself) r = { ...r, message: `Not saved automatically: ${r.message} The part is left open; use the button to replace it.` }
      else if (window.confirm(r.message)) r = await part.call(part.folder, true, waiting ?? undefined)
      else {
        declined = true
        r = { ...r, message: 'Not saved: the part is left open, unsaved.' }
      }
    }
    set(part.id, { running: false, declined, outcome: r, waiting: r.status === 'Saved' ? (r.checkInFailed ? r.documentTitle : null) : waiting })
    note(`${part.fileName}: ${r.message}`, r.status === 'Saved' && !r.checkInFailed && !r.problem)
  } catch (e) {
    set(part.id, { running: false, error: message(e) }) // the request has put it in the log
  }
}

const all = () => saves
const shownBoxes = () => boxes

export const useSaves = () => useSyncExternalStore(subscribe, all)
/** The saves that no Save box on the screen tells about. */
export function useOtherSaves() {
  const now = useSaves()
  const here = useSyncExternalStore(subscribe, shownBoxes)
  return now.filter((s) => !s.declined && !here.includes(s.id))
}
