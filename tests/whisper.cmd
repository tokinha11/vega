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
if not "%result%"=="0" goto cleanup
mkdir "%scratch%\dictation" || goto fixture_error
copy /y setup-dictation.cmd "%scratch%\setup-dictation.cmd" >nul || goto fixture_error
>"%scratch%\dictation\setup.ps1" echo if ^(^(Get-ExecutionPolicy -Scope Process^) -ne 'RemoteSigned'^) { exit 91 }; exit 37
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Restricted -Command "& (Join-Path $env:scratch 'setup-dictation.cmd'); if ($LASTEXITCODE -ne 37 -or (Get-ExecutionPolicy -Scope Process) -ne 'Restricted') { Write-Error ('Expected setup probe exit 37 and Restricted parent; got exit ' + $LASTEXITCODE); exit 1 }; Write-Output 'PASS RemoteSigned setup launcher under Restricted parent'"
set "setupResult=%errorlevel%"
"%scratch%\WhisperTests.exe" "%scratch%" utf8
set "result=%errorlevel%"
if "%result%"=="0" echo PASS exact RIFF stdin under private console code page 65001
if not "%result%"=="0" echo FAIL UTF-8 console fixture or transcript ^(exit %result%^)
if not "%setupResult%"=="0" set "result=%setupResult%"
goto cleanup
:fixture_error
set "result=1"
:cleanup
rmdir /s /q "%scratch%"
if errorlevel 1 exit /b 1
exit /b %result%
