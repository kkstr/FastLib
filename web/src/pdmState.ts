import { useSyncExternalStore } from 'react'

/** What every page needs to know about PDM mode: whether it is on, and whether a save goes through the vault. */
type PdmState = { enabled: boolean; checkIn: boolean; pdmLite: boolean
  /** Goes up each time the program has kept other vault settings: what was read before then may be untrue. */
  version: number }

let state: PdmState = { enabled: false, checkIn: true, pdmLite: false, version: 0 }
const listeners = new Set<() => void>()

export const pdmState = {
  get: () => state,
  set(next: Partial<PdmState>) {
    state = { ...state, ...next }
    listeners.forEach((l) => l())
  },
  subscribe(listener: () => void) {
    listeners.add(listener)
    return () => {
      listeners.delete(listener)
    }
  },
}

export const usePdmState = () => useSyncExternalStore(pdmState.subscribe, pdmState.get)
