import type { FastenerType } from './api'

/** The types that get a button: a hardened version is a tick box on its plain type. */
export const buttonTypes = (types: FastenerType[]) => types.filter((t) => !types.some((other) => other.hardenedId === t.id))
