# Edit the last sent message
Branch: feat/edit-last-message. Forecast: 500 authored lines; slices T1 | T2; ask-on-risk.

## Specs
S1. «Vamos con la siguiente mejora, edición de mensajes enviados.»
S2. «Solo el último mensaje (recomendado)» — «Al confirmar, Vega genera una nueva respuesta. Si falla o cancelas, conserva el intercambio original.»

## Tasks
- T1 [in progress] S1–S2 | worker: atomic last exchange history replacement and tests | commit pending
- T2 [pending] S1–S2 | worker: chat editing and regeneration, tests and docs | commit pending

## Log
L1. Vamos con la siguiente mejora, edición de mensajes enviados.
L2. Solo el último mensaje (recomendado)
