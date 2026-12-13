Write-Host "=== Desinstalacao limpa do DLD Disk (Versao Portatil) ===" -ForegroundColor Cyan

# 1. Encerrar DLD.Widget se estiver em execucao
Get-Process -Name "DLD.Widget" -ErrorAction SilentlyContinue | Stop-Process -Force

# 2. Remover inicializacao automatica (HKCU\Run)
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "DLD_Disk" -ErrorAction SilentlyContinue
Write-Host "[OK] Entrada de inicializacao automatica removida (se existia)." -ForegroundColor Green

# 3. Remover tarefa agendada de monitoramento horario (se existir)
$taskExists = schtasks /Query /TN "DLD_Disk_HealthMonitor" 2>$null
if ($LASTEXITCODE -eq 0) {
    $helper = Join-Path $PSScriptRoot "DLD.Helper.exe"
    if (Test-Path $helper) {
        Write-Host "Solicitando permissao de Administrador para remover a tarefa agendada DLD_Disk_HealthMonitor..." -ForegroundColor Yellow
        try {
            $proc = Start-Process -FilePath $helper -ArgumentList "--remove-schedule" -Verb RunAs -Wait -PassThru
            if ($proc.ExitCode -eq 0) {
                Write-Host "[OK] Tarefa agendada removida." -ForegroundColor Green
            } else {
                Write-Host "[AVISO] Nao foi possivel remover a tarefa agendada (codigo $($proc.ExitCode))." -ForegroundColor Yellow
            }
        } catch {
            Write-Host "[AVISO] Remocao da tarefa agendada cancelada pelo usuario." -ForegroundColor Yellow
        }
    }
}

# 4. Perguntar se deseja remover dados locais (configuracoes, historico e backup do otimizador)
$answer = Read-Host "Deseja apagar tambem configuracoes e historico local? (s/N)"
if ($answer -match "^[sS]") {
    $localDir = Join-Path $env:LOCALAPPDATA "DLD_Disk"
    $progDir = Join-Path $env:ProgramData "DLD_Disk"
    if (Test-Path $localDir) { Remove-Item $localDir -Recurse -Force -ErrorAction SilentlyContinue }
    if (Test-Path $progDir) {
        try { Remove-Item $progDir -Recurse -Force -ErrorAction Stop }
        catch { Write-Host "Aviso: apague $progDir como Administrador se desejar remover o historico/backup." -ForegroundColor Yellow }
    }
    Write-Host "[OK] Dados locais limpos." -ForegroundColor Green
}

Write-Host "Pronto! Agora voce pode apagar esta pasta do DLD Disk." -ForegroundColor Cyan
