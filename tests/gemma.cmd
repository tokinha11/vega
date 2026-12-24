@echo off
setlocal
cd /d "%~dp0.."
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
"%fx%\csc.exe" /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 /optimize+ /reference:bin\Vega.Gemma.dll /out:bin\Vega.Gemma.Tests.exe tests\GemmaTests.cs || exit /b 1
copy /y embeddings\runtime.config bin\Vega.Gemma.Tests.exe.config >nul || exit /b 1
cd /d "%~dp0"
..\bin\Vega.Gemma.Tests.exe
exit /b %errorlevel%
