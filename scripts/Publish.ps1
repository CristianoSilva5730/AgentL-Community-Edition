param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $root 'publish'
$desktopOut = Join-Path $publish 'desktop'
$workerOut = Join-Path $publish 'worker'
$stage = Join-Path $publish 'stage'
$stageDesktop = Join-Path $stage 'desktop'
$stageWorker = Join-Path $stage 'worker'

function Fail-Friendly([string]$Message) {
    Write-Host ''
    Write-Host $Message -ForegroundColor Red
    exit 1
}

function Test-DotnetSdk {
    try {
        $null = Get-Command dotnet -ErrorAction Stop
    }
    catch {
        Fail-Friendly 'Nao encontrei o comando dotnet no PATH. Instale o .NET SDK x64 antes de publicar.'
    }

    $sdks = & dotnet --list-sdks 2>$null
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace(($sdks | Out-String))) {
        Fail-Friendly 'O dotnet foi encontrado, mas nenhum SDK esta instalado. Instale o .NET SDK x64 antes de publicar.'
    }

    Write-Host 'SDK(s) encontrado(s):' -ForegroundColor DarkGray
    $sdks | ForEach-Object { Write-Host "  $_" -ForegroundColor DarkGray }
}

function Assert-FileExists([string]$Path, [string]$Description) {
    if (-not (Test-Path $Path)) {
        Fail-Friendly "$Description nao foi gerado em: $Path"
    }
}

$workerProject = Join-Path $root 'src\AgentL.Worker\AgentL.Worker.csproj'
$desktopProject = Join-Path $root 'src\AgentL.Desktop\AgentL.Desktop.csproj'
$workerExe = Join-Path $workerOut 'AgentL.Worker.exe'
$desktopExe = Join-Path $desktopOut 'AgentL.Desktop.exe'
$workerSettings = Join-Path $workerOut 'appsettings.template.json'
$issFile = Join-Path $root 'packaging\inno\AgentL.iss'
$installBat = Join-Path $root 'scripts\Instalar-AgentL.bat'
$startBat = Join-Path $root 'scripts\Iniciar-AgentL.bat'
$checkBat = Join-Path $root 'scripts\Verificar-Ambiente.bat'
$uninstallBat = Join-Path $root 'scripts\Desinstalar-AgentL.bat'
$serviceUtils = Join-Path $root 'scripts\Service-Utils.ps1'

Assert-FileExists $workerProject 'Projeto do worker'
Assert-FileExists $desktopProject 'Projeto desktop'
Assert-FileExists $issFile 'Script do Inno Setup'
Assert-FileExists $installBat 'Script de instalacao'
Assert-FileExists $startBat 'Script de inicializacao'
Assert-FileExists $checkBat 'Script de verificacao de ambiente'
Assert-FileExists $uninstallBat 'Script de desinstalacao'
Assert-FileExists $serviceUtils 'Script utilitario de servico'

Test-DotnetSdk

Remove-Item $publish -Recurse -Force -ErrorAction SilentlyContinue
New-Item $desktopOut -ItemType Directory -Force | Out-Null
New-Item $workerOut -ItemType Directory -Force | Out-Null
New-Item $stageDesktop -ItemType Directory -Force | Out-Null
New-Item $stageWorker -ItemType Directory -Force | Out-Null

Write-Host ''
Write-Host 'Restaurando pacotes...' -ForegroundColor Cyan
& dotnet restore $root
if ($LASTEXITCODE -ne 0) {
    Fail-Friendly 'Falha no restore do projeto.'
}

Write-Host ''
Write-Host 'Publicando worker...' -ForegroundColor Cyan
& dotnet publish $workerProject -c $Configuration -r $Runtime --self-contained true -o $workerOut
if ($LASTEXITCODE -ne 0) {
    Fail-Friendly 'Falha ao publicar o worker.'
}

Write-Host ''
Write-Host 'Publicando desktop...' -ForegroundColor Cyan
& dotnet publish $desktopProject -c $Configuration -r $Runtime --self-contained true -o $desktopOut
if ($LASTEXITCODE -ne 0) {
    Fail-Friendly 'Falha ao publicar o desktop.'
}

Assert-FileExists $workerExe 'Executavel do worker'
Assert-FileExists $desktopExe 'Executavel do desktop'
Assert-FileExists $workerSettings 'Arquivo appsettings.template.json do worker'

Copy-Item "$workerOut\*" $stageWorker -Recurse -Force
Copy-Item "$desktopOut\*" $stageDesktop -Recurse -Force

Copy-Item $issFile $stage -Force
Copy-Item $installBat $stage -Force
Copy-Item $startBat $stage -Force
Copy-Item $checkBat $stage -Force
Copy-Item $uninstallBat $stage -Force
Copy-Item $serviceUtils $stage -Force

Write-Host ''
Write-Host 'Publicacao concluida. Pasta stage pronta para o Inno Setup.' -ForegroundColor Green
Write-Host "Stage: $stage" -ForegroundColor Yellow
