# Vega · Singularity

Build the Windows tray app from a command prompt at the repository root:

```bat
build.cmd
bin\Vega.exe
```

Requires 64-bit Windows with .NET Framework 4.8, WPF and System.Speech. No package restore is needed. Exit Vega before rebuilding.

## Set up local chat

Start Magnitude or Ollama and download a local chat model. Vega does not install models or switch engines automatically. To find the ID, check `data[].id` at `http://127.0.0.1:10100/inference/v1/models` for Magnitude or run `ollama list` for Ollama. An empty list means no model is available yet.

- Right-click the tray icon and choose **Configuración…**. Set the assistant's name and response style, choose **Magnitude** or **Ollama**, and enter the exact model ID for each engine. You can leave an ID blank during download. **Guardar** stores the preferences for your Windows account in `%LOCALAPPDATA%\Vega\settings.xml`; **Cancelar** discards your edits.
- Press **Ctrl + Shift + Space** or click the Vega tray icon to show the overlay. If the shortcut is already taken, use the tray icon.
- Type a question and press **Enter**. Each request sends your configured identity and current question to the selected engine. Answers stream into the overlay. Voice input is not supported.
- Press **Esc** to hide Vega. To exit, right-click the tray icon and choose **Salir de Vega**.

Vega connects to loopback only (Magnitude `10100/inference/v1`, Ollama `11434/v1`). Use a trusted local server and a downloaded model, not a cloud alias. Before sending a question to Ollama, Vega sends just the model ID to `/api/show` and stops if the metadata indicates a remote model or cannot confirm a local one. Vega rejects explicit `:cloud` and `-cloud` suffixes. The first request can take longer while the engine loads the model. Use **Detener** to cancel, or **Esc** to cancel and hide the window.
