# Embedded EmbeddingGemma probe (Windows x64)

From the repository root, run `setup-embeddings.cmd`, then `tests\gemma.cmd`. Setup needs .NET Framework 4.8, Windows PowerShell with local script execution allowed, and Windows `curl.exe`. The x64 Microsoft Visual C++ 2015–2022 runtime is required by ONNX Runtime. No NuGet CLI, .NET SDK, Ollama or credentials are needed.

Setup builds `bin\Vega.Gemma.dll` with Framework `csc.exe`, installs only the needed Windows x64 DLLs beside it, and installs the three verified model artifacts under `bin\Vega.Gemma.model\`. SHA-256 pins cover the input packages and model files. Downloads use NuGet and the pinned [EmbeddingGemma revision](https://huggingface.co/onnx-community/embeddinggemma-300m-ONNX/tree/5090578d9565bb06545b4552f76e6bc2c93e4a66) ([Gemma terms](https://ai.google.dev/gemma/terms)). The inference library does not download anything or launch a process.

Reference `Vega.Gemma.dll` from an x64 .NET Framework 4.8 host and merge the `Unsafe` binding redirect from `embeddings/runtime.config` into the host's `.exe.config`. Deploy the dependencies and model directory beside the host executable. `new Vega.GemmaEncoder()` loads from `AppDomain.CurrentDomain.BaseDirectory`; reuse it and call `Dispose()` when done. `Encode(text, query, token)` returns a unit-length `float[768]`; use `query: true` for queries and `false` for documents. Input is capped at the model's 2048 tokens, including prompt and special tokens. Calls on one encoder are serialized; ONNX inference uses one inter-op thread and at most two intra-op threads. No Vega app integration is included.

## Observed on one 16-logical-CPU Windows host

| Fresh test process and synthetic Spanish inputs | Result |
| --- | ---: |
| Constructor / first encoding | 616–736 / 235–297 ms |
| Warm, 59 UTF-16 units (12 per run), median / max | 159–171 / 161–178 ms |
| Warm, 500 UTF-16 units (12 per run), median / max | 231–268 / 243–301 ms |
| Loaded working set / peak working set / added private memory | 595 / 1,413 / 279 MiB |
| Relevant / unrelated cosine, two examples | .542 / .041; .567 / .118 |

A cosine cutoff of 0.30 separates these four comparisons; this is not production calibration. Warm queries usually fit Vega's existing 300 ms retrieval budget on this host, but one 500-unit query exceeded it and a fresh encoder never fit. Measurements exclude retrieval and indexing work. Disabling the CPU memory arena reduced added private memory from about 1,401 MiB at the cost of higher warm latency; transient working set still peaked at about 1.4 GiB.
