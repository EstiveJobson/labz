# LABZ editor UI design

Visual direction for the Part 2 web editor (plan section R3 in `docs/restart-plan.md`). This folder is design reference only: Part 2 implements it in `web/`.

## Files

- `tokens.css`: design tokens as CSS custom properties (`--lz-*`): colors, gradients, shadows, type, spacing, radii, layout sizes, motion and layers. The React app imports it once at the root.
- `mockups/`: six static mockups, one screen each. Open any `.dc.html` file in a browser; it works offline. Each mockup links `../tokens.css` and takes every color from it, with no color literals of its own. `support.js` is a small offline stand-in for the design-canvas runtime the files were drawn in, and `canvas.json` is that canvas's layout index.
  - `Main.dc.html`: the editor with REF-1 in scenario A, R1 selected, L3A under the cursor.
  - `Symbols.dc.html`: the 10 component symbols, zoom levels, component states, wires and pins.
  - `Results.dc.html`: the three rating states, the energy summary for scenarios A, B and C, and the LED treated as open.
  - `Problems.dc.html`: blocking validation problems on the canvas and in the list, in two frames. "Com terra" shows the floating-island item, which the validator reports only when there is a ground. "Sem terra" shows the missing ground as a banner at the top of the schematic and the first list item, with no component chips and no island item.
  - `States.dc.html`: first run, loading, bridge unavailable, unexpected error, the Diagnóstico menu and save states.
  - `Tokens.dc.html`: the tokens as a visual sheet.

The mockups use the REF-1 values from `docs/reference/ref-1.md` and the pt-BR messages from `core/Labz.Modules.Circuits/Strings.resx`. Values that REF-1 does not cover, such as R1 at 56 Ω or 15 Ω, are examples of the layout, not engine output.

## Direction

Calm and precise, closer to a lab instrument than a toy. Two references:

- **Apple** (macOS, visionOS): restraint, generous spacing, soft depth through layered surfaces, precise type.
- **Nothing**: a monochrome base, technical mono labels in caps, dot-matrix accents (the wordmark, the canvas grid) and one sharp accent.

Black theme first, and only black in R3:

- Base: true black, `#000000`. Surfaces step up in neutral grey with no blue tint (`canvas` `#060606` to `surface-4` `#232323`, and `surface-selected` `#2E2E2E`), separated by silver hairlines at 7–26% opacity.
- Text and icons: platinum (`text-1`), silver (`text-2`) and muted (`text-3`).
- Accent: one vivid blue (`#4D9FFF`) for selection, focus rings, active tabs, links and the primary button, and nothing else.
- Status: vivid amber (`#FFB224`) for "atenção", vivid red (`#FF6363`) for "excede a potência", blocking problems and errors. OK has no color of its own: platinum text, a check icon and a hairline border.
- Metal: a two-stop vertical gradient and a 1px top highlight on raised chrome (top bar, cards, selected segment, primary button). No heavy chrome, no glass.

## Rules

### Text

- All user-facing text is pt-BR. Code, comments and file names are English.
- UI chrome strings live in `web/src/i18n/pt-BR.ts`. Messages about circuits, values and errors come from the core and are shown as sent.

### Numbers come from the core

- The web never computes or formats a number. Every readout (`19,87 mA`, `14,30 Wh/dia`, `23,7%`) is a `display` string from the core.
- Design for variable length: readout columns are right-aligned in the mono font with `tabular-nums`. A readout never breaks between number and unit (`white-space: nowrap`); its card or column grows, or the layout drops to fewer columns. Never ellipsize a number or its unit. Only names (project, component type) may be ellipsized, with the full text in a tooltip.
- A value that does not apply is an em dash with a pt-BR reason under it ("Sem carga neste cenário"), not an empty cell.
- When blocking problems exist, results are hidden, not left stale.

### Performance (500 components, 95% of drag frames at 30 fps or more)

- Canvas nodes and wires are flat SVG: stroke, a 7% fill and opacity. No `box-shadow`, `filter`, `backdrop-filter`, gradients or blur on anything that moves with the canvas. Those effects are for static chrome only (top bar, panels, menus, tooltips).
- Level of detail switches in three buckets (below 75%, 75–150%, above 150%), only when a threshold is crossed, never per frame. Below 75% value labels are hidden and strokes are 3px in canvas units.
- Nothing on the canvas animates during a drag, pan or zoom. Hover and selection transitions are skipped while a drag is in progress.
- The grid is a repeated dot background, not one element per dot.
- Keep the R3 learnings: `onlyRenderVisibleElements`, stable node identity and `measured` sizes during a drag, and geometry from the core.

### Accessibility

- Text meets WCAG AA (4.5:1) on every surface in the theme. The table below lists every pair. The lowest are `danger` on `surface-selected` at 4.7:1 and `text-3` on `surface-selected` at 4.8:1. UI parts that carry meaning, such as the focus ring, wires and status icons, reach at least 4.7:1, above the 3:1 they need.
- Keyboard focus is always visible: a 2px accent outline with a 2px offset in chrome, and a 2px ring outside the selection box on the canvas.
- No meaning by color alone: each rating has an icon and a word, problems carry a number shared by the canvas marker and the list item, an unconnected pin has a ring, and an LED treated as open is dashed and labelled "aberto".
- Real `button`, `input` and `label` elements, `aria-label` on icon-only buttons, and `role="radiogroup"` for the scenario switch.

#### Contrast ratios

Computed from `tokens.css` with the WCAG 2.x formula. Text and icons on each surface:

| | `bg` | `canvas` | `field` | `surface-1` | `surface-2` | `surface-3` | `surface-4` | `surface-selected` |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `text-1` | 17.9 | 17.3 | 16.9 | 16.5 | 15.7 | 14.7 | 13.4 | 11.6 |
| `text-2` | 10.6 | 10.2 | 10.0 | 9.7 | 9.3 | 8.7 | 7.9 | 6.8 |
| `text-3` | 7.5 | 7.2 | 7.0 | 6.9 | 6.5 | 6.1 | 5.6 | 4.8 |
| `symbol` | 14.2 | 13.7 | 13.4 | 13.0 | 12.4 | 11.6 | 10.6 | 9.2 |
| `canvas-wire` | 7.8 | 7.6 | 7.4 | 7.2 | 6.9 | 6.4 | 5.9 | 5.1 |
| `accent` | 7.7 | 7.4 | 7.3 | 7.1 | 6.8 | 6.3 | 5.8 | 5.0 |
| `warn` | 11.6 | 11.2 | 11.0 | 10.7 | 10.2 | 9.6 | 8.7 | 7.5 |
| `danger` | 7.2 | 7.0 | 6.8 | 6.6 | 6.3 | 5.9 | 5.4 | 4.7 |
| `danger-text` | 8.7 | 8.3 | 8.2 | 8.0 | 7.6 | 7.1 | 6.5 | 5.6 |

Text on filled and tinted backgrounds:

| Text | Background | Ratio |
|---|---|---:|
| `on-accent` | `accent-fill-top` | 7.7 |
| `on-accent` | `accent-fill` | 6.3 |
| `on-status` | `danger` | 7.2 |
| `accent` | `accent-soft` | 5.6 |
| `text-1` | `accent-soft` | 13.1 |
| `warn` | `warn-soft` | 9.1 |
| `danger` | `danger-soft` | 6.1 |
| `danger-text` | `danger-soft` | 7.3 |
| `text-1` | `danger-soft` | 15.1 |
| `text-1` | `warn-soft` | 13.9 |

### Motion

- Short and fluid: 150 ms for hover, selection and value changes; 200 ms for menus and tooltips; 250 ms for panels. Ease-out by default, a light spring for menus and the selection outline.
- Only `transform` and `opacity` animate. A changed readout fades in with a 2px rise.
- `prefers-reduced-motion: reduce` sets every duration and shift to zero (already in `tokens.css`).

### Fonts and assets

- No fonts or assets from a CDN; the app runs offline.
- UI: Segoe UI Variable (ships with Windows 11), falling back to Segoe UI on Windows 10. Nothing to bundle.
- Readouts and labels: JetBrains Mono, OFL 1.1. Dot-matrix accent: Doto, OFL 1.1, only at 20px and above and never for readouts. Both are bundled as local `woff2` files under `web/src/assets/fonts/`, each with its `OFL.txt`, and loaded with `@font-face` from the app (no CDN). The mockups do not load them, so they show the fallback stack (Cascadia Mono, Consolas or the platform mono).
- Icons are inline stroke SVG at 1.5px, drawn in the same style as the symbols.

## Screens

- **Top bar** (56px): dot-matrix wordmark, project name and save state, undo and redo, the scenario switch with the switch states it implies ("S1 aberta · S2 fechada"), and the Diagnóstico menu.
- **Palette** (232px): search, then the 10 types in groups (Fontes, Passivos, Semicondutores, Controle e ligação). Drag to place, or select and press Enter.
- **Canvas**: 20px dot grid. Symbols have 80px bodies, so pins land on the grid at 50–200% zoom. Ids in platinum mono 11px, values in muted mono below. Zoom control and component count float in the corners.
- **Properties** (304px): selected id in large mono, unit-aware fields with a hint ("Digite com unidade: 4,7 kΩ, 100 nF"), the component's own results and rating, then rotate and delete.
- **Results panel**: tabs Resultados, Problemas and Notas. A per-component table (tensão, corrente, potência, situação) and the energy cards with the power-balance line.
- **Problems**: numbered list with the core message and the components involved; the same numbers mark the canvas. A circuit-wide problem, such as a missing ground, has no component, so it shows as a banner at the top of the canvas and first in the list, without component chips. The validator checks floating islands only when the circuit has a ground, so the two never appear together.
- **Notes**: non-blocking messages, such as an LED treated as open, go to the Notas tab, never to Problemas.

## Open points for Part 2

- **Scenario switch.** The contract has no scenario concept. The switch is a shortcut that sends `setParam` for S1 and S2, and the core's reply decides what it shows. When the switch states match no scenario, the control shows no selection and the caption still lists the switch states.
- **Parameter names in messages.** The validator formats messages as `{id}.{param}`. The mockups assume the core sends a pt-BR parameter name ("R2.resistência").
- **Inductor id.** The mockups use `IND1` so an inductor does not look like the LED ids of REF-1 (`L1A`). The core decides the default prefix.
