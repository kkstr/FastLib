import { useContext, type ReactNode } from 'react'
import { Shown } from './shown'

/** One of the pages that share a place. It is kept while another is shown, so nothing chosen on it is lost. */
export function PagePane({ shown, children }: { shown: boolean; children: ReactNode }) {
  const outer = useContext(Shown)
  return (
    <div className="page" hidden={!shown}>
      <Shown value={outer && shown}>{children}</Shown>
    </div>
  )
}
