# Vega Memory · Phase 3
Branch: feat/personal-memories. Base: af46508 (phase 2 local only).
## Specs
S1 «Recuerdos personales explícitos y gestión de recuerdos.» «toda esta informacion de memoria debería permanacer en local si es posible, para no compartir datos personales.»
S2 «Vega, recuerda que…» «Confirmar cada recuerdo (recomendado)» «Vega te muestra el texto antes de guardarlo. La orden se procesa localmente y no se envía al modelo.»
S3 «Al activar «Usar recuerdos» en Configuración» «Desactivado por defecto. Al activarlo, el motor local recibe los recuerdos en las consultas, incluso en hilos nuevos.»
S4 «Conservar el borrador sin repetirlo (recomendado)» «Dejar el texto solo en el campo de entrada y mostrar el error. Evita perder preguntas como «Traduce: recuerda que…». «Vega, recuerda que…» y las órdenes reconocidas siguen siendo locales.»
## Tasks
T1 S1 · worker · protected store and management · f0b2a8f + d39507b (69e667d..d39507b). 9/9, malformed key recheck passed, review-3f5a4f60f6ffad28 approved.
T2 S3 · worker · opt-in preference and transport · 69e667d (137 lines). RED missing API → GREEN 9 settings, 17 transport, 22 overlay tests; build passed.
T3 S1-S4 · worker · confirm locally and integrate · d39507b..c8c9343 (6d197f3, 94550d4, dc0c8e4, c8c9343). Build and 70/70 passed. Independent checks confirmed S4, punctuation and fallback identity; rejection preserved both databases. Review-dca8ad6b9fdd8ac9 approved after correction. Excludes fix/history-preview.
## Log
L1 Bien, publicamos esta rama y continuamos con la fase 3
L2 Confirmar cada recuerdo (recomendado)
L3 Al activar «Usar recuerdos» en Configuración
L4 Phase 2 publication blocked by review-f4c24fe4171f49ef, native_stop_required. Keep phase 3 separate.
L5 Vale, vamos a solucionar ambas fases antes de continuar con la fase 4
L6 Conservar el borrador sin repetirlo (recomendado)
