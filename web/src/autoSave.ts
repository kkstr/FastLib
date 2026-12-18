import { useEffect, useSyncExternalStore } from 'react'
import { api } from './api'

/** Whether a built part is saved into its folder at once, as the owner chose (kept by the server, read once). */
let enabled = false
let loaded = false
const listeners = new Set<() => void>()

const emit = () => listeners.forEach((l) => l())
const subscribe = (listener: () => void) => {
  listeners.add(listener)
  return () => {
    listeners.delete(listener)
  }
}

export async function setAutoSave(next: boolean) {
  const before = enabled
  enabled = next
  emit()
  try {
    await api.setAutoSave(next)
  } catch {
    enabled = before
    emit()
  }
}

/** The tick box's state, and a way to change it. */
export function useAutoSave() {
  useEffect(() => {
    if (loaded) return
    loaded = true
    api.settings().then(
      (s) => {
        enabled = s.autoSave
        emit()
      },
      () => {
        loaded = false
      },
    )
  }, [])
  return [useSyncExternalStore(subscribe, () => enabled), setAutoSave] as const
}
