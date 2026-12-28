# Vega Memory · Phase 5
Branch: feat/semantic-memory. Base: 4e8c956.
## Specs
S1 «Fase 5 — Búsqueda semántica local.» «Modelo local con Ollama o Magnitude, siempre que esta opción no consuma demasiados recursos y nos de como resultado que Vega trabaje mas lento»
S2 «Recuerdos e historial guardado» «También busca en conversaciones anteriores, que pueden incluir datos que no quisiste guardar como recuerdos.»
S3 «Ambas modalidades» «Permite consultar resultados manualmente y activar por separado la selección automática.»
S4 «Priorizar la rapidez (recomendado)» «Esperar como máximo 300 ms por la búsqueda. Si no termina, responder sin contexto recuperado y avisar. La primera consulta en frío puede perder resultados.»
## Tasks
T1 S1 · worker · local embedding transport and ranking · deae7b3 + 9b239de (slice 0b1adb9..9b239de, 23/23, review-73ca8373f4b6b459 approved)
T2 S2 · worker · bounded local source reading · 0b1adb9 (12/12 history tests)
T3 S1-S3 · worker · model selection and separate opt-in · 0fec4e5 (11/11 settings, 33/33 overlay)
T4 S1-S3 · worker · shared ranking and manual search · 6aa17ad + 470d62f (4/4 semantic, 4/4 WPF probes, review-8a161aaf0de8bc8e approved)
T5 S1-S4 · worker · automatic retrieval and latency cap · 3be8678 + 6a551cd; REG-001 fixed in 98f0072 + c62c947 (3964997..c62c947, review-0c1d81bbaac176e0 approved, overlay 41/41, independent scenarios 2/5 → 5/5). Embedded integration tracked in embedded-embeddings.md.
## Log
L1 Fusiona y publica la rama y pasemos a la fase 5
L2 Recuerdos e historial guardado
L3 Ambas modalidades
L4 Modelo local con Ollama o Magnitude, siempre que esta opción no consuma demasiados recursos y nos de como resultado que Vega trabaje mas lento
L5 Priorizar la rapidez (recomendado)
L6 Vale, terminemos de revisar y publicar la fase 5
L7 Autorizar la liberación de este expediente
L8 review-9cb6745533b72890 disposition committed. Rejection preserved; recheck engine changes with no matches and preserve timeout behavior.
L9 Published 20 commits, 4e8c956..c62c947; git ls-remote confirmed c62c94736694b7090d7f8a04a1f3736f5f7fa0a5 on origin/main. Ten suites passed.
