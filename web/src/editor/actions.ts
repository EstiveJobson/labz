import type { AssistantMode, ComponentType, RequestSimulationCommand, SetAssistantSettingsCommand, SimulationAnalysis } from '../../../schemas/generated/bridge.v1';
import { BridgeError, type BridgeClient, type CommandType, type CoreEvent, type PayloadOf } from '../bridge/client';
import { ptBR } from '../i18n/pt-BR';
import type { EditorStore } from './store';

/**
 * The intents the UI sends. The core decides; the store shows what it replies. A refusal from the
 * core arrives as an error event the store turns into a toast, so callers only learn whether the
 * command went through.
 */
export class EditorActions {
  constructor(
    readonly client: BridgeClient,
    private readonly store: EditorStore,
  ) {}

  /** Sends a command; resolves with the reply, or undefined when it was refused or failed. */
  async send<T extends CommandType>(type: T, payload: PayloadOf<T>): Promise<CoreEvent | undefined> {
    try {
      return await this.client.request(type, payload);
    } catch (error) {
      // Core refusals are already on screen through the error event; local failures are not.
      if (error instanceof BridgeError && !isCoreCode(error.code)) {
        this.store.showToast(error.message);
      } else if (!(error instanceof BridgeError)) {
        this.store.showToast(ptBR.invalidReply);
      }
      return undefined;
    }
  }

  async addComponent(componentType: ComponentType, x: number, y: number): Promise<void> {
    const reply = await this.send('addComponent', { componentType, x, y });
    const added = reply?.type === 'statePatch' ? reply.payload.components?.[0] : undefined;
    if (added) {
      this.store.select({ kind: 'component', id: added.id });
    }
  }

  move(componentId: string, x: number, y: number, dragging: boolean): Promise<CoreEvent | undefined> {
    return this.send('moveComponent', dragging ? { componentId, x, y, dragging } : { componentId, x, y });
  }

  rotate = (componentId: string) => void this.send('rotateComponent', { componentId });
  remove = (componentId: string) => void this.send('deleteComponent', { componentId });
  removeWire = (wireId: string) => void this.send('deleteWire', { wireId });
  connect = (from: { componentId: string; pin: string }, to: { componentId: string; pin: string }) => void this.send('connectPins', { from, to });
  setParam = (componentId: string, name: string, text: string) => this.send('setParam', { componentId, name, text });
  setUsage = (target: string, text: string) => this.send('setUsage', { target, text });
  /** One undo step for both REF-1 switches (PR15-P3-11). */
  setScenario = (scenario: 'A' | 'B' | 'C') => this.send('setScenario', { scenario });
  setAutosaveInterval = (text: string) => this.send('setAutosaveInterval', { text });
  undo = () => void this.send('undo', {});
  redo = () => void this.send('redo', {});
  newProject = () => void this.send('newProject', {});
  openProject = () => void this.send('openProject', {});
  openExample = () => void this.send('openProject', { example: 'REF-1' });
  save = () => void this.send('saveProject', {});
  saveAs = () => void this.send('saveProject', { saveAs: true });
  requestState = () => this.send('requestState', {});
  generateTestSchematic = (count: number) => this.send('generateTestSchematic', { count });
  summarize = (kind: 'latency' | 'frames', samplesMs: number[]) => this.send('summarizeDiagnostics', { kind, samplesMs });
  /** Settings are the texts typed; the core parses them and refuses bad ones. */
  simulate = (analysis: SimulationAnalysis, settings: RequestSimulationCommand['payload']['settings']) => this.send('requestSimulation', { analysis, settings });
  cancelSimulation = () => this.send('cancelSimulation', {});
  requestAssistantStatus = () => this.send('requestAssistantStatus', {});
  /** The key goes to the core once and is never sent back (BRG-6). */
  setAssistantSettings = (settings: SetAssistantSettingsCommand['payload']) => this.send('setAssistantSettings', settings);
  askAssistant = (mode: AssistantMode, text: string) => this.send('askAssistant', { mode, text });
  cancelAssistant = () => this.send('cancelAssistant', {});
  decideProposal = (proposalId: number, decision: 'accept' | 'reject') => this.send('decideProposal', { proposalId, decision });

  /** Deletes what is selected on the schematic. */
  deleteSelection(): void {
    const selection = this.store.getState().selection;
    if (selection?.kind === 'component') {
      this.remove(selection.id);
    } else if (selection?.kind === 'wire') {
      this.removeWire(selection.id);
    }
  }
}

function isCoreCode(code: BridgeError['code']): boolean {
  return code !== 'unavailable' && code !== 'timeout' && code !== 'invalid_reply' && code !== 'too_large';
}
