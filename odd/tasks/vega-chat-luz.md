# Vega · Luz floating chat
Native WPF handoff · no commits.
## Specs
S1 Implement the design artboard design/vega-chat/01-luz.html
S2 Implement it in the project's real stack. Use the artboard as the visual spec: map its parts to the project's existing components and styles, and do not copy the artboard HTML verbatim.
S3 Report progress with the gentle_design tool: action "handoff", target "vega-chat/01-luz.html", status "in_progress" when you start; status "implemented" when it is done, with previewUrl set to the running app's loopback URL (localhost, 127.0.0.1 or [::1]) when one is running, so the canvas can compare it with the artboard.
S4 This handoff itself commits nothing.
## Tasks
T1 S1-S2,S4 · WPF chat composition and interactions, tests and docs · done · no commit
T2 S1-S4 · Verify native UI and report handoff · done · no commit
## Log
L1 Implement the design artboard design/vega-chat/01-luz.html

Artboard: design/vega-chat/01-luz.html
Title: Luz · Chat flotante
Tradeoff: La conversación ocupa el primer plano; al minimizar, el orbe conserva un acceso directo sin ocupar sitio en la ventana.

Implement it in the project's real stack. Use the artboard as the visual spec: map its parts to the project's existing components and styles, and do not copy the artboard HTML verbatim.

Report progress with the gentle_design tool: action "handoff", target "vega-chat/01-luz.html", status "in_progress" when you start; status "implemented" when it is done, with previewUrl set to the running app's loopback URL (localhost, 127.0.0.1 or [::1]) when one is running, so the canvas can compare it with the artboard.
This design is not linked to an ODD feature document: size it under the project's ODD rules as usual.
This handoff itself commits nothing.
L2 T1: 73 baseline; RED 72/76, GREEN 76/76 and isolated production build. T2: native preview showed the Luz chat, demo draft and orb minimize/restore. No commit.
L3 T2: 77/77 and isolated build passed; native preview, independent verification and review completed. Canvas marked implemented. No commits.
