# Windows regression checklist

Run this on Windows 10 or 11 before a release, on the zip that CI published (`LABZ-<version>-win-x64.zip`), on a machine with only the .NET 10 Desktop Runtime and the WebView2 Runtime (no SDK). Plug in the charger and choose "Melhor desempenho" for the timing checks. UI text is quoted in pt-BR, as it appears in the app.

Mark each line pass or fail, and note the version from the bottom of the Diagnóstico menu.

## Start

- [ ] The zip unzips and `Labz.Host.exe` starts with no console window. The first screen says "Conectando ao núcleo…" and then shows the blank schematic with "Abrir exemplo REF-1" (PKG-1).
- [ ] Diagnóstico shows "Versão <version>", matching the zip name.
- [ ] No English text in the window, menus, panels, dialogs or messages (UI-1). Only the technical details on the error screen may hold English.

## REF-1 and results

- [ ] "Abrir exemplo REF-1" opens the circuit. Scenarios A, B and C match `docs/reference/ref-1.md` at the displayed precision (CIR-6 to CIR-11).
- [ ] REF-1: choosing a scenario (Noite, Dia só carga, Dia com carga) sets S1 and S2, and one Desfazer brings both back. A new project with two switches S1 and S2 shows no scenario selector (PR15-P3-11).
- [ ] Changing R1 to `100 Ω` updates the results within a second. `abc` in a value field is refused with a pt-BR message and nothing changes (BRG-3).
- [ ] Problemas lists blocking problems with numbers that match the badges on the schematic; removing the ground shows the banner and "Cálculo suspenso".

## Drawing (from a blank project)

- [ ] Projeto → Novo projeto asks before dropping unsaved changes.
- [ ] Every palette type can be placed by dragging and by clicking (CIR-1).
- [ ] Pins connect by dragging; wires follow a component during a drag and end on its pins (UI-2).
- [ ] Rotate (R), delete (Delete) and Esc work on the schematic, and not while typing in a field.
- [ ] Ctrl+Z and Ctrl+Y undo and redo every edit, more than 50 steps back (CIR-2). A whole drag is one step.
- [ ] Zoom −, + and "Ajustar" work; the symbols simplify when zoomed far out.
- [ ] REF-1: the wire from the + of PV1 to S1 goes round below the panel instead of running through it and over its − pin; no wire runs through a symbol that is not one of its ends (PR17-P3-5).
- [ ] Open REF-1 (Abrir exemplo): once Resultados fills in, the whole drawing shows, the last row of LEDs and its labels included. The same after resizing the window, as long as you did not zoom or pan (PR15-P3-3).

## Painéis redimensionáveis (UX-RESIZE)

- [ ] Drag the border of Componentes (left), Propriedades/Assistente (right), Resultados and Simulação (bottom) with the mouse: the cursor shows the resize arrows, the border lights up, no text gets selected, and the schematic fills the rest without going blank or losing the selection.
- [ ] Each panel stops at its limits: left 180–420 px, right 260–560 px, a dock between 120 px and 70% of the window; the schematic keeps at least 320 × 200 px, also after making the window small.
- [ ] Close and reopen LABZ: every size comes back. Resultados and Simulação remember their own heights.
- [ ] Double-click a border: that panel goes back to its default size.
- [ ] Tab to a border: the arrows move it 16 px, Shift + arrows 64 px, Home resets it.
- [ ] After a resize the drawing refits, unless you zoomed or panned since the last fit; it never refits during the drag.
- [ ] With 500 components, a panel drag stays smooth (PRF-2 numbers hold).

## Files and autosave

- [ ] Ctrl+S on a new project opens "Salvar projeto"; after saving the title shows "Salvo". Closing and reopening the file restores the same schematic and results (CORE-4).
- [ ] Opening a file that is not a project, or one from a newer version, shows a pt-BR error and keeps the open project (CORE-5).
- [ ] With "Cópia automática" set to `1 min`, an edited project gets a copy in its `history` folder after a minute; an unsaved one gets it in `%LOCALAPPDATA%\LABZ\unsaved\<id>\history` (CORE-9). A copy opens with Abrir projeto….

## Errors and logs

- [ ] Diagnóstico → "Simular erro na interface" shows "Algo deu errado na interface" with "Recarregar a interface" and "Copiar detalhes". A new autosave copy appears at that moment. "Recarregar a interface" brings back the project as it was (PKG-3).
- [ ] `%LOCALAPPDATA%\LABZ\logs\labz-<date>.log` holds only codes such as `app.started`, `project.saved`, `ui.failed` and stack traces: no file names, values, project names or user folder paths (PKG-2). `node tools/log-scan/scan-logs.mjs "$env:LOCALAPPDATA\LABZ\logs"` reports it clean.

## Simulação (ngspice)

- [ ] The package has `native/ngspice/x64/ngspice.dll` (with `sndfile.dll`, `samplerate.dll`, `libomp140.x86_64.dll`) and `licenses/ngspice/` (SIM-2).
- [ ] The zip has no `*.xml`, no `Microsoft.Web.WebView2.WinForms.dll` and one `WebView2Loader.dll`, next to `Labz.Host.exe`; the app starts and shows the editor (PR15-P3-8).
- [ ] The package has `licenses/THIRD-PARTY-NOTICES.txt`, naming React, @xyflow, d3, zustand, uPlot, JsonSchema.Net, Humanizer and WebView2 with their licence texts (PR15-P2-3).
- [ ] REF-1 scenario A (S1 open), Simulação → `.ac` from PV1 to N10AB: no plot, the message "A fonte PV1 está desligada do circuito…" and the log. Scenario B to N_BAT: a flat plot of at least 6 dB with "O circuito não tem capacitor nem indutor…" (UX-AC).
- [ ] REF-1, Simulação → Ponto de operação → Simular: each value shows ngspice and motor, within 3% in A and C and 0.5% in B (SIM-3).
- [ ] REF-1 A, Varredura CC of BAT1 from `9 V` to `13 V` in `10 mV`: the load current rises smoothly from 9 V to 10 V and then follows (V − 9)/15,1 (SIM-6).
- [ ] Same sweep: each plot shows only a few main curves at first (V(N_BAT), I(BAT1), I(PV1), the first LED, the load), the legend lists every curve with a checkbox, "Mostrar todos" plots them all, "Só os principais" goes back, and typing "R1" in the filter box leaves the matching curves. A curve keeps its colour throughout (UX-DC).
- [ ] RC low-pass (R = `1 kΩ`, C = `100 nF`), Resposta em frequência from `10 Hz` to `100 kHz`, `100` points per decade, output on the capacitor node: fc reads about 1,592 kHz, with −3,01 dB and −45° (SIM-5). The Bode plots look right: log frequency axis, readable tick labels, gain above phase.
- [ ] RC (R = `1 kΩ`, C = `1000 µF`), Transitório with Passo `1 ms` and Fim `5 s`: V(OUT) reaches about 7,585 V at 1 s and 11,92 V at 5 s (SIM-4).
- [ ] A long Transitório: Diagnóstico → "Gerar esquema de teste (500 componentes)", then Transitório with Passo `1 ms` and Fim `150 s` (it runs for more than ten seconds). The progress bar moves, the schematic can still be dragged, and Cancelar stops it within a second. The project and its save state are unchanged (SIM-7).
- [ ] `abc` as Passo is refused with a pt-BR message. A circuit ngspice cannot solve (two capacitors in series, no DC path) shows "Erro na simulação: …", and "Ver log do ngspice" shows the raw log (SIM-8).
- [ ] With `ngspice.dll` renamed, Simular shows the pt-BR message that ngspice is missing, and Resultados still updates after an edit (SIM-2). Rename it back.

## Assistente (Grok)

These need Sérgio's xAI key and the internet. Nobody else handles the key.

- [ ] In Configurações, paste the xAI key and click "Gravar chave". The field empties and the status reads "Chave gravada nesta conta do Windows.". The key is not in `%LOCALAPPDATA%\LABZ\logs`, `settings.json`, any `.labz.json` or the repository, and `assistant.credential` is not readable text (AI-1). `node tools/log-scan/scan-logs.mjs "$env:LOCALAPPDATA\LABZ\logs"` reports it clean.
- [ ] AI-9: in Assistente → "Ideia → circuito", send "um painel solar de 18 V carregando uma bateria de 12 V que alimenta uma fita de LEDs com resistor". The proposal is equivalent to REF-1. Accept it, change only values to match REF-1, and it passes CIR-5 (results) and SIM-3 (Ponto de operação within 3% in A and C, 0.5% in B).
- [ ] Paste a key with a line break or an accented letter in the middle and click "Gravar chave": it reads "A chave tem caracteres inválidos. Cole só a chave da xAI." and the status keeps its old key source. Spaces or a line break around a pasted key are dropped (PR17-P3-2).
- [ ] AI-9 with a long idea (for example 30 strings of LEDs): the accepted circuit fits in at most 8 columns and no wire runs through a symbol (PR17-P3-5).
- [ ] On REF-1, ask "Pergunta sobre o projeto" about a result (for example, why R1 heats up). The numbers in the answer show the engine result they came from; any number that does not match within 0.5% reads "não verificado", and so does a number with a unit LABZ does not know, such as "12 kg" (PR17-P3-3).
- [ ] Accept a change proposal: the value changes as one undo step, results update, and the history lists it with source Grok. Ask again and reject: the project and its save state stay as they were (AI-7). Accept a change, then Desfazer: the value and the Grok history entry both go away, and a save no longer mentions the new value (PR17-P3-4).
- [ ] Offline: with Wi-Fi off, and again with the key removed ("Apagar chave gravada" and no `XAI_API_KEY`), sending shows a pt-BR status, and drawing, results and Simulação keep working (AI-8).

## Performance (notebook)

- [ ] PRF-1: Diagnóstico → "Medir latência" on REF-1 and on the 500-component test schematic, three runs each: 95% of round trips under 50 ms, and the interface never freezes.
- [ ] PRF-2: with 500 components, drag, pan and zoom with "Mostrar quadros por segundo" on: 95% of drag frames at 30 fps or more; the schematic, symbols and grid stay visible the whole time.
- [ ] Repeat PRF-1 and PRF-2 with the Simulação screen open and a `.dc` plot of REF-1 on it (BRG-5).
- [ ] Record the numbers in `docs/decisions/r3-performance.md` and in the pull request.
