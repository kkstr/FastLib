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
}
