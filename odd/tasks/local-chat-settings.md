# Vega · Local chat and settings
Branch: feat/local-chat-settings. Windows WPF, C# 5.
## Specs
S1 «A mi tambien me entusiasma la idea de que tenga una identidad propia, de hecho sería prometedor poder incorporar un apartado de configuración, donde se puedan elegir algunas que otras opciones tanto de identidad como de configuración, por si en un futuro lanzamos vega para otros usuarios.»
S2 «En esa configuración tambien debemos poder elegir darle cerebro con Ollama, y no solamente con Magnitude.»
S3 «Perfecto, pues continuemos mientras se descarga.» (accepted local chat integration replacing simulated answers)
## Tasks
T1 S1-S2 · worker · per-user identity and engine settings · f0cfc21 (415 lines; RED 3 failed → GREEN 4 passed; build OK)
T2 S2-S3 · worker · local chat transport · daa3a62 (504 lines) + 560d9c2 (175 lines, Ollama model preflight). 12/12 passed, approved. Warm Mistral IQ2 returned Vega in 2.61s after cold timeout. Ollama tested with fixtures.
T3 S1-S3 · worker · connect overlay and verify · 3e39b55 (576 lines including WPF tests). Geometry RED 6/8 → GREEN 8/8; independent hit testing passed. Full build + 24 tests passed (8.5s suite); review approved.
## Log
L1 Perfecto, pues continuemos mientras se descarga. A mi tambien me entusiasma la idea de que tenga una identidad propia, de hecho sería prometedor poder incorporar un apartado de configuración, donde se puedan elegir algunas que otras opciones tanto de identidad como de configuración, por si en un futuro lanzamos vega para otros usuarios. En esa configuración tambien debemos poder elegir darle cerebro con Ollama, y no solamente con Magnitude.
