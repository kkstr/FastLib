import type { BuildResult } from './api'
import type { Busy } from './busy'
import { useForCad } from './forCad'
import { message } from './message'

/** A part that was built. The id tells two parts of one document name apart. */
export type Built<R> = { id: number; part: R }

let count = 0

/** Building the part chosen on a page, and what came of it. */
export function useBuild<R extends BuildResult>(setBusy: (b: Busy) => void) {
  const [built, setBuilt] = useForCad<Built<R>>()
  const [error, setError] = useForCad<string>()

  /** Something else is chosen: what was built is no longer the part on the page. */
  const clear = () => {
    setBuilt(null)
    setError(null)
  }
  const build = async (ask: () => Promise<R>) => {
    setBusy('build')
    clear()
    try {
      setBuilt({ id: ++count, part: await ask() })
    } catch (e) {
      setError(message(e))
    } finally {
      setBusy(null)
    }
  }
  return { built, error, clear, build }
}
