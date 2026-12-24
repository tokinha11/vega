$ErrorActionPreference = 'Stop'
if (-not [Environment]::Is64BitProcess) { throw 'Run setup from 64-bit Windows.' }

$bin = Join-Path (Split-Path -Parent $PSScriptRoot) 'bin'
$model = Join-Path $bin 'Vega.Gemma.model'
$framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$facade = Join-Path $env:SystemRoot 'Microsoft.NET\assembly\GAC_MSIL\netstandard\v4.0_2.0.0.0__cc7b13ffcd2ddd51\netstandard.dll'
$curl = Join-Path $env:SystemRoot 'System32\curl.exe'
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('Vega.Gemma-' + [Guid]::NewGuid().ToString('N'))
$nuget = 'https://api.nuget.org/v3-flatcontainer'
$hub = 'https://huggingface.co/onnx-community/embeddinggemma-300m-ONNX/resolve/5090578d9565bb06545b4552f76e6bc2c93e4a66'
$standard = 'lib/netstandard2.0'
$native = 'runtimes/win-x64/native'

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

function Install-Package($id, $version, $sha256, $entry) {
    $package = Join-Path $scratch "$id.$version.nupkg"
    Get-Verified "$nuget/$id/$version/$id.$version.nupkg" $package $sha256
    $archive = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        $item = $archive.GetEntry($entry)
        if ($null -eq $item) { throw "Missing $entry in $id." }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($item, (Join-Path $scratch $item.Name))
    } finally { $archive.Dispose() }
}

function Stage-Model($remote, $sha256) {
    $name = [IO.Path]::GetFileName($remote)
    if (-not (Confirm-Hash (Join-Path $model $name) $sha256)) {
        Get-Verified "$hub/$remote" (Join-Path $scratch $name) $sha256
    }
}

Add-Type -AssemblyName System.IO.Compression.FileSystem, System.IO.Compression
$compiler = Join-Path $framework 'csc.exe'
foreach ($file in $compiler, $facade, $curl) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Required setup tool or reference not found: $file" }
}

New-Item $scratch -ItemType Directory | Out-Null
try {
    Install-Package microsoft.ml.onnxruntime 1.24.4 4b978d5065b85e7004b6c6f60ca494bd978fbe6836cbf0a0b52d82b61ab99638 "$native/onnxruntime.dll"
    Install-Package microsoft.ml.onnxruntime.managed 1.24.4 95cc5d366e876bcc9c39e87af277278aa3df56108fb572c884bf21f6b9e22182 "$standard/Microsoft.ML.OnnxRuntime.dll"
    Install-Package tokenizers.dotnet 1.4.1 c8b0ef58533e4cb872cc0403947a2c801475051c8e15c5b5e4eb277e58c6411f "$standard/Tokenizers.DotNet.dll"
    Install-Package tokenizers.dotnet.runtime.win-x64 1.4.1 077910a620d5a908ebe784cec156f8bcb351c5fdea747fda0d7aa1cb8ec1e536 "$native/hf_tokenizers.dll"
    Install-Package system.memory 4.5.5 10f43da352a29fb2b3188e4edd4dcf5100194c8b526e4f61fe2e2b5623775a22 'lib/net461/System.Memory.dll'
    Install-Package system.buffers 4.5.1 c30b3dd2c7e2f4cee4b823d692fd42118309b42ab1f5007f923d329a5b0d6b12 'lib/net461/System.Buffers.dll'
    Install-Package system.numerics.vectors 4.5.0 a9d49320581fda1b4f4be6212c68c01a22cdf228026099c20a8eabefcf90f9cf 'lib/net46/System.Numerics.Vectors.dll'
    Install-Package system.runtime.compilerservices.unsafe 6.1.2 5f6a7f53af3465f92beb6da873ebe0e496206c313313b98badee4355a6b25937 'lib/net462/System.Runtime.CompilerServices.Unsafe.dll'

    $refs = 'Microsoft.ML.OnnxRuntime.dll', 'Tokenizers.DotNet.dll', 'System.Memory.dll' |
        ForEach-Object { "/reference:$(Join-Path $scratch $_)" }
    & $compiler /nologo /target:library /platform:x64 /langversion:5 /codepage:65001 /optimize+ "/out:$scratch\Vega.Gemma.dll" "/reference:$facade" $refs "$PSScriptRoot\GemmaEncoder.cs"
    if ($LASTEXITCODE -ne 0) { throw "GemmaEncoder compilation failed (csc $LASTEXITCODE)." }

    # Hashes are the LFS SHA-256 values at the pinned Hugging Face revision.
    Stage-Model 'onnx/model_quantized.onnx' 172efde319fe1542dc41f31be6154910b05b78f7a861c265c4600eec906bd6d8
    Stage-Model 'onnx/model_quantized.onnx_data' 705626e28e4c23c82ade34566b4197d97f534c12275fa406dfb71e9937d388c0
    Stage-Model 'tokenizer.json' 4dda02faaf32bc91031dc8c88457ac272b00c1016cc679757d1c441b248b9c47

    $libraries = Get-ChildItem -LiteralPath $scratch -Filter '*.dll'
    foreach ($dll in $libraries) {
        $destination = Join-Path $bin $dll.Name
        if ($dll.Name -ne 'Vega.Gemma.dll' -and (Test-Path -LiteralPath $destination) -and
            -not (Confirm-Hash $destination (Get-FileHash -LiteralPath $dll.FullName).Hash)) {
            throw "Refusing to overwrite a different dependency: $destination"
        }
    }
    New-Item $model -ItemType Directory -Force | Out-Null
    foreach ($dll in $libraries) {
        $destination = Join-Path $bin $dll.Name
        if ($dll.Name -eq 'Vega.Gemma.dll' -or -not (Test-Path -LiteralPath $destination)) {
            Copy-Item -LiteralPath $dll.FullName -Destination $destination -Force
        }
    }
    foreach ($name in 'model_quantized.onnx', 'model_quantized.onnx_data', 'tokenizer.json') {
        $file = Join-Path $scratch $name
        if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination $model -Force }
    }
    Write-Host "Installed $bin\Vega.Gemma.dll and $model"
} finally { Remove-Item -LiteralPath $scratch -Recurse -Force }
