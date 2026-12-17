import type { Activity } from './activity'
import type { CadSystem, ManageInfo } from './api'
import type { Backend } from './backend'

export const capabilities = (s: CadSystem) =>
  [
    s.modelledThreads && 'modelled threads',
    s.profiles && 'weldment profiles',
    s.bearingInternals && 'bearing internals',
    s.assemblyScan && 'assembly scan',
  ].filter(Boolean).join(', ') || 'parts only'

export const statusText = (backend: Backend, id: string) => {
  const answer = backend.statuses[id]
  return answer === undefined ? 'Checking…' : typeof answer === 'string' ? answer : answer.message
}

/** Everything Diagnostics shows, as text to paste into a message. */
export function report(info: ManageInfo, systems: CadSystem[], backend: Backend, look: string, log: Activity[]) {
  return [
    `FastLib ${info.version ?? ''}`,
    `${info.runtime}, ${info.windows}`,
    `Appearance: ${look}. Builds in: ${backend.id}${backend.choice === null ? ' (automatic)' : ''}.`,
    `Data folder: ${info.settingsFolder}`,
    `SKF catalogue: ${info.catalogue.count} bearings`,
    `NSK catalogue: ${info.catalogue.nsk} bearings`,
    '',
    ...systems.map((s) => `${s.name}: ${statusText(backend, s.id)} [${capabilities(s)}]`),
    ...info.installs.map((i) => `${i.name} install: icons ${i.icons ? 'read' : 'not found'}, colours ${i.colours ? 'read' : 'not found'}`),
    '',
    'This session:',
    ...(log.length ? log.map((a) => `${a.time.toLocaleTimeString('en-AU')} ${a.ok ? '' : 'PROBLEM '}${a.text}`) : ['nothing built yet']),
  ].join('\n')
}
