@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "scratch=%TEMP%\VegaWhisperTests-%RANDOM%-%RANDOM%"
mkdir "%scratch%" || exit /b 1
"%fx%\csc.exe" /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 /define:WHISPER_CHILD /out:"%scratch%\whisper-cli.exe" tests\WhisperTests.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
"%fx%\csc.exe" /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 /out:"%scratch%\WhisperTests.exe" src\WhisperTranscriber.cs tests\WhisperTests.cs
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
set "GGML_BACKEND_PATH=%scratch%\never-load.dll"
"%scratch%\WhisperTests.exe" "%scratch%"
set "result=%errorlevel%"
if not "%result%"=="0" goto cleanup
set "whisperSetup=%~dp0..\dictation\setup.ps1"
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command "$errors = $null; [void][Management.Automation.Language.Parser]::ParseFile($env:whisperSetup, [ref]$null, [ref]$errors); if ($errors.Count) { $errors | Write-Error; exit 1 }; Write-Output 'PASS setup PowerShell syntax (not executed)'"
set "result=%errorlevel%"
:cleanup
rmdir /s /q "%scratch%"
if errorlevel 1 exit /b 1
exit /b %result%
