# Local EmbeddingGemma search (Windows x64)

From the repository root, run `setup-embeddings.cmd` to install the optional embedding model, then `build.cmd` to build Vega and deploy its runtime binding redirect. `tests\gemma.cmd` is an optional inference check using synthetic data. Setup needs .NET Framework 4.8, Windows PowerShell with local script execution allowed, and Windows `curl.exe`. The x64 Microsoft Visual C++ 2015–2022 runtime is required by ONNX Runtime. No NuGet CLI, .NET SDK, Ollama or credentials are needed.

Setup builds `bin\Vega.Gemma.dll` with Framework `csc.exe`, installs only the needed Windows x64 DLLs beside it, and installs the three verified model artifacts under `bin\Vega.Gemma.model\`. SHA-256 pins cover the input packages and model files. Downloads use NuGet and the pinned [EmbeddingGemma revision](https://huggingface.co/onnx-community/embeddinggemma-300m-ONNX/tree/5090578d9565bb06545b4552f76e6bc2c93e4a66) ([Gemma terms](https://ai.google.dev/gemma/terms)). The inference library does not download anything or launch a process.

Run `bin\Vega.exe`. Under **Configuración… → Búsqueda semántica**, check **Usar EmbeddingGemma local (CPU)** and choose **Guardar**. This applies to **Buscar en memoria…** and, if separately enabled, **Activar búsqueda automática**. It does not change the chat engine: Magnitude chat needs no Ollama in this configuration. If the embedding model cannot load, Vega does not switch to Ollama. To use Ollama embeddings again, uncheck the option, enter the ID of an installed Ollama embedding model and save.

- **Manual:** searches all saved memories and turns, returning up to 5 matches.
- **Automatic:** searches all saved memories and only the latest 16 saved turns, returning up to 3 matches. The 300 ms retrieval deadline still applies; if retrieval is too slow, chat continues without retrieved context.
- Both use a cosine threshold of 0.30. A search encodes only the query and compares it with available indexed vectors.

Selecting EmbeddingGemma opts into background indexing of saved memories and history, even if automatic search is off. Upgrading alone does not start indexing. Vega fills missing vectors incrementally and reuses valid ones across launches. SQLite triggers invalidate vectors on source edits and remove them on source deletion, including turns deleted with a history thread. Vega indexes changed rows again when the embedded indexer runs. Vectors are protected with Windows DPAPI for the current user inside the existing SQLite databases. Deselecting EmbeddingGemma stops its background work; valid indexed vectors are retained for reuse.

The encoder runs only on CPU, with one inter-op thread and at most two intra-op threads. Model load and initial indexing can use noticeable CPU and memory. Input is capped at the model's 2048 tokens, including its prompt and special tokens.

## Observed on one 16-logical-CPU Windows host

| Fresh test process and synthetic Spanish inputs | Result |
| --- | ---: |
| Constructor / first encoding | 616–736 / 235–297 ms |
| Warm, 59 UTF-16 units (12 per run), median / max | 159–171 / 161–178 ms |
| Warm, 500 UTF-16 units (12 per run), median / max | 231–268 / 243–301 ms |
| Loaded working set / peak working set / added private memory | 595 / 1,413 / 279 MiB |
| Relevant / unrelated cosine, two examples | .542 / .041; .567 / .118 |

A cosine cutoff of 0.30 separates these four comparisons; this is not production calibration. Warm queries usually fit Vega's existing 300 ms retrieval budget on this host, but one 500-unit query exceeded it and a fresh encoder never fit. Measurements exclude retrieval and indexing work. Disabling the CPU memory arena reduced added private memory from about 1,401 MiB at the cost of higher warm latency; transient working set still peaked at about 1.4 GiB.
