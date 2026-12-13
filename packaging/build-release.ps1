param(
    [string]$Version = "1.0.0",
    [string]$DotnetExe = "",
    [switch]$MsixOnly
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($DotnetExe)) {
    $localDotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
    if (Test-Path $localDotnet) {
        $DotnetExe = $localDotnet
    } else {
        $DotnetExe = "dotnet"
    }
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$distDir = Join-Path $repoRoot "dist"
$portableDir = Join-Path $distDir "portable-win-x64"
$msixLayoutDir = Join-Path $distDir "msix-layout"
$zipPath = Join-Path $distDir "DLD-Disk-$Version-win-x64-portable.zip"

if (-not $MsixOnly) {
    if (Test-Path $portableDir) { Remove-Item $portableDir -Recurse -Force }
    if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
    New-Item -ItemType Directory -Force -Path $portableDir | Out-Null

    Write-Host "==> 1/3 Publicando versao portatil self-contained (runtime .NET 8 compartilhado)..." -ForegroundColor Cyan
    & $DotnetExe publish (Join-Path $repoRoot "src\DLD.Helper\DLD.Helper.csproj") `
        -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $portableDir --nologo
    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar DLD.Helper (portatil)." }

    & $DotnetExe publish (Join-Path $repoRoot "src\DLD.Widget\DLD.Widget.csproj") `
        -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $portableDir --nologo
    if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar DLD.Widget (portatil)." }

    Copy-Item (Join-Path $repoRoot "packaging\uninstall-portable.ps1") (Join-Path $portableDir "desinstalar.ps1")
    Copy-Item (Join-Path $repoRoot "LICENSE") (Join-Path $portableDir "LICENSE")

    Compress-Archive -Path (Join-Path $portableDir "*") -DestinationPath $zipPath -CompressionLevel Optimal
    Write-Host "    ZIP portatil gerado em: $zipPath" -ForegroundColor Green
}

$manifestPath = Join-Path $repoRoot "packaging\Package.appxmanifest"
if (-not (Test-Path $manifestPath)) {
    if ($MsixOnly) {
        throw "Arquivo packaging\Package.appxmanifest nao encontrado."
    }
    Write-Host "==> Manifesto MSIX local ausente; encerrando apos gerar o ZIP portatil." -ForegroundColor Yellow
    exit 0
}

if (Test-Path $msixLayoutDir) { Remove-Item $msixLayoutDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $msixLayoutDir | Out-Null

Write-Host "==> 2/3 Montando layout MSIX (StoreBuild=true, sem links externos de pagamento na UI)..." -ForegroundColor Cyan
& $DotnetExe publish (Join-Path $repoRoot "src\DLD.Helper\DLD.Helper.csproj") `
    -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o $msixLayoutDir --nologo
if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar DLD.Helper (MSIX)." }

& $DotnetExe publish (Join-Path $repoRoot "src\DLD.Widget\DLD.Widget.csproj") `
    -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:StoreBuild=true -o $msixLayoutDir --nologo
if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar DLD.Widget (MSIX)." }

Copy-Item $manifestPath (Join-Path $msixLayoutDir "AppxManifest.xml")
$msixAssetsDst = Join-Path $msixLayoutDir "Assets"
New-Item -ItemType Directory -Force -Path $msixAssetsDst | Out-Null
Copy-Item (Join-Path $repoRoot "assets\msix\*.png") $msixAssetsDst -Force

Write-Host "==> 3/3 Verificando MakeAppx.exe para gerar pacote .msix..." -ForegroundColor Cyan
$makeAppx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Recurse -Filter "makeappx.exe" -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match "\\x64\\" } |
    Sort-Object FullName -Descending |
    Select-Object -First 1

if ($makeAppx) {
    $msixOut = Join-Path $distDir "DLD-Disk-$Version-x64.msix"
    if (Test-Path $msixOut) { Remove-Item $msixOut -Force }
    & $makeAppx.FullName pack /d $msixLayoutDir /p $msixOut /o
    if ($LASTEXITCODE -ne 0) { throw "Falha ao empacotar MSIX com MakeAppx." }
    Write-Host "    Pacote MSIX gerado em: $msixOut" -ForegroundColor Green
} else {
    Write-Host "    MakeAppx.exe nao encontrado (Windows 10/11 SDK opcional). Layout MSIX pronto em: $msixLayoutDir" -ForegroundColor Yellow
}
