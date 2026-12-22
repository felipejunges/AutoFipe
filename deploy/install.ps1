<#
.SYNOPSIS
    Instala (ou atualiza) o AutoFipe para o usuário atual, no Windows.

.DESCRIPTION
    - Publica o App e o Worker (self-contained) em %LOCALAPPDATA%\Programs\AutoFipe
    - Cria o atalho no Menu Iniciar (e, opcionalmente, na Área de Trabalho)
    - Registra o AutoFipe em "Aplicativos instalados", com desinstalação
    - Configura o Worker para iniciar no logon, por uma tarefa agendada do usuário
      (se não for possível, usa um atalho na pasta Inicializar)

    Não requer administrador. Rodar de novo atualiza a instalação.
    Configurações próprias do Worker devem ficar em worker\appsettings.Production.json,
    que a atualização nunca sobrescreve.

    Variáveis opcionais: AUTOFIPE_PREFIX (pasta de instalação), AUTOFIPE_RID (ex.: win-x64).

.PARAMETER SemTarefa
    Não configura o Worker para iniciar no logon (instala só os arquivos e atalhos).

.PARAMETER AtalhoAreaDeTrabalho
    Cria também um atalho na Área de Trabalho.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\install.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\install.ps1 -AtalhoAreaDeTrabalho
#>
[CmdletBinding()]
param(
    [switch]$SemTarefa,
    [switch]$AtalhoAreaDeTrabalho
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Info([string]$m)  { Write-Host "==> $m" -ForegroundColor Cyan }
function Ok([string]$m)    { Write-Host " √  $m" -ForegroundColor Green }
function Aviso([string]$m) { Write-Host " !  $m" -ForegroundColor Yellow }
function Falha([string]$m) { Write-Host " X  $m" -ForegroundColor Red; exit 1 }

if ($PSVersionTable.PSEdition -eq 'Core' -and -not $IsWindows) {
    Falha 'Este script é para Windows. No Linux, use deploy/install.sh.'
}

$NomeTarefa     = 'AutoFipe Worker'
$Raiz           = Split-Path -Parent $PSScriptRoot   # raiz do projeto (o script fica em deploy\)
$Prefix         = if ($env:AUTOFIPE_PREFIX) { $env:AUTOFIPE_PREFIX } else { Join-Path $env:LOCALAPPDATA 'Programs\AutoFipe' }
$Prefix         = [IO.Path]::GetFullPath($Prefix).TrimEnd('\')
$AppExe         = Join-Path $Prefix 'app\AutoFipe.App.exe'
$WorkerDir      = Join-Path $Prefix 'worker'
$WorkerExe      = Join-Path $WorkerDir 'AutoFipe.Worker.exe'
$AtalhoMenu     = Join-Path ([Environment]::GetFolderPath('Programs')) 'AutoFipe.lnk'
$AtalhoDesktop  = Join-Path ([Environment]::GetFolderPath('Desktop')) 'AutoFipe.lnk'
$AtalhoStartup  = Join-Path ([Environment]::GetFolderPath('Startup')) 'AutoFipe Worker.lnk'
$ChaveUninstall = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AutoFipe'
$Dados          = Join-Path $env:LOCALAPPDATA 'AutoFipe'

if (-not (Test-Path (Join-Path $Raiz 'AutoFipe.slnx'))) { Falha 'Rode o script a partir da pasta do projeto AutoFipe.' }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Falha 'dotnet não encontrado. Instale o .NET SDK 10.' }

$Rid = $env:AUTOFIPE_RID
if (-not $Rid) {
    # Em PowerShell 32 bits num Windows 64 bits, a arquitetura real fica em PROCESSOR_ARCHITEW6432.
    $arq = if ($env:PROCESSOR_ARCHITEW6432) { $env:PROCESSOR_ARCHITEW6432 } else { $env:PROCESSOR_ARCHITECTURE }
    switch ($arq) {
        'AMD64' { $Rid = 'win-x64' }
        'ARM64' { $Rid = 'win-arm64' }
        'x86'   { $Rid = 'win-x86' }
        default { Falha "Arquitetura $arq não suportada; defina AUTOFIPE_RID." }
    }
}

function Test-NaInstalacao($processo) {
    try { return $processo.Path -and $processo.Path.StartsWith("$Prefix\", [StringComparison]::OrdinalIgnoreCase) }
    catch { return $false }
}

function Stop-AutoFipe {
    if (Get-ScheduledTask -TaskName $NomeTarefa -ErrorAction SilentlyContinue) {
        Stop-ScheduledTask -TaskName $NomeTarefa -ErrorAction SilentlyContinue
    }
    $procs = @(Get-Process -Name 'AutoFipe.Worker', 'AutoFipe.App' -ErrorAction SilentlyContinue |
               Where-Object { Test-NaInstalacao $_ })
    foreach ($p in $procs) {
        Info "Encerrando $($p.ProcessName) (PID $($p.Id)) para atualizar…"
        Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
    }
    if ($procs.Count -gt 0) { Start-Sleep -Seconds 2 }
}

function New-Atalho([string]$caminho, [string]$alvo, [string]$pasta, [string]$descricao) {
    $shell = New-Object -ComObject WScript.Shell
    $lnk = $shell.CreateShortcut($caminho)
    $lnk.TargetPath = $alvo
    $lnk.WorkingDirectory = $pasta
    $lnk.Description = $descricao
    $lnk.IconLocation = "$alvo,0"
    $lnk.Save()
}

# ---------------------------------------------------------------------------------------------
Info "Publicando App e Worker ($Rid, Release)…"
$Stage = Join-Path ([IO.Path]::GetTempPath()) ('autofipe-install-' + [guid]::NewGuid().ToString('N'))

function Publish-Projeto([string]$projeto, [string]$destino, [string[]]$extra = @()) {
    $argumentos = @('publish', (Join-Path $Raiz "$projeto\$projeto.csproj"),
        '-c', 'Release', '-r', $Rid, '--self-contained', 'true',
        '-p:DebugType=None', '-p:DebugSymbols=false',
        '-o', $destino, '--nologo', '-v', 'quiet') + $extra
    & dotnet @argumentos
    if ($LASTEXITCODE -ne 0) { Falha "Falha ao publicar $projeto." }
}

try {
    Publish-Projeto 'AutoFipe.App' (Join-Path $Stage 'app')
    # Para Windows o Worker é publicado como WinExe (ver o .csproj): roda sem janela de console.
    Publish-Projeto 'AutoFipe.Worker' (Join-Path $Stage 'worker')
    Ok 'Publicação concluída.'

    # -----------------------------------------------------------------------------------------
    Stop-AutoFipe

    $configPropria = Join-Path $WorkerDir 'appsettings.Production.json'
    if (Test-Path $configPropria) { Copy-Item $configPropria (Join-Path $Stage 'worker') -Force }

    Info "Instalando em $Prefix…"
    New-Item -ItemType Directory -Force -Path $Prefix | Out-Null
    foreach ($d in 'app', 'worker') {
        $alvo = Join-Path $Prefix $d
        if (Test-Path $alvo) { Remove-Item $alvo -Recurse -Force }
        Copy-Item -Path (Join-Path $Stage $d) -Destination $alvo -Recurse
    }
    Copy-Item (Join-Path $PSScriptRoot 'uninstall.ps1') (Join-Path $Prefix 'uninstall.ps1') -Force
    Ok 'Arquivos instalados.'
}
finally {
    if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force -ErrorAction SilentlyContinue }
}

# ---------------------------------------------------------------------------------------------
Info 'Criando atalhos…'
New-Atalho $AtalhoMenu $AppExe (Split-Path $AppExe) 'Acompanhe a cotação FIPE dos seus veículos'
if ($AtalhoAreaDeTrabalho) { New-Atalho $AtalhoDesktop $AppExe (Split-Path $AppExe) 'Acompanhe a cotação FIPE dos seus veículos' }
Ok 'Atalho criado no Menu Iniciar.'

Info 'Registrando em "Aplicativos instalados"…'
$powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$tamanhoKb = [int]((Get-ChildItem $Prefix -Recurse -File | Measure-Object -Property Length -Sum).Sum / 1KB)
New-Item -Path $ChaveUninstall -Force | Out-Null
$textos = @{
    DisplayName     = 'AutoFipe'
    DisplayIcon     = "$AppExe,0"
    Publisher       = 'AutoFipe'
    InstallLocation = $Prefix
    InstallDate     = (Get-Date -Format 'yyyyMMdd')
    UninstallString = "`"$powershell`" -NoProfile -ExecutionPolicy Bypass -File `"$Prefix\uninstall.ps1`" -Pausar"
}
foreach ($k in $textos.Keys) { New-ItemProperty -Path $ChaveUninstall -Name $k -Value $textos[$k] -PropertyType String -Force | Out-Null }
foreach ($k in 'NoModify', 'NoRepair') { New-ItemProperty -Path $ChaveUninstall -Name $k -Value 1 -PropertyType DWord -Force | Out-Null }
New-ItemProperty -Path $ChaveUninstall -Name 'EstimatedSize' -Value $tamanhoKb -PropertyType DWord -Force | Out-Null
Ok 'Registrado.'

# ---------------------------------------------------------------------------------------------
$modo = 'nenhum'
if (-not $SemTarefa) {
    Info 'Configurando o Worker para iniciar no logon…'
    $usuario = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    try {
        $acao      = New-ScheduledTaskAction -Execute $WorkerExe -WorkingDirectory $WorkerDir
        $gatilho   = New-ScheduledTaskTrigger -AtLogOn -User $usuario
        $principal = New-ScheduledTaskPrincipal -UserId $usuario -LogonType Interactive -RunLevel Limited
        $config    = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
                        -StartWhenAvailable -MultipleInstances IgnoreNew `
                        -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) `
                        -ExecutionTimeLimit ([TimeSpan]::Zero)
        Register-ScheduledTask -TaskName $NomeTarefa -Action $acao -Trigger $gatilho -Principal $principal `
            -Settings $config -Description 'AutoFipe: busca mensal das cotações FIPE.' -Force | Out-Null
        Start-ScheduledTask -TaskName $NomeTarefa
        # Uma instalação anterior pode ter usado a pasta Inicializar: evita duas instâncias.
        if (Test-Path $AtalhoStartup) { Remove-Item $AtalhoStartup -Force }
        $modo = 'tarefa'
    }
    catch {
        Aviso "Não foi possível criar a tarefa agendada: $($_.Exception.Message)"
        Aviso 'Usando um atalho na pasta Inicializar (sem reinício automático em caso de falha).'
        New-Atalho $AtalhoStartup $WorkerExe $WorkerDir 'AutoFipe Worker: busca mensal das cotações FIPE'
        Start-Process -FilePath $WorkerExe -WorkingDirectory $WorkerDir
        $modo = 'inicializar'
    }

    $ativo = $false
    for ($i = 0; $i -lt 20 -and -not $ativo; $i++) {
        Start-Sleep -Milliseconds 500
        $ativo = @(Get-Process -Name 'AutoFipe.Worker' -ErrorAction SilentlyContinue | Where-Object { Test-NaInstalacao $_ }).Count -gt 0
    }
    if ($ativo) { Ok 'Worker em execução e configurado para iniciar no logon.' }
    else { Aviso 'O Worker não parece estar em execução. Veja o Visualizador de Eventos (Logs do Windows > Aplicativo).' }
}

# ---------------------------------------------------------------------------------------------
Write-Host ''
Info 'AutoFipe instalado!'
Write-Host "    App:       Menu Iniciar → AutoFipe"
Write-Host "    Arquivos:  $Prefix"
Write-Host "    Dados:     $Dados\autofipe.db"
switch ($modo) {
    'tarefa'      { Write-Host "    Worker:    tarefa agendada '$NomeTarefa' (Agendador de Tarefas), inicia no logon" }
    'inicializar' { Write-Host "    Worker:    atalho na pasta Inicializar, inicia no logon" }
}
Write-Host '    Desinstalar: Configurações → Aplicativos → AutoFipe, ou .\uninstall.ps1'
