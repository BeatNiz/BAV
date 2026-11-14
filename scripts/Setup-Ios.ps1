param([string]$Python = 'python')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    if (!(Test-Path 'tools/scrcpy/integrity.json')) { throw 'Ejecuta Setup.ps1 primero.' }
    $pythonExe = Join-Path $root 'work/ios-venv/Scripts/python.exe'
    if (!(Test-Path $pythonExe)) {
        & $Python -m venv work/ios-venv
        if ($LASTEXITCODE -ne 0) { throw 'Se requiere Python 3.13 x64 para construir el motor iOS.' }
    }
    & $pythonExe -m pip install --index-url https://pypi.org/simple -r ios/requirements.lock
    if ($LASTEXITCODE -ne 0) { throw 'Falló la instalación local de dependencias iOS.' }
    & $pythonExe -m unittest discover -s ios -p 'test_*.py'
    if ($LASTEXITCODE -ne 0) { throw 'Fallaron las pruebas del protocolo iOS.' }
    & $pythonExe ios/create_notices.py
    if ($LASTEXITCODE -ne 0) { throw 'No se generaron las licencias iOS.' }
    & $pythonExe -m PyInstaller --noconfirm --onefile --console --name BAV-iOS --distpath work/ios-dist --workpath work/ios-build --specpath work --recursive-copy-metadata pymobiledevice3 --collect-data pymobiledevice3 --collect-all pytun_pmd3 --hidden-import pymobiledevice3.remote.userspace_tunnel ios/bav_ios.py
    if ($LASTEXITCODE -ne 0) { throw 'Falló el empaquetado iOS.' }
    Copy-Item -LiteralPath work/ios-dist/BAV-iOS.exe -Destination tools/scrcpy/BAV-iOS.exe -Force
    Copy-Item -LiteralPath ios/THIRD-PARTY-NOTICES.txt -Destination tools/scrcpy/BAV-iOS-LICENSES.txt -Force
    $manifest = Get-Content tools/scrcpy/integrity.json -Raw | ConvertFrom-Json -AsHashtable
    foreach ($name in @('BAV-iOS.exe', 'BAV-iOS-LICENSES.txt')) {
        $manifest[$name] = (Get-FileHash -LiteralPath (Join-Path 'tools/scrcpy' $name) -Algorithm SHA256).Hash
    }
    $manifest | ConvertTo-Json | Set-Content tools/scrcpy/integrity.json -Encoding utf8
    Write-Output 'Motor iOS listo. Ejecuta Build.ps1 para incluirlo en BAV.exe.'
} finally { Pop-Location }
