// Thin client for the local FastenerStudio server. All values come from the server (core);
// nothing about standards is duplicated here.

export type CadStatus = {
  isConnected: boolean
  product: string
  version: string | null
  message: string
}

export type CheckResult = { name: string; expected: string; actual: string; pass: boolean }

export type BuildResult = { document: string; checks: CheckResult[]; warnings: string[] }

export type FastenerType = {
  id: string
  label: string
  name: string
  coarseStandard: string
  fineStandard: string | null
  grades: string[]
  defaultGrade: string
  partiallyThreaded: boolean
  needsLength: boolean
  hasThread: boolean
  optionFlags: ('tip' | 'head' | 'headFinish' | 'nutChamfer' | 'countersink' | 'washerFace')[]
  sizes: string[]
}

export type PitchOption = { value: number; kind: 'Coarse' | 'Fine' | 'NonStandard'; label: string }
export type SizeOptions = { pitches: PitchOption[]; lengths: number[]; defaultLength: number }
export type ThreadMode = 'None' | 'Cosmetic' | 'Modelled'

export type FastenerRequest = {
  typeId: string
  size: string
  pitch?: number
  length?: number
  grade?: string
  material?: string
  threadMode: ThreadMode
  leftHand: boolean
  tipChamfer: boolean
  headChamfer: boolean
  nutChamfer: boolean
  nutCountersink: boolean
  washerFace: boolean
  dimensions?: Record<string, number>
}

export type DimensionValue = { key: string; label: string; value: number; standardValue: number; applies: boolean }

export type Evaluation = {
  valid: boolean
  problems: string[]
  suggestion: { typeId: string; message: string } | null
  standard: string
  fileName: string
  description: string
  isCustom: boolean
  dimensions: DimensionValue[]
  properties: Record<string, string>
  grade: string | null
  material: string | null
  length: number | null
  pitch: number | null
}

export type PreviewMesh = { positions: number[]; indices: number[]; approximate: boolean }

export type SaveStatus = 'Saved' | 'Exists' | 'ReadOnly' | 'OpenInCad' | 'NotFound' | 'Failed'
export type SaveResult = { status: SaveStatus; message: string; path: string | null; documentTitle: string | null }
export type UserSettings = { outputFolder: string | null; batchFolder: string | null; profileFolder: string | null }

export type ProfileType = { key: string; region: string; label: string; standard: string; unit: 'mm' | 'in'; sizes: string[] }

export type ProfileRequest = {
  typeKey: string
  size: string
  grade?: string
  dimensions?: Record<string, number>
  fileName?: string
}

export type PlanePoint = { x: number; y: number }
export type ProfilePreviewLoop = { points: PlanePoint[]; construction: boolean }

export type ProfileEvaluation = {
  isValid: boolean
  problems: string[]
  typeKey: string
  size: string
  unit: string
  grade: string
  grades: string[]
  dimensions: { key: string; label: string; value: number; standardValue: number }[]
  isCustom: boolean
  standard: string
  description: string
  fileStem: string
  defaultFileStem: string
  regionFolder: string
  typeFolder: string
  areaMm2: number
  massPerMetreKg: number | null
  properties: { name: string; value: string }[]
  previewLoops: ProfilePreviewLoop[]
  piercePoints: PlanePoint[]
}

export type ProfileBuildResult = BuildResult & { fileName: string; subFolder: string; featureTree: string[] }
export type ProfileSaveResult = SaveResult & { test: CheckResult | null }

export type ProfileBatchRequest = {
  typeKey: string
  scope: 'Type' | 'Region' | 'All'
  grade?: string
  testMembers: boolean
}

export type BatchRequest = {
  template: FastenerRequest
  includeFine: boolean
  fromSize?: string
  toSize?: string
}

export type BatchPlan = {
  total: number
  valid: number
  invalid: { label: string; message: string }[]
  /** Null until the folder exists. */
  folder: { new: number; replaceable: number; readOnly: number } | null
}

export type BatchProgress = {
  state: 'Running' | 'Finished' | 'Cancelled' | 'Stopped'
  folder: string
  total: number
  done: number
  current: string
  counts: { created: number; replaced: number; skipped: number; readOnly: number; invalid: number; failed: number }
  problems: { label: string; outcome: 'ReadOnly' | 'Invalid' | 'Failed'; message: string }[]
  warnings: { message: string; parts: number }[]
  stopReason: string
}

export type FastenerBuildResult = BuildResult & {
  fileName: string
  measuredVolumeMm3: number | null
  featureTree: string[]
}

type Problem = { title?: string; detail?: string; errors?: Record<string, string[]> }

export class ApiError extends Error {}

async function call<T>(path: string, init?: RequestInit): Promise<T> {
  let response: Response
  try {
    response = await fetch(path, init)
  } catch {
    throw new ApiError('The FastenerStudio program is not running. Start it and reload this page.')
  }
  if (response.ok) return (await response.json()) as T

  const problem = (await response.json().catch(() => ({}))) as Problem
  const details = problem.errors ? Object.values(problem.errors).flat().join(' ') : problem.detail
  throw new ApiError([problem.title, details].filter(Boolean).join(': ') || `HTTP ${response.status}`)
}

const post = (body?: unknown): RequestInit => ({
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: body === undefined ? undefined : JSON.stringify(body),
})

export const api = {
  status: () => call<CadStatus>('/api/cad/status'),
  connect: () => call<CadStatus>('/api/cad/connect', post()),
  testCylinder: (diameterMm: number, lengthMm: number) =>
    call<BuildResult>('/api/cad/test-cylinder', post({ diameterMm, lengthMm })),
  fastenerTypes: () => call<FastenerType[]>('/api/fasteners/types'),
  sizeOptions: (typeId: string, size: string) =>
    call<SizeOptions>(`/api/fasteners/${encodeURIComponent(typeId)}/${encodeURIComponent(size)}/options`),
  evaluate: (request: FastenerRequest) => call<Evaluation>('/api/fasteners/evaluate', post(request)),
  buildFastener: (request: FastenerRequest) => call<FastenerBuildResult>('/api/fasteners/build', post(request)),
  preview: (request: FastenerRequest) => call<PreviewMesh>('/api/fasteners/preview', post(request)),
  exactMesh: (documentTitle: string) => call<PreviewMesh>(`/api/cad/documents/${encodeURIComponent(documentTitle)}/mesh`),
  settings: () => call<UserSettings>('/api/settings'),
  batchPlan: (batch: BatchRequest, folder: string) => call<BatchPlan>('/api/batch/plan', post({ batch, folder })),
  batchStart: (batch: BatchRequest, folder: string, replaceExisting: boolean) =>
    call<{ progress: BatchProgress | null }>('/api/batch/start', post({ batch, folder, replaceExisting })),
  batchProgress: () => call<{ progress: BatchProgress | null }>('/api/batch'),
  batchCancel: () => call<{ progress: BatchProgress | null }>('/api/batch/cancel', post()),
  profileTypes: () => call<ProfileType[]>('/api/profiles/types'),
  evaluateProfile: (request: ProfileRequest) => call<ProfileEvaluation>('/api/profiles/evaluate', post(request)),
  buildProfile: (request: ProfileRequest) => call<ProfileBuildResult>('/api/profiles/build', post(request)),
  saveProfile: (documentTitle: string, folder: string, overwrite: boolean, test: boolean) =>
    call<ProfileSaveResult>('/api/profiles/save', post({ documentTitle, folder, overwrite, test })),
  profileBatchPlan: (batch: ProfileBatchRequest, folder: string) =>
    call<BatchPlan>('/api/profiles/batch/plan', post({ batch, folder })),
  profileBatchStart: (batch: ProfileBatchRequest, folder: string, replaceExisting: boolean) =>
    call<{ progress: BatchProgress | null }>('/api/profiles/batch/start', post({ batch, folder, replaceExisting })),
  save: (documentTitle: string, folder: string, fileName: string, overwrite: boolean) =>
    call<SaveResult>('/api/cad/save', post({ documentTitle, folder, fileName, overwrite })),
}
