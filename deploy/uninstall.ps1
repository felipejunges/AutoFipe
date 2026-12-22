<#
.SYNOPSIS
    Desinstala o AutoFipe do usuário atual, no Windows (o que o install.ps1 instalou).

.DESCRIPTION
    - Remove a tarefa agendada do Worker (ou o atalho na pasta Inicializar)
    - Fecha o App e o Worker, se estiverem em execução
    - Remove os arquivos, os atalhos e a entrada em "Aplicativos instalados"

    O banco de dados (veículos, cotações e log) é PRESERVADO, a menos que se use -RemoverDados.

.PARAMETER RemoverDados
    Apaga também %LOCALAPPDATA%\AutoFipe (banco de dados e preferências). Irreversível.

.PARAMETER Sim
    Não pede confirmação.

.PARAMETER Pausar
    Espera um Enter antes de fechar (usado pela desinstalação via "Aplicativos instalados").

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\uninstall.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\uninstall.ps1 -RemoverDados
#>
[CmdletBinding()]
param(
    [switch]$RemoverDados,
    [switch]$Sim,
    [switch]$Pausar
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Info([string]$m)  { Write-Host "==> $m" -ForegroundColor Cyan }
function Ok([string]$m)    { Write-Host " √  $m" -ForegroundColor Green }
function Aviso([string]$m) { Write-Host " !  $m" -ForegroundColor Yellow }
function Fim([int]$codigo) {
    if ($Pausar) { [void](Read-Host 'Pressione Enter para fechar') }
    exit $codigo
}
function Falha([string]$m) { Write-Host " X  $m" -ForegroundColor Red; Fim 1 }

if ($PSVersionTable.PSEdition -eq 'Core' -and -not $IsWindows) {
    Falha 'Este script é para Windows. No Linux, use ./uninstall.sh.'
}

$NomeTarefa     = 'AutoFipe Worker'
$ChaveUninstall = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AutoFipe'
$AtalhoMenu     = Join-Path ([Environment]::GetFolderPath('Programs')) 'AutoFipe.lnk'
$AtalhoDesktop  = Join-Path ([Environment]::GetFolderPath('Desktop')) 'AutoFipe.lnk'
$AtalhoStartup  = Join-Path ([Environment]::GetFolderPath('Startup')) 'AutoFipe Worker.lnk'
$Dados          = Join-Path $env:LOCALAPPDATA 'AutoFipe'

# Pasta da instalação: variável, a pasta deste script (cópia instalada) ou o padrão.
if ($env:AUTOFIPE_PREFIX) { $Prefix = $env:AUTOFIPE_PREFIX }
elseif (Test-Path (Join-Path $PSScriptRoot 'app\AutoFipe.App.exe')) { $Prefix = $PSScriptRoot }
else { $Prefix = Join-Path $env:LOCALAPPDATA 'Programs\AutoFipe' }
$Prefix = [IO.Path]::GetFullPath($Prefix).TrimEnd('\')

# Proteção: só remove a pasta se ela parecer mesmo ser uma instalação do AutoFipe.
if ((Test-Path $Prefix) -and
    -not (Test-Path (Join-Path $Prefix 'app\AutoFipe.App.exe')) -and
    -not (Test-Path (Join-Path $Prefix 'worker\AutoFipe.Worker.exe'))) {
    Falha "$Prefix não parece ser uma instalação do AutoFipe; nada foi removido."
}

function Confirmar([string]$pergunta) {
    if ($Sim) { return $true }
    $resp = Read-Host "$pergunta [s/N]"
    return $resp -match '^(s|sim)$'
}

Write-Host 'Serão removidos:'
Write-Host "    - tarefa agendada '$NomeTarefa'"
Write-Host "    - $Prefix"
Write-Host '    - atalhos e a entrada em "Aplicativos instalados"'
if ($RemoverDados) { Write-Host "    - DADOS em $Dados (banco de dados, cotações e log) — IRREVERSÍVEL" -ForegroundColor Yellow }
else { Write-Host "  O banco de dados em $Dados será mantido." }
if (-not (Confirmar 'Continuar?')) { Write-Host 'Cancelado.'; Fim 0 }

# Sai da pasta da instalação para não travá-la (a desinstalação pode rodar a partir dela).
Set-Location ([IO.Path]::GetTempPath())

# ---------------------------------------------------------------------------------------------
if (Get-ScheduledTask -TaskName $NomeTarefa -ErrorAction SilentlyContinue) {
    Info 'Removendo a tarefa agendada…'
    Stop-ScheduledTask -TaskName $NomeTarefa -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskName $NomeTarefa -Confirm:$false
    Ok 'Tarefa removida.'
}
if (Test-Path $AtalhoStartup) { Remove-Item $AtalhoStartup -Force }

$procs = @(Get-Process -Name 'AutoFipe.Worker', 'AutoFipe.App' -ErrorAction SilentlyContinue | Where-Object {
    try { $_.Path -and $_.Path.StartsWith("$Prefix\", [StringComparison]::OrdinalIgnoreCase) } catch { $false }
})
foreach ($p in $procs) {
    Info "Encerrando $($p.ProcessName) (PID $($p.Id))…"
    Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
}
if ($procs.Count -gt 0) { Start-Sleep -Seconds 2 }

Info 'Removendo arquivos e atalhos…'
foreach ($a in $AtalhoMenu, $AtalhoDesktop) { if (Test-Path $a) { Remove-Item $a -Force } }
if (Test-Path $ChaveUninstall) { Remove-Item $ChaveUninstall -Recurse -Force }
if (Test-Path $Prefix) {
    try { Remove-Item $Prefix -Recurse -Force }
    catch { Aviso "Não foi possível remover tudo em $Prefix ($($_.Exception.Message)). Apague a pasta manualmente." }
}
Ok 'App, Worker e atalhos removidos.'

if ($RemoverDados) {
    if (Test-Path $Dados) {
        if ($Sim -or (Confirmar "Apagar DEFINITIVAMENTE o banco de dados em ${Dados}?")) {
            Remove-Item $Dados -Recurse -Force
            Ok 'Dados removidos.'
        }
        else { Aviso "Dados mantidos em $Dados." }
    }
}
elseif (Test-Path $Dados) {
    Write-Host "  Dados mantidos em $Dados (use -RemoverDados para apagá-los)."
}

Write-Host ''
Info 'AutoFipe desinstalado.'
Fim 0
