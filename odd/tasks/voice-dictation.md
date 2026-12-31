# Vega · Voice dictation
Branch: `feat/voice-dictation` · Tracking only

## Specs
S1. «Perfecto, pues vamos con el dictado por voz, y ten en cuenta que el icono de microfono para el dictado por voz me gustaría que estuviese del lado derecho, junto al icono de enviar una petición escrita.»
S2. Use offline multilingual Whisper (Spanish and English) via whisper.cpp. Toggle recording with the microphone button or a keyboard shortcut; show waves and elapsed time while recording and a processing status during transcription. Cancel with Esc. Handle a missing microphone or denied permissions. Append the transcript to the editable draft without auto-sending or retaining audio.
S3. Keep voice state and capture separate from the UI. Future conversation mode only (out of scope): «Genial, justo lo que estaba pensando, para el modo conversación que meteremos en un futuro me gustaría que tengamos en cuenta que el orbe debe ser el protagonista, no la ventana de chat; y que lo ideal sería que el orbe reaccionara con diferentes animaciones: escuchando, hablando, etc...»

## Tasks
- T1 · S2 · Local Whisper transcription and setup · `gentle-ai-worker` · `8e5a00a + 8811f2e` · verified
- T2 · S2, S3 · Microphone capture and cancellable session · `gentle-ai-worker` · `cf93fb2` · verified
- T3 · S1, S2, S3 · Luz integration · `gentle-ai-worker` · `51bbe49` · verified

## Log
L1. Perfecto, pues vamos con el dictado por voz, y ten en cuenta que el icono de microfono para el dictado por voz me gustaría que estuviese del lado derecho, junto al icono de enviar una petición escrita.
L2. Branch `feat/voice-dictation`; base `4e24c8f086c8d054415ab3b26b8f07e867f2a162`; forecast ~1200 authored lines; ask-on-risk; one slice per task.
L3. T1 slice: 570 lines; RED 0/12 → GREEN 12/12 (2.8 s). Setup passed; synthetic ES/EN and cancellation verified; UTF-8 and Restricted regressions RED then GREEN. High/high_risk review `review-705b8ea4e125fff7` approved after correction. T2 active.
L4. T2 slice: 768 lines; RED 0/14 → GREEN 14/14 (0.44 s). Four independent probes; Whisper behavior preserved. High/high_risk review `review-17528710bb920c51` approved. Physical microphone not exercised; driver cleanup failure remains advisory. T3 active.
L5. T3 slice: 622 lines; RED 119/125 → GREEN 126/126 (47 s). Initial idle-fold failure during independent verification was not reproduced in isolation or on a full rerun. Layout and draft checked in WPF preview. High/high_risk review `review-78c310aa44d0ac5b` approved. Physical device untested.
