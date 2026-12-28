# Vega · Embedded semantic memory
Branch: feat/semantic-memory. Base: 6a551cd. Original semantic-memory T5 disposition recorded at L5.
## Specs
S1 «Nos quedamos entonces con la recomendación final que me propones, podemos pasar a implementarla» «Chat: Magnitude.» «Embeddings: EmbeddingGemma integrado mediante ONNX Runtime, si confirmamos su compatibilidad.» «Procesamiento de embeddings: CPU.» «Dependencia de Ollama: ninguna para esta configuración.»
S2 «Almacenamiento: SQLite + DPAPI.» «Indexación: incremental, sin recalcular recuerdos existentes.» «Al guardar un recuerdo, generar su vector.» «Al modificarlo, actualizar su vector.» «Al eliminarlo, eliminar también su vector.»
S3 «Al realizar una consulta, generar únicamente el vector de la pregunta.» «Compararlo matemáticamente con los vectores almacenados.» «Recuerdos e historial guardado» «Ambas modalidades»
S4 «siempre que esta opción no consuma demasiados recursos y nos de como resultado que Vega trabaje mas lento» «Priorizar la rapidez (recomendado)»
## Tasks
T1 S1,S4 · worker · verify embedded CPU inference and measure on synthetic Spanish inputs · 7c66d66 (434 lines, 5/5, warm median 162/233 ms short/long, review-d2bc217922a75853 approved)
T2 S2,S3 · worker · encrypted incremental local index · 5056838 (482 lines, 7/7 plus 2 rollback probes, review-9e4cc918a5b65998 approved)
T3 S1-S4 · worker · embedded service, mutation events, query-only ranking · 387e215 + 34969d2 + 09dc179 (12/12 service tests; review-9afcc957dee6199a approved after R3-001 correction).
T4 S1-S4 · worker · configure and wire both search modes and host deployment · 09dc179..3964997 (04bd292, 1c6050b, 463071b, 94e34d0, 3964997). Search window 2/2; independent deployment and confirmation passed. review-882e5590a68637b4 approved.
T5 S1 · worker · prevent legacy model text from opting into indexing · 463071b (13/13 settings, 4/4 independent upgrade probes; review-a3c55066ab02116c approved)
## Log
L1 Nos quedamos entonces con la recomendación final que me propones, podemos pasar a implementarla
L2 Earlier phase 5 T5 remains blocked on REG-001; no release or repair authorized.
L3 Vale, terminemos de revisar y publicar la fase 5
L4 Autorizar la liberación de este expediente
L5 Disposition committed for review-9cb6745533b72890; rejection preserved. REG-001 requires a new fix and review.
L6 Independent upgrade probe: legacy Ollama text vega://embeddinggemma enables indexing in 04bd292, contradicting README.md:41.
L7 Autorizar solo esta liberación
L8 review-0c511fd11b67de59 disposition committed. New integration slice 09dc179..94e34d0 includes permanent draft and confirmation regression.
L9 Corrected in 3964997. Published with phase 5; origin/main verified at c62c94736694b7090d7f8a04a1f3736f5f7fa0a5.
