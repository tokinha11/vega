# Vega · Luz

Build the Windows tray app from a command prompt at the repository root:

```bat
build.cmd
bin\Vega.exe
```

Requires 64-bit Windows with .NET Framework 4.8, WPF and System.Speech. No package restore is needed. Exit Vega before rebuilding.

## Set up offline dictation

On x64 Windows, run `setup-dictation.cmd` from a local checkout. Setup needs internet access, Windows PowerShell, and Windows' `curl.exe`. The launcher uses `RemoteSigned` for its PowerShell process only: an unsigned local script can run, but a script marked as downloaded may require a trusted signature or explicit unblocking after verification. Group Policy takes precedence; ask your administrator if it blocks setup. The Whisper executable needs the Microsoft Visual C++ 2015–2022 x64 Redistributable; setup does not install it or change system settings.

Setup verifies the [whisper.cpp v1.9.2 Windows CPU release](https://github.com/ggml-org/whisper.cpp/releases/tag/v1.9.2) ZIP against its GitHub asset SHA-256 and the [multilingual base model](https://huggingface.co/ggerganov/whisper.cpp/blob/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-base.bin) against its pinned LFS SHA-256. It places only the CLI, its native libraries and the model in `bin\Whisper` (about 150 MB). Setup refuses to overwrite a different file; move a conflicting copy out of `bin\Whisper` before rerunning. Vega never downloads or updates these files at runtime.

The local transcriber detects the spoken language (including Spanish and English) and returns text without translation. It takes up to two minutes of 16 kHz, mono, signed 16-bit PCM, sends WAV to the CLI in memory and does not save audio or transcripts. Transcription itself has a two-minute deadline. Run `tests\whisper.cmd` to test the adapter without an installed model or a microphone.

## Set up local chat

Start Magnitude or Ollama and download a local chat model. Vega does not install models or switch engines automatically. To find the ID, check `data[].id` at `http://127.0.0.1:10100/inference/v1/models` for Magnitude or run `ollama list` for Ollama. An empty list means no model is available yet.

- Right-click the tray icon and choose **Configuración…**. Set the assistant's name and response style, choose **Magnitude** or **Ollama**, and enter the exact model ID for each engine. You can leave an ID blank during download. **Guardar** stores the preferences for your Windows account in `%LOCALAPPDATA%\Vega\settings.xml`; **Cancelar** discards your edits.
### Use the floating chat

- Press **Ctrl + Shift + Space** to open the chat with the cursor in the composer. If the shortcut is already taken, click the Vega tray icon and then the orb. On startup and from the tray, Vega shows the orb without automatically opening the chat.
- The chat starts empty. Press **Enter** to send a question or **Mayús + Enter** (Shift + Enter) to add a line. The composer grows as you type, then shows a vertical scrollbar when the draft no longer fits. Vega streams the reply into the conversation and can read completed replies with an installed Spanish Windows voice. Use the speaker beside a reply to replay it or stop reading.
- To dictate in Spanish or English, [set up offline dictation](#set-up-offline-dictation), then click the mic immediately left of **Enviar pregunta** or press **F8** while the chat is open. The waveform and timer show that Vega is recording. Click **Detener dictado** or press **F8** again to transcribe locally. You can keep editing the draft while Vega records or transcribes, but **Enter** won't send it until dictation ends. The transcript is appended to the current draft; review it and send it yourself. Audio is not saved. If Vega can't open the microphone, check the device and Windows microphone permissions.
- The conversation follows new reply text while you’re at the bottom. Scroll up to read older messages without being pulled back down by new text or notices. Choose **Ir al final** to jump back and resume following. Sending a new question or resuming a saved thread opens at the bottom.
- Use **Minimizar al orbe** to fold the chat without losing your draft or reading position. **Maximizar** uses the available space on the orb's monitor while keeping the orb reachable; **Restaurar tamaño** returns to the previous size without saving over it. **Cerrar (Esc)** hides Vega.
- Click the orb to open or fold the question panel. Drag it to any monitor, or focus it and press an arrow again at the edge to move to the next monitor in that direction. The panel opens on the orb's monitor. The orb starts at 100% opacity whenever Vega appears and brightens again when you bring the pointer near or interact with it. It fades to 40% only after 15 uninterrupted seconds with the pointer away, the panel closed, and Vega not busy. The panel itself never dims. If Windows animations are off, opacity changes without a fade.
- After one uninterrupted minute with the pointer outside Vega and no interaction, the chat folds. It stays open while Vega is generating, speaking, recording, or transcribing. Choose **Fijar consulta** (the pushpin in the title bar) to pause automatic folding. **Desfijar consulta** starts a fresh idle period. Closing or manually folding the panel clears the pin. The pin is not saved.
- Hover over the orb itself for 300 ms to restore the conversation, draft, and reading position without moving keyboard focus. Hovering does not reopen a panel you folded yourself.
- Drag any edge or corner of the question panel to resize it without moving the orb. Vega remembers the size in `%LOCALAPPDATA%\Vega\panel-size.txt` and fits it to the monitor’s available space without overwriting the preference. Double-click an edge to restore the default chat size, fitted to the orb's monitor. If Vega cannot save or reset the size preference, a warning icon with a tooltip appears beside the chat status without reducing the reply area. The change applies only for the current session, and the warning clears when a save or reset succeeds.
- Vega remembers the orb's last position between sessions in `%LOCALAPPDATA%\Vega\orb-position.txt`. If the display layout changes, Vega moves the orb into a visible work area. If no valid position is saved, the orb starts at the bottom right of the primary monitor.
- Vega sends your configured assistant identity, recent completed turns, and your new question to the selected local engine.
- While Vega is generating, press **Esc** to stop and keep the partial answer visible. While dictating, **Esc** cancels the recording or transcription and keeps the draft intact. Closing the chat or folding it to the orb also cancels dictation. Release **Esc** and press it again to hide Vega. Completed turns are preserved. Right-click the tray icon and choose **Nueva conversación** to clear the conversation and draft, or **Salir de Vega** to exit.

### Retry a failed question

If the local engine fails on a plain-text question, Vega keeps the specific diagnostic and any partial reply visible, even if settings have changed. If the latest plain-text reply failed, was interrupted by the engine, or came back empty and the settings still match, choose **Reintentar** beside it (or Tab to it and press **Enter**). Vega retries once, replacing any partial reply without adding a second question or touching your draft or pending screen attachment. If the retry fails, Vega shows the diagnostic without offering another retry. Follow that guidance before sending a new question. Only a complete reply enters context or opt-in history. The action is not available for screen requests, stopped replies, edits, or regenerations, and is cleared by new submissions, conversation changes, or setting changes.

### Markdown in assistant replies

Vega renders Markdown in the native chat only. Your questions stay literal. Vega keeps the original reply, including its Markdown and line breaks, for speech, model context and opt-in history. Screen turns still stay out of context and history after the turn.

Use **Copiar respuesta completa** beside the speaker to copy the original reply, including Markdown. It appears when the reply finishes or is stopped. **Copiar código** copies just that block’s literal contents, including indentation and blank lines, without the fences or language tag. A closed block can be copied while Vega is still replying; an unclosed block can be copied once the reply ends. Vega confirms the copy briefly beside the button. If the clipboard is busy, try the same button again. Nothing is copied automatically.

| Format | Supported syntax |
| --- | --- |
| Bold | `**text**` on one line, including isolated asterisks as in `**2 * 3 = 6**` |
| Headings | One to six `#` characters followed by a space |
| Lists | Single-level items starting with `-`, `+`, `*`, or a number followed by `.` or `)` |
| Tables | At least two columns, outer pipes on every row, and a separator row such as `\| --- \| --- \|`. Optional colons align cells. All rows must have the same number of columns. |
| Code | Fences of three or more backticks. Use `csharp`, `js`, `python`, or `sql` for basic line-by-line syntax colors. Untagged fences, `text/plain`, and unrecognized fence info use plain monospace. |

Headings, list markers, table rows, and fences start at the beginning of a line. While a reply streams, an unfinished line stays literal until it ends or the reply stops. An unclosed fence keeps its opening line visible. Code wraps; wide tables have their own horizontal scrollbar. In a table cell, write `\|` for a literal pipe. HTML, images, and links are never executed, loaded, or made clickable.

### Compare reply versions

Choose **Regenerar respuesta** beside copy and speech on the latest completed reply to ask the same question again without changing your draft. Use **‹** and **›** (or Tab to **Versión anterior** and **Versión siguiente**) to compare alternatives. The counter shows the selected version, for example **‹ 1/3 ›**. For the latest reply, the displayed version is the one Vega uses in the next question. Once you send that question, the choice is fixed. Use **Comparar versión anterior** and **Comparar versión siguiente** on the earlier reply to browse its alternatives without changing context or history. The counter shows which version is being viewed and which was chosen. Copy and speech always use the version on screen.

Vega regenerates from the conversation before the repeated question. It skips automatic semantic search for that request so the previous answer cannot come back as a search result. Screen replies cannot be regenerated, and a pending screen attachment stays in the composer. If you stop the retry or the engine fails, the previous selection stays visible.

Alternatives live only in the open conversation. If the exchange is saved, changing the selection replaces its answer in history, including after **Retomar**. If the update fails, Vega shows a warning and leaves the previous selection in place. If the saved turn no longer matches, resume the thread again before trying to change its answer. Turning off **Guardar historial** leaves stored answers untouched; further selections for that exchange apply only to the session.

### Edit the last sent message

Choose **Editar mensaje** beside the latest completed question. **Confirmar edición** (or **Enter**) asks Vega for a new answer; **Mayús + Enter** adds a line. An empty or unchanged edit cannot be confirmed. **Cancelar edición** or **Esc** returns to the original without sending anything. Your separate composer draft stays intact.

Vega uses the conversation before that question, without automatic semantic search or screen text. Screen exchanges cannot be edited; any pending screen attachment stays in the composer. If the edit succeeds, the new question and answer replace the original pair and its reply alternatives. If you stop generation, the model fails, or the saved turn no longer matches, the original pair and alternatives stay in place. If the saved turn changed, use **Retomar** to reload it. With history off, edits apply only to the current session.

### Ask about a screen region

Choose **Pantalla** (Recortar pantalla) or **Texto** (Seleccionar texto) and mark a region containing text. Drag with the mouse, or use the arrow keys to position the frame, **Shift + arrows** to resize it and **Enter** to review. Windows OCR runs locally using an installed recognition language. Review the recognized text before attaching it; for text selection, highlight just the passage you want. Remove the attachment if the preview includes anything sensitive. **Esc** cancels selection.

Only the reviewed text accompanies your question, not the image. This is not visual analysis. The attachment is for one request: Vega does not save that exchange in history, suggest memories from it or reuse it in later turns. The exchange disappears from the chat when you start another turn or close Vega. Your configured local server may log requests.

### Preview Luz without a model or user profile

Run `tests\overlay.cmd preview` from a Windows command prompt (or `./tests/overlay.cmd preview` from Git Bash). It opens the native chat and orb with a long first reply and three versions of a second reply. Scroll up in the conversation, then use **Ir al final** to return to the newest messages. The button disappears at the bottom. Use **‹** and **›** to compare them. Tab to **Editar mensaje** and press **Enter** to open the editor. Try changing the question and pressing **Esc** to keep all three versions; then edit again and confirm to see the sample replacement and the version counter disappear. To try the composer, narrow the panel, check that no shortcut legend is shown, and create several lines with **Mayús + Enter** (Shift + Enter). The field grows before showing a scrollbar; scroll back to the first line, then press **Enter** to send the sample draft. To preview retries, send `probar reintento` once. The sample shows a partial reply, a model-not-found diagnostic, and **Reintentar**. Type a new draft without sending it, then use Tab and **Enter** on **Reintentar**: the partial reply is replaced, the question appears once, and your draft stays intact. To preview dictation, click the mic or press **F8**, then stop it the same way to add sample text to the draft. Press **Esc** during dictation to discard the take. The preview uses the overlay test doubles: no inference, screen capture, audio, user profile, or system clipboard access. With the editor closed, press **Esc** or click **Cerrar** to exit; the script removes its temporary build. Run `tests\overlay.cmd` without `preview` for the automated overlay suite and isolated production build.

### Personal memories

Type `Vega, recuerda que prefiero ejemplos en C#` and press **Enter**. Review the proposed text and choose **Guardar recuerdo** or **No guardar**. The command works without a configured model and is not sent to chat or added to chat history. You can also use your configured assistant name or start with `recuerda que`. Do not store passwords or credentials.

If Vega cannot read its settings, text that is not recognized as a memory command stays in the input field. Vega shows the error without repeating the draft or sending it to the model. Recognized memory commands still work locally.

Right-click the Vega tray icon and choose **Recuerdos…** to view, edit or delete individual memories. Select **Editar** then **Guardar** to change one, or **Eliminar…** and confirm to remove it. This window does not send anything to a model. Vega keeps up to 32 entries of 500 UTF-16 units each, separately from chat history, in `%LOCALAPPDATA%\Vega\memories.sqlite3`. Windows DPAPI protects the text for your Windows user, not from other software running as you. Deleting a memory does not remove copies in previous replies or backups.

When you save or edit a memory, Vega checks for equivalent text and clear contradictions locally. To check existing memories, open **Recuerdos… → Revisar…** and choose a memory with matches. Select only the entries you want to replace or combine, edit the result if needed, and choose **Ver resultado**. To leave the matching entries intact, choose **Mantener ambos** instead. The preview shows what will be added, updated, or deleted. Choose **Confirmar** to apply the preview or **Cancelar** to leave everything unchanged. If the stored list changes during review, start the review again.

**Configuración… → Usar recuerdos** is independent of **Guardar historial** and off by default. When enabled without automatic search, each question includes all saved personal memories as context for the selected local model, including in new conversations and after engine changes. Only enable it with a trusted engine. Turning it off stops adding the memory list, but does not erase facts already quoted in a conversation or logged by an engine.

#### Memory suggestions

Enable **Configuración… → Sugerir recuerdos** and click **Guardar**. This option is off by default and independent of **Guardar historial** and **Usar recuerdos**.

After answering, Vega can suggest saving a direct Spanish statement such as “Prefiero respuestas breves”, “Trabajo como desarrollador de software” or “Mi perro se llama Max”. Choose **Guardar recuerdo** or **No guardar**. Accepted suggestions go through the same conflict check as explicit saves. Unlike explicit commands, these messages still go to the local chat model and appear in history if enabled.

Local rules make no additional model request and may miss indirect or multi-sentence messages. Turning suggestions off keeps saved memories and leaves **Vega, recuerda que…** available.

### Search by meaning

In **Configuración… → Búsqueda semántica**, choose **Usar EmbeddingGemma local (CPU)** after [installing EmbeddingGemma](embeddings/README.md), or enter the exact ID of an installed model under **Modelo de embeddings en Ollama** (`ollama list`). Choose **Guardar**. Upgrading does not enable EmbeddingGemma, and Vega never downloads a model or falls back to Ollama. The embeddings choice is independent of your chat model; Magnitude chat with EmbeddingGemma search needs no Ollama.

- **Manual:** choose **Buscar en memoria…** from the tray menu. This searches saved personal memories and excerpts from saved conversations without asking the chat model or saving a new turn.

- **Automatic:** **Activar búsqueda automática** is off by default. Enabling it authorizes both sources even when **Usar recuerdos** and **Guardar historial** are off. Relevant excerpts replace the full memory list. If the search exceeds 300 ms, Vega warns you and proceeds without retrieved context, even when **Usar recuerdos** is on. This can happen while the model loads. The limit applies to retrieval, not to the chat response.

Manual search returns up to five results across all saved turns. Automatic search considers all personal memories and the latest 16 saved turns and returns up to three results. Each history excerpt includes up to 500 UTF-16 units from the question and reply combined. Queries longer than 500 UTF-16 units skip retrieval rather than matching only the beginning of the question.

With EmbeddingGemma, Vega processes search on your CPU and keeps a DPAPI-protected vector index in the existing SQLite databases. With Ollama, both search modes send the query and candidate texts to the local server (`127.0.0.1:11434/api/embed`) after checking the model; a server may log requests, and this mode does not build a vector index.

### Conversation memory

**Guardar historial** in **Configuración…** is off by default, including when upgrading. Enable it and choose **Guardar** to opt into local storage of future completed exchanges. Turning it off stops future saves without deleting saved conversations.

Vega starts with an empty conversation. Right-click its tray icon and choose **Historial…** to read saved conversations without sending anything to a model. Select a thread and choose **Retomar** to replace the current context. Use the same engine and model as the saved thread, then invoke Vega and ask your next question. Only recent context is sent. **Nueva conversación** starts fresh without deleting saved threads. To remove a thread, choose **Eliminar…** and confirm. Removing the active thread also cancels its pending response and clears its context.

If Vega cannot decrypt a thread’s first question, **Historial…** still lists the thread as **Vista previa no disponible**. You cannot read or resume that thread, but you can still delete it manually without removing other threads.

History uses the Windows 10/11 system SQLite library and `%LOCALAPPDATA%\Vega\history.sqlite3`. Vega protects questions, replies and the thread's engine and model with Windows DPAPI for the current user before writing to SQLite. IDs, timing, sizes and counts are not encrypted. This does not isolate data from other programs running as you. Keep using a trusted local engine; it may have its own logging policy. Deletion removes the thread from the database, not necessarily from backups or recoverable disk pages.

For native history callers: `CreateThread(..., out long turnId)` returns the new thread ID and first turn ID. `AppendTurn(threadId, ..., out long? turnId)` returns the ID of the committed turn, or `false` with a null ID if the thread is gone. On resume, take `LastTurnId` and the final pair from the same `ReadThread(threadId)` result, before trimming the active context. Pass both IDs and the exact persisted question and answer to `TryReplaceLastAnswer(threadId, turnId, expectedQuestion, expectedAnswer, selectedAnswer)`. A stale, missing or unchanged selection returns `false`; invalid arguments and storage errors can throw. A successful replacement updates only the answer, preserves history order and timestamps, and invalidates the old search vector before reindexing. Keep the same IDs and use the newly persisted answer as the next expected answer only after success.

The active context sent to the model retains up to 8 completed question–answer pairs and 16,000 UTF-16 code units of prior history, dropping the oldest whole pairs first. A completed pair that exceeds the limit clears the previous history and is not retained. Failed or cancelled answers do not enter history.

Saving a different active engine or model starts a fresh conversation, even if you switch back before asking again. Vega also checks for changes to the active engine or model before each question.

Vega connects to loopback only (Magnitude `10100/inference/v1`, Ollama `11434/v1`). Use a trusted local server and a downloaded model, not a cloud alias. Before sending a question to Ollama, Vega sends just the model ID to `/api/show` and stops if the metadata indicates a remote model or cannot confirm a local one. Vega rejects explicit `:cloud` and `-cloud` suffixes. The first request can take longer while the engine loads the model. Use **Detener** or **Esc** to stop generation and keep the partial answer visible.
