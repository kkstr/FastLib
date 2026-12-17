// What happened this session: parts built and requests that failed. Shown under Diagnostics.
export type Activity = { time: Date; text: string; ok: boolean }

let entries: Activity[] = []
const listeners = new Set<() => void>()

export function note(text: string, ok: boolean) {
  if (entries[0]?.text === text) return // a failing status poll says the same every few seconds
  entries = [{ time: new Date(), text, ok }, ...entries].slice(0, 30)
  listeners.forEach((listener) => listener())
}

export const activity = {
  subscribe: (listener: () => void) => {
    listeners.add(listener)
    return () => {
      listeners.delete(listener)
    }
  },
  get: () => entries,
}
