param(
    [ValidateSet('install','start','stop','remove','status')]
    [string]$Action = 'status',
    [string]$AppHome = "$env:ProgramFiles\AgentL"
)

$ErrorActionPreference = 'Stop'
$serviceName = 'AgentL Worker'
$displayName = 'AgentL Worker'
$workerExe = Join-Path $AppHome 'worker\AgentL.Worker.exe'

function Get-AgentLService {
    Get-Service -Name $serviceName -ErrorAction SilentlyContinue
}

function Stop-AgentLProcesses {
    Get-Process -Name 'AgentL.Worker' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Get-Process -Name 'AgentL.Desktop' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -like (Join-Path $AppHome '*') } |
        Stop-Process -Force -ErrorAction SilentlyContinue
}

function Stop-AgentLService {
    $service = Get-AgentLService
    if ($null -eq $service) { return }

    try {
        if ($service.Status -ne 'Stopped') {
            Stop-Service -Name $serviceName -Force -ErrorAction SilentlyContinue
            $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(15))
        }
    }
    catch {
        sc.exe stop "$serviceName" | Out-Null
        Start-Sleep -Seconds 2
    }
}

function Install-AgentLService {
    if (-not (Test-Path $workerExe)) {
        throw "Nao encontrei o executavel do worker em: $workerExe"
    }

    $service = Get-AgentLService
    if ($null -eq $service) {
        New-Service -Name $serviceName -BinaryPathName ('"{0}"' -f $workerExe) -DisplayName $displayName -StartupType Automatic | Out-Null
    }
    else {
        Stop-AgentLService
        sc.exe config "$serviceName" binPath= ('"{0}"' -f $workerExe) start= auto | Out-Null
        Set-Service -Name $serviceName -StartupType Automatic
    }

    sc.exe description "$serviceName" "Worker do AgentL para captura OPC, fila SQLite e escrita SQL." | Out-Null
    sc.exe failure "$serviceName" reset= 86400 actions= restart/5000/restart/15000/restart/30000 | Out-Null
}

function Remove-AgentLService {
    Stop-AgentLService
    sc.exe delete "$serviceName" | Out-Null

    for ($i = 0; $i -lt 10; $i++) {
        if ($null -eq (Get-AgentLService)) { return }
        Start-Sleep -Seconds 1
    }
}

switch ($Action) {
    'install' {
        Stop-AgentLProcesses
        Install-AgentLService
        exit 0
    }
    'start' {
        $service = Get-AgentLService
        if ($null -eq $service) { throw 'Servico AgentL Worker nao encontrado.' }
        Set-Service -Name $serviceName -StartupType Automatic
        Start-Service -Name $serviceName
        exit 0
    }
    'stop' {
        Stop-AgentLService
        Stop-AgentLProcesses
        exit 0
    }
    'remove' {
        Stop-AgentLProcesses
        Remove-AgentLService
        Stop-AgentLProcesses
        exit 0
    }
    'status' {
        $service = Get-AgentLService
        if ($null -eq $service) {
            Write-Output 'INEXISTENTE'
        }
        else {
            Write-Output ("{0}|{1}" -f $service.Status, $service.StartType)
        }
        exit 0
    }
}
