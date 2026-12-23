# Vega Memory · Phase 1
Branch: feat/conversation-memory. Baseline: 7ed5d77.
## Specs
S1 «Memoria conversacional y continuidad entre preguntas.» «toda esta informacion de memoria debería permanacer en local si es posible, para no compartir datos personales.»
S2 «Al iniciar una nueva conversación o salir (recomendado)» «Puedes ocultar y volver a invocar a Vega sin perder el hilo. Añadimos «Nueva conversación» y separamos el contexto al cambiar de motor o modelo.»
## Tasks
T1 S1-S2 · worker · temporary conversation, reset, local request integration and tests · 696f22d (375 lines). RED 12/14 transport, 9/13 overlay; GREEN build and 31/31 tests in 12.9s. Independent reset and preflight probes passed. Review approved. Live engines offline.
## Log
L1 Genial, creo que hemos dado con lo que necesitamos, pues vamos a comenzar con el desarrollo
L2 Al iniciar una nueva conversación o salir (recomendado)
