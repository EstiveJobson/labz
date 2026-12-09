import { readFileSync, readdirSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { Ajv2020 } from 'ajv/dist/2020.js';
import { describe, expect, it } from 'vitest';
import type {
  BridgeMessage,
  AddComponentCommand,
  CancelSolveCommand,
  ConnectPinsCommand,
  CoreErrorEvent,
  DeleteComponentCommand,
  DeleteWireCommand,
  DiagnosticsSummaryEvent,
  GenerateTestSchematicCommand,
  MoveComponentCommand,
  NewProjectCommand,
  OpenProjectCommand,
  PingCommand,
  PongEvent,
  RedoCommand,
  RequestSolveCommand,
  RotateComponentCommand,
  SaveProjectCommand,
  SetAutosaveIntervalCommand,
  SetParamCommand,
  SetScenarioCommand,
  SetUsageCommand,
  SolveResultEvent,
  SolveStatusEvent,
  StateChangedEvent,
  StatePatchEvent,
  SummarizeDiagnosticsCommand,
  UndoCommand,
  RequestStateCommand,
  ReportUiErrorCommand,
  RequestSimulationCommand,
  CancelSimulationCommand,
  SimulationProgressEvent,
  SimulationResultEvent,
  RequestAssistantStatusCommand,
  SetAssistantSettingsCommand,
  AskAssistantCommand,
  CancelAssistantCommand,
  DecideProposalCommand,
  AssistantStatusEvent,
  AssistantProgressEvent,
  AssistantReplyEvent,
  ProposalUpdatedEvent,
} from '../../../schemas/generated/bridge.v1';

const schemasDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..', '..', 'schemas');
const fixturesDir = path.join(schemasDir, 'fixtures', 'bridge.v1');
const schema = JSON.parse(readFileSync(path.join(schemasDir, 'bridge.v1.json'), 'utf8')) as object;
const validate = new Ajv2020({ allErrors: true, strict: false }).compile(schema);

const read = (...parts: string[]) => readFileSync(path.join(fixturesDir, ...parts), 'utf8');

// Typed copies of the valid fixtures. `satisfies` fails typecheck if the generated types drift from the fixtures.
const typedValid = {
  'add-component.json': {
    "v": 1,
    "type": "addComponent",
    "id": "web-10",
    "payload": {
      "componentType": "resistor",
      "x": 200,
      "y": 100
    }
  } satisfies AddComponentCommand,
  'cancel-solve.json': {
    "v": 1,
    "type": "cancelSolve",
    "id": "web-24",
    "payload": {}
  } satisfies CancelSolveCommand,
  'connect-pins.json': {
    "v": 1,
    "type": "connectPins",
    "id": "web-14",
    "payload": {
      "from": {
        "componentId": "V1",
        "pin": "+"
      },
      "to": {
        "componentId": "R1",
        "pin": "1"
      }
    }
  } satisfies ConnectPinsCommand,
  'delete-component.json': {
    "v": 1,
    "type": "deleteComponent",
    "id": "web-13",
    "payload": {
      "componentId": "R1"
    }
  } satisfies DeleteComponentCommand,
  'delete-wire.json': {
    "v": 1,
    "type": "deleteWire",
    "id": "web-15",
    "payload": {
      "wireId": "N1:R1.1"
    }
  } satisfies DeleteWireCommand,
  'diagnostics-summary.json': {
    "v": 1,
    "type": "diagnosticsSummary",
    "id": "core-32",
    "replyTo": "web-32",
    "payload": {
      "kind": "latency",
      "items": [
        {
          "id": "avg",
          "label": "Média",
          "display": "0,5 ms"
        },
        {
          "id": "p95",
          "label": "p95",
          "display": "0,9 ms"
        }
      ]
    }
  } satisfies DiagnosticsSummaryEvent,
  'error.json': {
    "v": 1,
    "type": "error",
    "id": "core-2",
    "replyTo": "web-2",
    "payload": {
      "code": "unknown_type",
      "message": "O tipo de mensagem \"explode\" não faz parte do contrato."
    }
  } satisfies CoreErrorEvent,
  'generate-test-schematic.json': {
    "v": 1,
    "type": "generateTestSchematic",
    "id": "web-26",
    "payload": {
      "count": 500
    }
  } satisfies GenerateTestSchematicCommand,
  'move-component.json': {
    "v": 1,
    "type": "moveComponent",
    "id": "web-11",
    "payload": {
      "componentId": "R1",
      "x": 240,
      "y": 100,
      "dragging": true
    }
  } satisfies MoveComponentCommand,
  'new-project.json': {
    "v": 1,
    "type": "newProject",
    "id": "web-20",
    "payload": {}
  } satisfies NewProjectCommand,
  'open-project.json': {
    "v": 1,
    "type": "openProject",
    "id": "web-21",
    "payload": {
      "example": "REF-1"
    }
  } satisfies OpenProjectCommand,
  'ping.json': {
    "v": 1,
    "type": "ping",
    "id": "web-1",
    "payload": {}
  } satisfies PingCommand,
  'pong.json': {
    "v": 1,
    "type": "pong",
    "id": "core-1",
    "replyTo": "web-1",
    "payload": {
      "coreVersion": "0.1.0",
      "contractVersion": 1
    }
  } satisfies PongEvent,
  'redo.json': {
    "v": 1,
    "type": "redo",
    "id": "web-19",
    "payload": {}
  } satisfies RedoCommand,
  'request-solve.json': {
    "v": 1,
    "type": "requestSolve",
    "id": "web-23",
    "payload": {}
  } satisfies RequestSolveCommand,
  'rotate-component.json': {
    "v": 1,
    "type": "rotateComponent",
    "id": "web-12",
    "payload": {
      "componentId": "R1"
    }
  } satisfies RotateComponentCommand,
  'save-project.json': {
    "v": 1,
    "type": "saveProject",
    "id": "web-22",
    "payload": {
      "saveAs": false
    }
  } satisfies SaveProjectCommand,
  'set-autosave-interval.json': {
    "v": 1,
    "type": "setAutosaveInterval",
    "id": "web-25",
    "payload": {
      "text": "5 min"
    }
  } satisfies SetAutosaveIntervalCommand,
  'set-param.json': {
    "v": 1,
    "type": "setParam",
    "id": "web-16",
    "payload": {
      "componentId": "R1",
      "name": "resistance",
      "text": "4,7 kΩ"
    }
  } satisfies SetParamCommand,
  'set-usage.json': {
    "v": 1,
    "type": "setUsage",
    "id": "web-17",
    "payload": {
      "target": "LOAD",
      "text": "6 h"
    }
  } satisfies SetUsageCommand,
  'set-scenario.json': {
    "v": 1,
    "type": "setScenario",
    "id": "web-18",
    "payload": {
      "scenario": "B"
    }
  } satisfies SetScenarioCommand,
  'solve-result.json': {
    "v": 1,
    "type": "solveResult",
    "id": "core-30",
    "replyTo": "web-30",
    "payload": {
      "revision": 4,
      "status": "ok",
      "components": [
        {
          "componentId": "R1",
          "voltage": {
            "resultId": "R1.V",
            "display": "2,98 V"
          },
          "current": {
            "resultId": "R1.I",
            "display": "19,87 mA"
          },
          "power": {
            "resultId": "R1.P",
            "display": "59,21 mW"
          },
          "rating": {
            "status": "ok",
            "label": "OK",
            "usage": {
              "resultId": "R1.rating",
              "display": "23,68 %"
            },
            "nominal": {
              "resultId": "R1.powerRating",
              "display": "250 mW"
            }
          }
        }
      ],
      "nodes": [
        {
          "netId": "N1",
          "voltage": {
            "resultId": "node.N1.V",
            "display": "11,98 V"
          }
        }
      ],
      "cards": [
        {
          "id": "energyPerDay",
          "label": "Energia por dia",
          "value": "14,3 Wh/dia",
          "hint": "Bateria, 6 h de uso",
          "applies": true,
          "resultId": "BAT1.energy.Wh_day"
        },
        {
          "id": "recharge",
          "label": "Recarga",
          "value": "—",
          "hint": "Sem carga neste cenário",
          "applies": false
        }
      ],
      "balance": {
        "closed": true,
        "label": "Balanço de potência fecha",
        "display": "0 W",
        "resultId": "balance.P"
      },
      "notes": [],
      "ledsOff": []
    }
  } satisfies SolveResultEvent,
  'solve-status.json': {
    "v": 1,
    "type": "solveStatus",
    "id": "core-31",
    "replyTo": "web-31",
    "payload": {
      "revision": 4,
      "state": "running"
    }
  } satisfies SolveStatusEvent,
  'state-changed.json': {
    "v": 1,
    "type": "stateChanged",
    "id": "core-28",
    "replyTo": "web-28",
    "payload": {
      "revision": 3,
      "document": {
        "name": "Projeto sem nome",
        "id": "7d3f1c2a-0000-4000-8000-000000000001",
        "saveState": "unsaved",
        "status": "Alterações não salvas",
        "autosave": "2 min"
      },
      "usage": {
        "load": {
          "target": "LOAD",
          "label": "Horas de uso por dia",
          "display": "6 h"
        },
        "panels": []
      },
      "history": {
        "canUndo": true,
        "canRedo": false
      },
      "components": [
        {
          "id": "V1",
          "type": "dc_voltage_source",
          "typeLabel": "Fonte de tensão CC",
          "x": 100,
          "y": 100,
          "rotation": 90,
          "summary": "12 V",
          "params": [
            {
              "name": "voltage",
              "label": "Tensão",
              "kind": "quantity",
              "display": "12 V",
              "unit": "V",
              "required": true
            }
          ],
          "pins": [
            {
              "name": "+",
              "label": "+",
              "x": 100,
              "y": 100
            },
            {
              "name": "-",
              "label": "−",
              "x": 100,
              "y": 180
            }
          ]
        },
        {
          "id": "R1",
          "type": "resistor",
          "typeLabel": "Resistor",
          "x": 200,
          "y": 100,
          "rotation": 0,
          "summary": "150 Ω",
          "params": [
            {
              "name": "resistance",
              "label": "Resistência",
              "kind": "quantity",
              "display": "150 Ω",
              "unit": "Ω",
              "required": true
            },
            {
              "name": "powerRating",
              "label": "Potência nominal",
              "kind": "quantity",
              "display": "250 mW",
              "unit": "W",
              "required": false
            }
          ],
          "pins": [
            {
              "name": "1",
              "label": "1",
              "x": 200,
              "y": 100
            },
            {
              "name": "2",
              "label": "2",
              "x": 280,
              "y": 100
            }
          ]
        }
      ],
      "wires": [
        {
          "id": "N1:R1.1",
          "netId": "N1",
          "from": {
            "componentId": "V1",
            "pin": "+"
          },
          "to": {
            "componentId": "R1",
            "pin": "1"
          },
          "points": [
            {
              "x": 100,
              "y": 100
            },
            {
              "x": 200,
              "y": 100
            }
          ]
        }
      ],
      "problems": [
        {
          "number": 1,
          "code": "missing_ground",
          "message": "O circuito não tem terra. Ligue um componente Terra ao circuito.",
          "componentIds": [
            "V1",
            "R1"
          ],
          "blocking": true
        }
      ]
    }
  } satisfies StateChangedEvent,
  'state-patch.json': {
    "v": 1,
    "type": "statePatch",
    "id": "core-29",
    "replyTo": "web-29",
    "payload": {
      "revision": 4,
      "history": {
        "canUndo": true,
        "canRedo": false
      },
      "components": [
        {
          "id": "R1",
          "type": "resistor",
          "typeLabel": "Resistor",
          "x": 240,
          "y": 100,
          "rotation": 0,
          "summary": "150 Ω",
          "params": [
            {
              "name": "resistance",
              "label": "Resistência",
              "kind": "quantity",
              "display": "150 Ω",
              "unit": "Ω",
              "required": true
            },
            {
              "name": "powerRating",
              "label": "Potência nominal",
              "kind": "quantity",
              "display": "250 mW",
              "unit": "W",
              "required": false
            }
          ],
          "pins": [
            {
              "name": "1",
              "label": "1",
              "x": 240,
              "y": 100
            },
            {
              "name": "2",
              "label": "2",
              "x": 320,
              "y": 100
            }
          ]
        }
      ],
      "wires": [
        {
          "id": "N1:R1.1",
          "netId": "N1",
          "from": {
            "componentId": "V1",
            "pin": "+"
          },
          "to": {
            "componentId": "R1",
            "pin": "1"
          },
          "points": [
            {
              "x": 100,
              "y": 100
            },
            {
              "x": 240,
              "y": 100
            }
          ]
        }
      ]
    }
  } satisfies StatePatchEvent,
  'state-patch-scenarios.json': {
    "v": 1,
    "type": "statePatch",
    "id": "core-31",
    "replyTo": "web-31",
    "payload": {
      "revision": 1,
      "document": {
        "name": "REF-1 painel solar, bateria e LEDs",
        "id": "3f1c0a7e-5b44-4d2a-8c11-0a1b2c3d4e5f",
        "scenarios": true,
        "saveState": "unsaved",
        "status": "Ainda não salvo",
        "autosave": "2 min"
      }
    }
  } satisfies StatePatchEvent,
  'summarize-diagnostics.json': {
    "v": 1,
    "type": "summarizeDiagnostics",
    "id": "web-27",
    "payload": {
      "kind": "latency",
      "samplesMs": [
        0.5,
        0.6,
        0.9
      ]
    }
  } satisfies SummarizeDiagnosticsCommand,
  'undo.json': {
    "v": 1,
    "type": "undo",
    "id": "web-18",
    "payload": {}
  } satisfies UndoCommand,
  'request-state.json': {
    "v": 1,
    "type": "requestState",
    "id": "web-40",
    "payload": {}
  } satisfies RequestStateCommand,
  'report-ui-error.json': {
    "v": 1,
    "type": "reportUiError",
    "id": "web-41",
    "payload": {}
  } satisfies ReportUiErrorCommand,
  'request-simulation.json': {
    "v": 1,
    "type": "requestSimulation",
    "id": "web-41",
    "payload": {
      "analysis": "dc",
      "settings": {
        "source": "BAT1",
        "start": "9 V",
        "stop": "13 V",
        "step": "10 mV"
      }
    }
  } satisfies RequestSimulationCommand,
  'cancel-simulation.json': {
    "v": 1,
    "type": "cancelSimulation",
    "id": "web-42",
    "payload": {}
  } satisfies CancelSimulationCommand,
  'simulation-progress.json': {
    "v": 1,
    "type": "simulationProgress",
    "id": "core-m3",
    "payload": {
      "simulationId": 2,
      "revision": 4,
      "analysis": "tran",
      "state": "running",
      "fraction": 0.45,
      "display": "45 %"
    }
  } satisfies SimulationProgressEvent,
  'simulation-result.json': {
    "v": 1,
    "type": "simulationResult",
    "id": "core-m9",
    "payload": {
      "simulationId": 2,
      "revision": 4,
      "analysis": "ac",
      "status": "done",
      "source": "ngspice",
      "problems": [],
      "axes": [
        {
          "id": "x",
          "label": "Frequência (Hz)",
          "unit": "Hz",
          "scale": "log",
          "min": 10,
          "max": 100000,
          "ticks": [
            {
              "value": 10,
              "display": "10 Hz"
            },
            {
              "value": 1000,
              "display": "1 kHz"
            },
            {
              "value": 100000,
              "display": "100 kHz"
            }
          ]
        },
        {
          "id": "dB",
          "label": "Ganho (dB)",
          "unit": "dB",
          "scale": "linear",
          "min": -40,
          "max": 0,
          "ticks": [
            {
              "value": -40,
              "display": "-40 dB"
            },
            {
              "value": -20,
              "display": "-20 dB"
            },
            {
              "value": 0,
              "display": "0 dB"
            }
          ]
        },
        {
          "id": "°",
          "label": "Fase (°)",
          "unit": "°",
          "scale": "linear",
          "min": -90,
          "max": 0,
          "ticks": [
            {
              "value": -90,
              "display": "-90°"
            },
            {
              "value": -45,
              "display": "-45°"
            },
            {
              "value": 0,
              "display": "0°"
            }
          ]
        }
      ],
      "series": [
        {
          "id": "node.OUT.V.dB",
          "resultId": "node.OUT.V",
          "label": "Ganho de V(OUT)",
          "axis": "dB"
        },
        {
          "id": "node.OUT.V.phase",
          "resultId": "node.OUT.V",
          "label": "Fase de V(OUT)",
          "axis": "°"
        }
      ],
      "rows": [
        [
          10,
          -0.0004,
          -0.57
        ],
        [
          1591.55,
          -3.0103,
          -45
        ],
        [
          100000,
          -35.96,
          -89.09
        ]
      ],
      "values": [
        {
          "resultId": "ac.OUT.fc",
          "label": "Frequência de corte (−3 dB) de V(OUT)",
          "source": "ngspice",
          "display": "1,592 kHz"
        },
        {
          "resultId": "ac.OUT.gainAtFc",
          "label": "Ganho de V(OUT) na frequência de corte",
          "source": "ngspice",
          "display": "-3,01 dB"
        },
        {
          "resultId": "ac.OUT.phaseAtFc",
          "label": "Fase de V(OUT) na frequência de corte",
          "source": "ngspice",
          "display": "-45°"
        }
      ],
      "log": [
        "stdout Circuit: * LABZ netlist for ngspice: .ac",
        "stdout Doing analysis at TEMP = 27.000000 and TNOM = 27.000000"
      ]
    }
  } satisfies SimulationResultEvent,
  'simulation-result-dc.json': {
    "v": 1,
    "type": "simulationResult",
    "id": "core-m12",
    "payload": {
      "simulationId": 3,
      "revision": 5,
      "analysis": "dc",
      "status": "done",
      "source": "ngspice",
      "problems": [],
      "axes": [
        {
          "id": "x",
          "label": "Tensão de V1 (V)",
          "unit": "V",
          "scale": "linear",
          "min": 0,
          "max": 10,
          "ticks": [
            {
              "value": 0,
              "display": "0 V"
            },
            {
              "value": 10,
              "display": "10 V"
            }
          ]
        },
        {
          "id": "V",
          "label": "Tensão (V)",
          "unit": "V",
          "scale": "linear",
          "min": 0,
          "max": 10,
          "ticks": [
            {
              "value": 0,
              "display": "0 V"
            },
            {
              "value": 10,
              "display": "10 V"
            }
          ]
        }
      ],
      "series": [
        {
          "id": "node.IN.V",
          "resultId": "node.IN.V",
          "label": "V(IN)",
          "axis": "V",
          "default": true
        },
        {
          "id": "node.MID.V",
          "resultId": "node.MID.V",
          "label": "V(MID)",
          "axis": "V"
        }
      ],
      "rows": [
        [
          0,
          0,
          0
        ],
        [
          10,
          10,
          5
        ]
      ],
      "values": [],
      "log": []
    }
  } satisfies SimulationResultEvent,
  'request-assistant-status.json': {
    "v": 1,
    "type": "requestAssistantStatus",
    "id": "web-50",
    "payload": {}
  } satisfies RequestAssistantStatusCommand,
  'set-assistant-settings.json': {
    "v": 1,
    "type": "setAssistantSettings",
    "id": "web-51",
    "payload": {
      "model": "grok-4.7"
    }
  } satisfies SetAssistantSettingsCommand,
  'ask-assistant.json': {
    "v": 1,
    "type": "askAssistant",
    "id": "web-52",
    "payload": {
      "mode": "question",
      "text": "Por que o resistor esquenta?"
    }
  } satisfies AskAssistantCommand,
  'cancel-assistant.json': {
    "v": 1,
    "type": "cancelAssistant",
    "id": "web-53",
    "payload": {}
  } satisfies CancelAssistantCommand,
  'decide-proposal.json': {
    "v": 1,
    "type": "decideProposal",
    "id": "web-54",
    "payload": {
      "proposalId": 4,
      "decision": "accept"
    }
  } satisfies DecideProposalCommand,
  'assistant-status.json': {
    "v": 1,
    "type": "assistantStatus",
    "id": "core-60",
    "replyTo": "web-50",
    "payload": {
      "available": true,
      "keySource": "stored",
      "model": "grok-4.3",
      "models": [
        {
          "id": "grok-4.3",
          "label": "Grok 4.3 (padrão)"
        },
        {
          "id": "grok-4.7",
          "label": "Grok 4.7 (casos complexos)"
        }
      ],
      "message": "Assistente pronto. Chave gravada nesta conta do Windows."
    }
  } satisfies AssistantStatusEvent,
  'assistant-progress.json': {
    "v": 1,
    "type": "assistantProgress",
    "id": "core-a1",
    "payload": {
      "requestId": 3,
      "mode": "question",
      "state": "failed",
      "message": "Assistente indisponível: sem conexão com a internet. Desenho, cálculo e simulação continuam funcionando."
    }
  } satisfies AssistantProgressEvent,
  'assistant-reply.json': {
    "v": 1,
    "type": "assistantReply",
    "id": "core-a2",
    "payload": {
      "requestId": 3,
      "mode": "question",
      "segments": [
        {
          "text": "Cada ramo leva "
        },
        {
          "text": "19,87 mA",
          "verified": true,
          "resultId": "R1.I"
        },
        {
          "text": " e o LED aguenta "
        },
        {
          "text": "35 mA",
          "verified": false
        },
        {
          "text": "."
        }
      ],
      "proposal": {
        "proposalId": 4,
        "kind": "change",
        "summary": "Aumentar o resistor reduz a corrente do ramo.",
        "assumptions": [],
        "items": [
          {
            "label": "R1 · resistência",
            "detail": "Reduz a corrente do ramo.",
            "from": "150 Ω",
            "to": "180 Ω"
          }
        ]
      }
    }
  } satisfies AssistantReplyEvent,
  'proposal-updated.json': {
    "v": 1,
    "type": "proposalUpdated",
    "id": "core-61",
    "replyTo": "web-54",
    "payload": {
      "proposalId": 4,
      "status": "accepted"
    }
  } satisfies ProposalUpdatedEvent,
} satisfies Record<string, BridgeMessage>;

interface Expectation {
  code: CoreErrorEvent['payload']['code'];
  replyTo: string | null;
  failsSchema: boolean;
  message: string;
}

const expected = JSON.parse(read('invalid', 'expected.json')) as Record<string, Expectation>;

describe('bridge.v1 fixtures', () => {
  it('has a typed copy of every valid fixture, and each matches the schema', () => {
    const files = readdirSync(path.join(fixturesDir, 'valid')).sort();
    expect(files).toEqual(Object.keys(typedValid).sort());

    for (const [file, typed] of Object.entries(typedValid)) {
      const fixture: unknown = JSON.parse(read('valid', file));
      expect(fixture).toEqual(typed);
      expect(validate(fixture), `${file}: ${JSON.stringify(validate.errors)}`).toBe(true);
    }
  });

  it('lists every invalid fixture in expected.json', () => {
    const files = readdirSync(path.join(fixturesDir, 'invalid')).filter((file) => file !== 'expected.json');
    expect(files.sort()).toEqual(Object.keys(expected).sort());
  });

  it.each(Object.entries(expected))('%s is refused as described', (file, expectation) => {
    const text = read('invalid', file);
    expect(expectation.message.length).toBeGreaterThan(0);
    if (expectation.failsSchema) {
      expect(validate(JSON.parse(text))).toBe(false);
    }
    if (file.endsWith('.txt')) {
      expect(() => JSON.parse(text)).toThrow();
    }
  });
});
