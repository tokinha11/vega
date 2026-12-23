# Vega Memory · Phase 2
Branch: feat/persistent-history. Baseline: bcee89a.
## Specs
S1 «Historial persistente local con SQLite» «toda esta informacion de memoria debería permanacer en local si es posible, para no compartir datos personales.»
S2 «Al activar «Guardar historial» (recomendado)» «Por defecto solo usa RAM. Al activar la opción, guarda los siguientes intercambios completados.»
S3 «Abrir un hilo vacío y permitir retomar otro (recomendado)» «Puedes consultar el historial y elegir un hilo. Nada anterior se envía al modelo automáticamente.»
S4 «Hasta que las borre manualmente» «Mantiene los hilos hasta que decidas eliminarlos desde el historial.»
## Tasks
T1 S1,S4 · worker · protected per-user store · 3d17463 (547 lines), 707754a (66 lines). RED 1/5 then 5/7 → GREEN 7/7 incl. crash recovery. Independent deletion and DPAPI probes passed; review approved.
T2 S2 · worker · opt-in preference · 3f54457 (91 lines). RED missing setting → GREEN 7/7, build and 390×510 render passed.
T3 S1-S4 · worker · connect thread history, browse, resume and delete · 3eac115 + c95049d (690 net diff lines). RED 13/16, then 20/22 → GREEN 50/50 suite (18.16s). Opt-out detaches append target, not turn provenance. Independent deletion probe and WPF confirmation passed. Review approved; external deletion does not invalidate other processes' RAM.
T4 S1,S3,S4 · worker · isolate unreadable previews on fix/history-preview · af4e21f plus b07e309 for empty previews. 53/53 tests passed.
## Log
L1 Todos los cambios revisados y aprovados podemos juntarlos a la rama main y publicarlos en el repositorio principal, y ahora continuamos con la siguiente fase.
L2 Al activar «Guardar historial» (recomendado)
L3 Abrir un hilo vacío y permitir retomar otro (recomendado)
L4 Hasta que las borre manualmente
L5 Phase 1 published to origin/main at bcee89a. Phase 2 remains local at af46508. Publication blocked: delivery review-f4c24fe4171f49ef terminal native_stop_required, unknown_causality R3-001, corroborated R4-001 (one unreadable preview blocks thread listing); requires maintainer inspection. No push or merge.
L6 Vale, vamos a solucionar ambas fases antes de continuar con la fase 4
L7 Corrected phase 2 approved in review-9624b1b46cf4fd43 and published to origin/main at b07e309; L5 applies only to the earlier candidate.
