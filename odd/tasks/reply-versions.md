# Vega · Reply versions
Branch: feat/reply-versions · local only
## Specs
S1 «Regenerar respuestas: solicitar otra respuesta sin volver a escribir la pregunta.» «Solo la última (recomendado)» «La versión seleccionada será la que use Vega al continuar. Las preguntas anteriores no cambian.»
S2 «un selector de versiones **‹ 1/3 ›**, para poder comparar las distintas respuestas generadas sin perder las anteriores.»
S3 «Recuperar solo la elegida (recomendado)» «Puedes comparar alternativas durante la sesión. En el historial queda una sola respuesta por pregunta.»
S4 «Guardar primero Markdown y copia en un commit local» «Crear una rama de trabajo y dejar una base clara antes de implementar las versiones. No publicar nada.»
## Tasks
T1 S3 · Guarded replacement and search consistency for the saved last turn · done · abdaadb
T2 S1–S4 · Native regeneration, selection and context with history integration · done · f3fec1c
## Log
L1 Vale, continuamos
L2 Solo la última (recomendado)
L3 Recuperar solo la elegida (recomendado)
L4 Guardar primero Markdown y copia en un commit local
L5 Baseline 1584aeb: Markdown and copy together per user choice, 965 authored changed lines, before reply versions. No publication.
L6 T1 abdaadb: 325 lines. RED 25 baseline passed, 6 new failures; GREEN history 16, vector 8, semantic 7. Independent rejection and rollback probe passed. Review approved.
L7 T2 f3fec1c: 791 lines for integrated UI, context and regression coverage. RED 100/102; GREEN 102/102. Independent conflict/opt-out probes 2/2; native review approved. Local bin/Vega.exe rebuilt; no publication.
