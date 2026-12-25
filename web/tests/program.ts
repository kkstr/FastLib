import type { Page, Request, Route } from '@playwright/test'
import type {
  BatchPlan, BatchProgress, DrawingSheet, FastenerBuildResult, FastenerRequest, FastenerType, GearPage, GearRequest, LibraryState, MiscPage, MiscRequest,
  PdmSettings, ProfileRequest, ProfileType, SaveResult, SearchResult, UserSettings,
} from '../src/api'

type Answer = (request: Request) => unknown

/** An answer that is an error. */
export class Refused {
  readonly status: number
  readonly body: unknown
  constructor(status: number, body: unknown) {
    this.status = status
    this.body = body
  }
}

export const later = <T>(ms: number, value: T) => new Promise<T>((done) => setTimeout(() => done(value), ms))

const fastener = (id: string, name: string, group: string, page: FastenerType['page'], more: Partial<FastenerType> = {}): FastenerType => ({
  id, label: name, name, shortName: name, group, page, coarseStandard: id.toUpperCase(), fineStandard: null, grades: ['8.8', '10.9'],
  defaultGrade: '8.8', partiallyThreaded: false, needsLength: true, hasThread: true, optionFlags: [], sizes: ['M8', 'M10', 'M12'], ...more,
})

const FASTENERS = [
  fastener('iso4017', 'Hex Screw', 'Hex head', 'bolts'),
  fastener('iso4014', 'Hex Bolt', 'Hex head', 'bolts', { partiallyThreaded: true }),
  fastener('iso4032', 'Hex Nut', 'Nuts', 'nuts', { needsLength: false }),
  fastener('iso2338', 'Dowel Pin', 'Pins', 'misc', { hasThread: false, sizes: ['6', '8'] }),
]

const MISC: MiscPage = {
  types: [['din471', 'Shaft circlip', '20'], ['iso3601', 'O-ring', '011']].map(([id, label, size]) => ({
    id, label, shortName: label, standard: id, group: 'Rings', materials: [{ id: 'steel', label: 'Steel' }], sizes: [{ key: size, label: size }],
  })),
}

const GEARS: GearPage = {
  types: [{
    id: 'spur', label: 'Spur gear', shortName: 'Spur', group: 'Cylindrical', needsTeethCut: false, materials: [{ id: 'steel', label: 'Steel' }],
    fields: [{ key: 'module', label: 'Module', unit: 'mm', default: 2 }, { key: 'teeth', label: 'Teeth', unit: '', default: 20 }],
  }],
}

const PROFILES: ProfileType[] = [{ key: 'AU_SHS', region: 'Australia', label: 'SHS', standard: 'AS/NZS 1163', unit: 'mm', sizes: ['50 x 50 x 3.0'] }]

const sheet = (title: string): DrawingSheet => ({
  width: 420, height: 297, scale: '1:1', paths: [], logoBox: { x: 0, y: 0, width: 1, height: 1 },
  texts: [{ x: 42.2, y: 22.6, text: title, size: 5, anchor: 'start', rotate: 0, bold: false }],
})

export const plan = (files: number, replaceable = 0): BatchPlan => ({
  total: files + replaceable, valid: files + replaceable, invalid: [], folder: { new: files, replaceable, readOnly: 0 }, vault: null, earlier: null,
})

export const progress = (more: Partial<BatchProgress> = {}): BatchProgress => ({
  state: 'Running', folder: 'C:\\Batch', total: 10, done: 1, current: 'one', stopReason: '', problems: [], warnings: [],
  counts: { created: 1, replaced: 0, skipped: 0, readOnly: 0, invalid: 0, failed: 0, inUse: 0 }, ...more,
})

export const saved = (more: Partial<SaveResult> = {}): SaveResult => ({ status: 'Saved', message: 'Saved it', path: 'C:\\Parts\\x', documentTitle: 'x', ...more })

export const pdm = (more: Partial<PdmSettings> = {}): PdmSettings => ({
  enabled: false, system: 'pdmlite', vaultName: null, vaultRoot: null, libraryFolder: null, checkInComment: null, partNumberVariable: null,
  descriptionVariable: null, materialVariable: null, standardVariable: null, stateStandard: null, stateCustom: null, ...more,
})

export const settings = (more: Partial<UserSettings> = {}): UserSettings => ({
  outputFolder: 'C:\\Parts', batchFolder: 'C:\\Batch', profileFolder: 'C:\\Profiles', bearingFolder: 'C:\\Bearings', look: 'solidworks', pdm: null,
  libraryInProgram: false, autoSave: false, ...more,
})

export const library = (more: Partial<LibraryState> = {}): LibraryState => ({
  root: 'C:\\Program\\Library', inVault: false, inProgram: true, problem: null, applied: false, byTab: false, vaultLeft: false,
  folders: [], saveFolders: [], locations: [], locationsNote: null, notes: [], ...more,
})

/** What a request asks for. */
export const asked = <T>(request: Request) => request.postDataJSON() as T

function checkFastener(request: Request) {
  const f = asked<FastenerRequest>(request)
  const length = f.length ?? 40
  const name = `${f.typeId}_${f.size}x${f.pitch ?? 1.5}x${length}`
  return {
    sheet: sheet(name),
    evaluation: {
      valid: true, problems: [], deviations: [], standard: f.typeId, fileName: `${name}.SLDPRT`, description: name, isCustom: false, properties: {},
      suggestion: f.typeId === 'iso4014' && length < 30 ? { typeId: 'iso4017', message: 'Build it fully threaded instead?' } : null,
      grade: f.grade ?? '8.8', material: 'Steel', length, pitch: 1.5,
      dimensions: [{ key: 'k', label: 'Head height k (mm)', value: f.dimensions?.k ?? 6.4, standardValue: 6.4, applies: true }],
    },
  }
}

const simple = (name: string, more = {}) => ({
  sheet: sheet(name),
  evaluation: {
    valid: true, isValid: true, problems: [], deviations: [], designation: name, standard: 'the standard', fileName: `${name}.SLDPRT`, description: name,
    material: 'Steel', cadMaterial: 'Steel', isCustom: false, dimensions: [], groove: [], data: [], properties: [], ...more,
  },
})

function program(): Record<string, Answer> {
  return {
    'GET /cad/systems': () => [
      { id: 'solidworks', name: 'SOLIDWORKS', partExtension: '.SLDPRT', profiles: true, modelledThreads: true, assemblyScan: true, bearingInternals: true, gearTeeth: true, macros: true },
    ],
    'GET /cad/status': () => ({ isConnected: true, product: 'SOLIDWORKS', version: '1', message: 'Connected' }),
    'GET /cad/materials': () => [],
    'GET /settings': () => settings(),
    'GET /batch': () => ({ progress: null }),
    'GET /library': () => library(),
    'GET /pdm/card': () => ({ lines: [] }),
    'GET /fasteners/types': () => FASTENERS,
    'GET /fasteners/iso4017/M10/options': () => ({ pitches: [{ value: 1.5, label: '1.5 (coarse)' }], lengths: [20, 25, 30, 40], defaultLength: 40 }),
    'POST /fasteners/check': checkFastener,
    'POST /fasteners/build': (r) => {
      const f = asked<FastenerRequest>(r)
      const document = `${f.typeId}_${f.size}`
      return { document, fileName: `${document}.SLDPRT`, checks: [{ name: 'Volume', expected: '1', actual: '1', pass: true }], warnings: [], featureTree: [], measuredVolumeMm3: 1 } satisfies FastenerBuildResult
    },
    'POST /batch/plan': () => plan(10),
    'GET /misc': () => MISC,
    'POST /misc/check': (r) => simple(asked<MiscRequest>(r).typeId),
    'GET /gears': () => GEARS,
    'POST /gears/check': (r) => simple(`module ${asked<GearRequest>(r).values?.module ?? 2}`),
    'GET /profiles/types': () => PROFILES,
    'GET /profiles/csv': () => ({ active: false, report: null, types: 1 }),
    'POST /profiles/check': (r) => {
      const { typeKey, size } = asked<ProfileRequest>(r)
      return simple('SHS', { typeKey, size, unit: 'mm', grade: 'C350', grades: ['C350'], fileStem: 'SHS', defaultFileStem: 'SHS', regionFolder: 'AS', typeFolder: 'SHS', areaMm2: 1, massPerMetreKg: 1 })
    },
    'GET /search': () => [
      { kind: 'misc', page: 'misc', typeId: 'iso3601', title: 'O-ring', standard: 'iso3601', size: null, length: null, pitch: null, detail: 'iso3601' } satisfies SearchResult,
    ],
  }
}

/** Opens the page with the made-up program behind it. Answers given here take the place of its own, such as
 * `'POST /cad/save': () => saved()`. Anything it doesn't know is refused, so nothing real is ever asked. */
export async function open(page: Page, answers: Record<string, Answer> = {}) {
  const all = { ...program(), ...answers }
  await page.route('**/api/**', async (route: Route) => {
    const request = route.request()
    const { pathname } = new URL(request.url())
    const answer = all[`${request.method()} ${pathname.replace('/api', '')}`]
    const body = answer ? await answer(request) : new Refused(404, {})
    // The page may have gone by the time a slow answer comes
    if (body instanceof Refused) await route.fulfill({ status: body.status, json: body.body }).catch(() => undefined)
    else await route.fulfill({ json: body }).catch(() => undefined)
  })
  await page.goto('/')
  await page.getByRole('navigation').waitFor()
  await shown(page, 'iso4017_M10x1.5x40.SLDPRT').waitFor()
}

/** The page's words on the design checker, or anywhere else in what can be seen. */
export const shown = (page: Page, text: string | RegExp) => page.getByText(text).filter({ visible: true }).first()
export const tab = (page: Page, name: string) => page.getByRole('navigation').getByRole('button', { name }).click()
export const box = (page: Page, name: string) => page.getByLabel(name, { exact: true }).filter({ visible: true }).first()
export const buildPart = (page: Page) => page.getByRole('button', { name: 'Build Part' })
