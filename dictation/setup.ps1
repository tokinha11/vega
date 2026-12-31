$ErrorActionPreference = 'Stop'
if (-not [Environment]::Is64BitProcess -or $env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
    throw 'Run setup from x64 Windows PowerShell.'
}

$runtime = Join-Path (Split-Path -Parent $PSScriptRoot) 'bin\Whisper'
$curl = Join-Path $env:SystemRoot 'System32\curl.exe'
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('Vega.Whisper-' + [Guid]::NewGuid().ToString('N'))
$release = 'https://github.com/ggml-org/whisper.cpp/releases/download/v1.9.2/whisper-bin-x64.zip'
$releaseHash = '49dcc16de826f20bd53d44f947a1ae49dfa81f86cad67a64d80820cb192d674a'
$hub = 'https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1'
$model = 'ggml-base.bin'
$modelHash = '60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe'
$required = 'whisper-cli.exe', 'whisper.dll', 'ggml.dll', 'ggml-base.dll', 'ggml-cpu-x64.dll'

function Confirm-Hash($file, $sha256) {
    (Test-Path -LiteralPath $file -PathType Leaf) -and
        ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -eq $sha256)
}

function Get-Verified($url, $file, $sha256) {
    Write-Host "Downloading $([IO.Path]::GetFileName($file))"
    & $curl --disable --fail --silent --show-error --location --proto '=https' --proto-redir '=https' --max-time 240 --output $file $url
    if ($LASTEXITCODE -ne 0) { throw "Download failed (curl $LASTEXITCODE): $url" }
    if (-not (Confirm-Hash $file $sha256)) { throw "SHA-256 mismatch: $url" }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem, System.IO.Compression
if (-not (Test-Path -LiteralPath $curl -PathType Leaf)) { throw "Required setup tool not found: $curl" }
$installedModel = Join-Path $runtime $model
if ((Test-Path -LiteralPath $installedModel) -and -not (Confirm-Hash $installedModel $modelHash)) {
    throw "Refusing to overwrite a different model: $installedModel"
}

New-Item $scratch -ItemType Directory | Out-Null
try {
    $zip = Join-Path $scratch 'whisper-bin-x64.zip'
    # The release SHA-256 is recorded on the GitHub asset; the model SHA-256 is its LFS OID.
    Get-Verified $release $zip $releaseHash
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        foreach ($item in $archive.Entries) {
            if ($item.FullName -ceq "Release/$($item.Name)" -and
                ($item.Name -cin $required -or $item.Name -cmatch '^ggml-cpu-[a-z0-9]+\.dll$')) {
                [IO.Compression.ZipFileExtensions]::ExtractToFile($item, (Join-Path $scratch $item.Name))
            }
        }
    } finally { $archive.Dispose() }
    foreach ($name in $required) {
        if (-not (Test-Path -LiteralPath (Join-Path $scratch $name) -PathType Leaf)) {
            throw "Missing $name in the Whisper archive."
        }
    }

    $binaries = Get-ChildItem -LiteralPath $scratch -File | Where-Object { $_.Extension -in '.dll', '.exe' }
    foreach ($binary in $binaries) {
        $destination = Join-Path $runtime $binary.Name
        if ((Test-Path -LiteralPath $destination) -and
            -not (Confirm-Hash $destination (Get-FileHash -LiteralPath $binary.FullName).Hash)) {
            throw "Refusing to overwrite a different dependency: $destination"
        }
    }
    $modelStaged = Join-Path $scratch $model
    if (-not (Test-Path -LiteralPath $installedModel)) {
        Get-Verified "$hub/$model" $modelStaged $modelHash
    }

    New-Item $runtime -ItemType Directory -Force | Out-Null
    foreach ($binary in $binaries) {
        $destination = Join-Path $runtime $binary.Name
        if (-not (Test-Path -LiteralPath $destination)) { [IO.File]::Copy($binary.FullName, $destination) }
    }
    if (Test-Path -LiteralPath $modelStaged) { [IO.File]::Copy($modelStaged, $installedModel) }
    Write-Host "Installed Whisper v1.9.2 and multilingual base model in $runtime"
} finally { Remove-Item -LiteralPath $scratch -Recurse -Force }
