import type { ComponentView, DocumentView } from '../../../schemas/generated/bridge.v1';

/**
 * The REF-1 scenario switch (docs/design/README.md, open points). The core says which project has
 * scenarios (document.scenarios, REF-1 only) and sets S1 and S2 in one undo step (setScenario,
 * PR15-P3-11); what the control shows follows the switch states the core reports.
 */
export type ScenarioId = 'A' | 'B' | 'C';

export const scenarios: readonly { id: ScenarioId; s1: 'open' | 'closed'; s2: 'open' | 'closed' }[] = [
  { id: 'A', s1: 'open', s2: 'closed' },
  { id: 'B', s1: 'closed', s2: 'open' },
  { id: 'C', s1: 'closed', s2: 'closed' },
];

export function switchState(component: ComponentView | undefined): string | undefined {
  return component?.params.find((param) => param.name === 'state')?.display;
}

/** The scenario that matches S1 and S2, or undefined when there is no match (or no such switches). */
export function currentScenario(components: ReadonlyMap<string, ComponentView>): ScenarioId | undefined {
  const s1 = switchState(switchNamed(components, 'S1'));
  const s2 = switchState(switchNamed(components, 'S2'));
  return scenarios.find((scenario) => scenario.s1 === s1 && scenario.s2 === s2)?.id;
}

export function hasScenarioSwitches(components: ReadonlyMap<string, ComponentView>): boolean {
  return switchNamed(components, 'S1') !== undefined && switchNamed(components, 'S2') !== undefined;
}

/** True for REF-1 only: the core marks its document, and both switches are still there. */
export function showsScenarios(document: DocumentView | undefined, components: ReadonlyMap<string, ComponentView>): boolean {
  return document?.scenarios === true && hasScenarioSwitches(components);
}

/** "S1 aberta · S2 fechada" from the core's own summaries of every switch. */
export function switchCaption(components: ReadonlyMap<string, ComponentView>): string {
  const parts: string[] = [];
  for (const component of components.values()) {
    if (component.type === 'switch' && component.summary !== '') {
      parts.push(`${component.id} ${component.summary}`);
    }
  }

  return parts.join(' · ');
}

function switchNamed(components: ReadonlyMap<string, ComponentView>, id: string): ComponentView | undefined {
  const component = components.get(id);
  return component?.type === 'switch' ? component : undefined;
}
