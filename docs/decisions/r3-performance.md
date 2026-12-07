# R3 performance check (PRF-1, PRF-2)

Status: **notebook: pending**. Sérgio measures on the Windows notebook, plugged in, "Melhor desempenho", heavy apps closed, display scaling noted. Use the Diagnóstico menu: "Gerar esquema de teste (500 componentes)", "Medir latência" and "Mostrar quadros por segundo". The core computes and formats every number.

Spike mitigations already on: `onlyRenderVisibleElements`, `forceColorMode="light"` with an opaque canvas pane, node identity and `measured` kept during drags, moves streamed with one in flight, statePatch instead of full state.

| Check | Schematic | Run | Avg | p50 | p95 | Max | Under 50 ms |
|---|---|---|---|---|---|---|---|
| PRF-1 latency | REF-1 | 1–3 | pending | pending | pending | pending | pending |
| PRF-1 latency | 500 components | 1–3 | pending | pending | pending | pending | pending |

| Check | Interaction | Avg fps | p5 fps | Frames ≥ 30 fps | Worst frame | Canvas stayed visible |
|---|---|---|---|---|---|---|
| PRF-2 | Drag, 500 components | pending | pending | pending | pending | pending |
| PRF-2 | Pan and zoom, 500 components | pending | pending | pending | pending | pending |

If PRF-2 fails with these mitigations on, the next step is Sérgio's decision, not an automatic fallback to XAML.
