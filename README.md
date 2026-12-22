# Vega · Singularity

Build the Windows tray app from a command prompt at the repository root:

```bat
build.cmd
bin\Vega.exe
```

Requires 64-bit Windows with .NET Framework 4.8, WPF and System.Speech. No package restore or local server is needed. Exit Vega before rebuilding.

- Right-click the tray icon and choose **Configuración…**. Set the assistant's name and response style, choose **Magnitude** or **Ollama**, and enter the exact model ID for each engine. You can leave an ID blank during download. **Guardar** stores the preferences for your Windows account in `%LOCALAPPDATA%\Vega\settings.xml`; **Cancelar** discards your edits.
- Press **Ctrl + Shift + Space** or click the Vega tray icon to show the overlay. If the shortcut is already taken, use the tray icon.
- Click the microphone to simulate a question or type **¿Qué es el patrón Saga?** and press Enter. The example uses a fixed class answer, not a live model or microphone.
- Press **Esc** to hide Vega. To exit, right-click the tray icon and choose **Salir de Vega**.
