# Windows regression checklist

Run this on Windows 10 or 11 before a release, on the zip that CI published (`LABZ-<version>-win-x64.zip`), on a machine with only the .NET 10 Desktop Runtime and the WebView2 Runtime (no SDK). Plug in the charger and choose "Melhor desempenho" for the timing checks. UI text is quoted in pt-BR, as it appears in the app.

Mark each line pass or fail, and note the version from the bottom of the Diagnóstico menu.

## Start

- [ ] The zip unzips and `Labz.Host.exe` starts with no console window. The first screen says "Conectando ao núcleo…" and then shows the blank schematic with "Abrir exemplo REF-1" (PKG-1).
- [ ] Diagnóstico shows "Versão <version>", matching the zip name.
- [ ] No English text in the window, menus, panels, dialogs or messages (UI-1). Only the technical details on the error screen may hold English.

## REF-1 and results

- [ ] "Abrir exemplo REF-1" opens the circuit. Scenarios A, B and C match `docs/reference/ref-1.md` at the displayed precision (CIR-6 to CIR-11).
- [ ] Changing R1 to `100 Ω` updates the results within a second. `abc` in a value field is refused with a pt-BR message and nothing changes (BRG-3).
- [ ] Problemas lists blocking problems with numbers that match the badges on the schematic; removing the ground shows the banner and "Cálculo suspenso".

## Drawing (from a blank project)

- [ ] Projeto → Novo projeto asks before dropping unsaved changes.
- [ ] Every palette type can be placed by dragging and by clicking (CIR-1).
- [ ] Pins connect by dragging; wires follow a component during a drag and end on its pins (UI-2).
- [ ] Rotate (R), delete (Delete) and Esc work on the schematic, and not while typing in a field.
- [ ] Ctrl+Z and Ctrl+Y undo and redo every edit, more than 50 steps back (CIR-2). A whole drag is one step.
- [ ] Zoom −, + and "Ajustar" work; the symbols simplify when zoomed far out.

## Files and autosave

- [ ] Ctrl+S on a new project opens "Salvar projeto"; after saving the title shows "Salvo". Closing and reopening the file restores the same schematic and results (CORE-4).
- [ ] Opening a file that is not a project, or one from a newer version, shows a pt-BR error and keeps the open project (CORE-5).
- [ ] With "Cópia automática" set to `1 min`, an edited project gets a copy in its `history` folder after a minute; an unsaved one gets it in `%LOCALAPPDATA%\LABZ\unsaved\<id>\history` (CORE-9). A copy opens with Abrir projeto….

## Errors and logs

- [ ] Diagnóstico → "Simular erro na interface" shows "Algo deu errado na interface" with "Recarregar a interface" and "Copiar detalhes". A new autosave copy appears at that moment. "Recarregar a interface" brings back the project as it was (PKG-3).
- [ ] `%LOCALAPPDATA%\LABZ\logs\labz-<date>.log` holds only codes such as `app.started`, `project.saved`, `ui.failed` and stack traces: no file names, values, project names or user folder paths (PKG-2). `node tools/log-scan/scan-logs.mjs "$env:LOCALAPPDATA\LABZ\logs"` reports it clean.

## Performance (notebook)

- [ ] PRF-1: Diagnóstico → "Medir latência" on REF-1 and on the 500-component test schematic, three runs each: 95% of round trips under 50 ms, and the interface never freezes.
- [ ] PRF-2: with 500 components, drag, pan and zoom with "Mostrar quadros por segundo" on: 95% of drag frames at 30 fps or more; the schematic, symbols and grid stay visible the whole time.
- [ ] Record the numbers in `docs/decisions/r3-performance.md` and in the pull request.
