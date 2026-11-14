param([switch]$SkipTests, [switch]$NoRestore)
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:DOTNET_NOLOGO = '1'
$env:MSBuildEnableWorkloadResolver = 'false'
$root = Split-Path $PSScriptRoot -Parent
$dotnet = Join-Path $root '.sdk/dotnet.exe'
if (!(Test-Path -LiteralPath $dotnet)) { $dotnet = (Get-Command dotnet -ErrorAction Stop).Source }
if (!(Test-Path (Join-Path $root 'tools/scrcpy/integrity.json'))) { throw 'Ejecuta scripts/Setup.ps1 primero.' }
New-Item -ItemType Directory -Force (Join-Path $root 'work') | Out-Null
if (!(Test-Path (Join-Path $root 'tools/scrcpy/BAV-iOS.exe'))) { throw 'Ejecuta scripts/Setup-Ios.ps1 para preparar el motor iOS.' }
$buildLock = [System.IO.File]::Open((Join-Path $root 'work/build.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
Push-Location $root
try {
    Write-Output 'Empaquetando el motor ADB/scrcpy dentro del EXE...'
    Add-Type -AssemblyName System.IO.Compression
    $payload = Join-Path $root 'work/tools.zip'
    $stream = [System.IO.File]::Open($payload, 'Create', 'ReadWrite', 'None')
    $archive = [System.IO.Compression.ZipArchive]::new($stream, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        Get-ChildItem -LiteralPath (Join-Path $root 'tools/scrcpy') -File | ForEach-Object {
            $entry = $archive.CreateEntry($_.Name, [System.IO.Compression.CompressionLevel]::Optimal)
            $inputStream = [System.IO.File]::OpenRead($_.FullName)
            $entryStream = $entry.Open()
            try { $inputStream.CopyTo($entryStream) } finally { $entryStream.Dispose(); $inputStream.Dispose() }
        }
    } finally { $archive.Dispose(); $stream.Dispose() }
    if (!$SkipTests) {
        Write-Output 'Compilando y ejecutando las pruebas...'
        if (!$NoRestore) {
            & $dotnet restore tests/BAndroidVisor.Tests
            if ($LASTEXITCODE -ne 0) { throw 'Fallo al restaurar las pruebas.' }
        }
        & $dotnet build tests/BAndroidVisor.Tests -c Release --no-restore -p:UseSharedCompilation=false
        if ($LASTEXITCODE -ne 0) { throw 'No se pudieron compilar las pruebas.' }
        & $dotnet tests/BAndroidVisor.Tests/bin/Release/net10.0-windows/BAndroidVisor.Tests.dll
        if ($LASTEXITCODE -ne 0) { throw 'Fallaron las pruebas.' }
    }
    if (!$NoRestore) {
        & $dotnet restore src/BAndroidVisor -r win-x64 -p:SelfContained=true -p:PublishSingleFile=true
        if ($LASTEXITCODE -ne 0) { throw 'Fallo al restaurar el proyecto.' }
    }
    Write-Output 'Publicando BAV One File...'
    & $dotnet publish src/BAndroidVisor -c Release -r win-x64 --self-contained true --no-restore -p:UseSharedCompilation=false -p:ConcurrentBuild=false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o dist/OneFile
    if ($LASTEXITCODE -ne 0) { throw 'Fallo de compilacion.' }
    Write-Output "Listo (un solo archivo): $root/dist/OneFile/BAV.exe"
} finally { Pop-Location; $buildLock.Dispose() }
