import type { MiscType } from './api'
import { RibbonButton, RibbonGroup } from './Ribbon'

/** The misc hardware types on the ribbon, in the groups the program gives them. */
export function HardwareButtons(props: { types: MiscType[]; pressed?: string; choose: (typeId: string) => void }) {
  return [...new Set(props.types.map((t) => t.group))].map((group) => (
    <RibbonGroup key={group} label={group}>
      {props.types
        .filter((t) => t.group === group)
        .map((t) => (
          <RibbonButton
            key={t.id}
            icon={`part:${t.id}`}
            label={t.shortName}
            title={t.label}
            pressed={props.pressed === undefined ? undefined : t.id === props.pressed}
            onClick={() => props.choose(t.id)}
          />
        ))}
    </RibbonGroup>
  ))
}
