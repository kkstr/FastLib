import type { BatchPlan } from './api'

/** What the vault would do with a batch (PDM mode only): added, checked out and replaced, locked, refused. */
export function PdmPlanLine({ plan }: { plan: BatchPlan }) {
  const vault = plan.vault
  if (!vault) return null
  if (vault.problem) return <p className="status bad">PDM: {vault.problem}</p>
  const p = vault.plan
  if (!p) return null
  const parts = [
    `${p.add} to add to the vault`,
    `${p.checkOut} already in it (checked out, replaced and checked in when replacing)`,
  ]
  if (p.elsewhere > 0) parts.push(`${p.elsewhere} of those ${p.elsewhere === 1 ? 'is' : 'are'} in ${p.elsewhereFolders.join(', ')} and ${p.elsewhere === 1 ? 'stays' : 'stay'} there`)
  if (p.lockedByOthers > 0) parts.push(`${p.lockedByOthers} checked out by others, left alone (${p.lockedList.join(', ')}${p.lockedByOthers > p.lockedList.length ? ', …' : ''})`)
  if (p.outside > 0) parts.push(`${p.outside} outside the vault folder, refused`)
  if (p.refused > 0) parts.push(`${p.refused} that the vault won't take (${p.refusedList.join('; ')}${p.refused > p.refusedList.length ? '; …' : ''})`)
  const bad = p.outside > 0 || p.refused > 0
  return (
    <p className={`status ${bad ? 'bad' : 'idle'}`}>
      PDM: {parts.join('; ')}.{p.limited ? ' Only the first parts were looked up.' : ''}
    </p>
  )
}
