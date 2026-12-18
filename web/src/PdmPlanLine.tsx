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
  if (p.lockedByOthers > 0) parts.push(`${p.lockedByOthers} checked out by others, left alone (${p.lockedList.join(', ')}${p.lockedByOthers > p.lockedList.length ? ', …' : ''})`)
  if (p.outside > 0) parts.push(`${p.outside} outside the vault folder, refused`)
  const bad = p.outside > 0
  return (
    <p className={`status ${bad ? 'bad' : 'idle'}`}>
      PDM: {parts.join('; ')}.{p.limited ? ' Only the first parts were looked up.' : ''}
    </p>
  )
}
