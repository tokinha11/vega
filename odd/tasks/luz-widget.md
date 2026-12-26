# Vega · Luz
Native Windows design handoff · feat/luz-widget

## Specs
S1. “Implement the design artboard design/vega-invocacion/01-luz.html” “Implement it in the project's real stack. Use the artboard as the visual spec: map its parts to the project's existing components and styles, and do not copy the artboard HTML verbatim.”
S2. “El escritorio queda libre. Pulsa el orbe para escribir.” “al invocarlo quiero que se sitúe en la esquina inferior derecha de la pantalla” “debemos poder moverlo por toda la pantalla”
S3. “Real selection with local OCR” “Let me select a screen region or text, preview it, and send only extracted text to the local model. No image analysis.”
S4. “This handoff itself commits nothing.”

## Tasks
T1 · S1–S3 · Native orb, draggable widget and local selection · parallel workers · done · 9abfeda, cb0c4ef, 328661f
T2 · S1–S4 · Integrate reviewed context, verify and hand off · parent · done · 328661f

## Log
L1. Implement the design artboard design/vega-invocacion/01-luz.html

Artboard: design/vega-invocacion/01-luz.html
Title: Luz · Solo el núcleo
Tradeoff: El escritorio queda libre. Pulsa el orbe para escribir.

Implement it in the project's real stack. Use the artboard as the visual spec: map its parts to the project's existing components and styles, and do not copy the artboard HTML verbatim.

Report progress with the gentle_design tool: action "handoff", target "vega-invocacion/01-luz.html", status "in_progress" when you start; status "implemented" when it is done, with previewUrl set to the running app's loopback URL (localhost, 127.0.0.1 or [::1]) when one is running, so the canvas can compare it with the artboard.
This design is not linked to an ODD feature document: size it under the project's ODD rules as usual.
This handoff itself commits nothing.
L2. Real selection with local OCR. Windows reports es-ES available. No server preview for WPF.
L3. T1: overlay RED 42/43 then 44/45, GREEN 45/45. OCR 5/6→6/6 whitespace validation. Local chat CS1501→24/24. Search 2/2. build.cmd 0. Native 136×117 lower-right orb and panel inspected, region picker Escape restores panel. Visual artwork checked manually (no deterministic RED).
L4. T2: single-use isolation RED 45/46→GREEN 46/46. Build plus four suites 34.6 s. Independent verifier ran synthetic OCR 6/6 and inspected isolation; keyboard advisory addressed (RED 6/7→GREEN 7/7). Final rebuild with OCR 7, overlay 46, search-window 2 passed in 21.7 s; chat 24 unchanged. Final launch verified. No live pixel capture, physical drag or mixed-DPI verification. Native review assessment unavailable (untracked files). No commits.
L5. Fusiona lo cambios con main y publicalos
L6. Post-handoff delivery: single fast-forward to main. Native rendering (9abfeda), reviewed Windows OCR (cb0c4ef), and the widget with one-turn chat context (328661f) are separate work units. 2,098 changed lines including replacement of the prior renderer and interaction tests. No prototype files or generated binaries included.
