param([switch]$SkipSdk)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path $PSScriptRoot -Parent
$cache = Join-Path $root '.downloads'
New-Item -ItemType Directory -Force $cache | Out-Null
function Get-Verified($Url, $Name, $Hash, $Algorithm) {
    $path = Join-Path $cache $Name
    if (!(Test-Path -LiteralPath $path)) { Invoke-WebRequest -Uri $Url -OutFile $path }
    if ((Get-FileHash -LiteralPath $path -Algorithm $Algorithm).Hash -ne $Hash) {
        throw "Integridad incorrecta: $path. Elimina ese archivo y vuelve a intentar."
    }
    return $path
}
if (!$SkipSdk) {
    $sdk = Get-Verified 'https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.403/dotnet-sdk-10.0.403-win-x64.zip' 'dotnet-sdk-10.0.403.zip' '7a114c318fa7f1d9822991b534b2814d0e78386ceda816b371f5141acefe741d87ccb606ede06cadac8f9ac5070e32b708a67bbd1619ff5e5a7858a27874ef48' 'SHA512'
    $sdkDir = Join-Path $root '.sdk'
    if (!(Test-Path (Join-Path $sdkDir 'sdk/10.0.403/dotnet.dll'))) { Expand-Archive -LiteralPath $sdk -DestinationPath $sdkDir -Force }
}
$zip = Get-Verified 'https://github.com/Genymobile/scrcpy/releases/download/v5.0.1/scrcpy-win64-v5.0.1.zip' 'scrcpy-win64-v5.0.1.zip' 'b12a2c4ee8be317422451fc7dcf8ee20a71b5ea7ef9ad73ddd825a25316227a5' 'SHA256'
$extract = Join-Path $cache 'scrcpy-5.0.1'
Expand-Archive -LiteralPath $zip -DestinationPath $extract -Force
$toolDir = Join-Path $root 'tools/scrcpy'
New-Item -ItemType Directory -Force $toolDir | Out-Null
Copy-Item -Path (Join-Path $extract 'scrcpy-win64-v5.0.1/*') -Destination $toolDir -Recurse -Force
$manifest = @{}
Get-ChildItem -LiteralPath (Join-Path $extract 'scrcpy-win64-v5.0.1') -File | ForEach-Object { $manifest[$_.Name] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $toolDir 'integrity.json') -Encoding UTF8
Write-Output 'Dependencias verificadas. Ejecuta scripts/Build.ps1.'
