#Requires -Version 5.1
<#
.SYNOPSIS
    Installa, aggiorna o disinstalla Vedetta Agent (D-14, docs/10-deploy-agent-gpo.md).

.DESCRIPTION
    Pensato per lo script di avvio del computer da GPO (gira come SYSTEM), funziona anche a mano
    da PowerShell come amministratore. Legge il pacchetto dalla cartella Agent accanto allo script.
      1. verifica Windows x64 e .NET Framework 4.7.2 (Release >= 461808);
      2. se la versione del pacchetto coincide con quella installata non fa nulla;
      3. altrimenti ferma il servizio, copia i file in C:\Program Files\Vedetta\Agent, crea o aggiorna
         il servizio VedettaAgent (avvio automatico ritardato, LocalSystem, riavvio dopo 1 minuto ai
         primi tre errori) e avvia il servizio.
      Ogni volta, prima di tutto, protegge C:\ProgramData\Vedetta (proprietario Administrators,
      accesso solo a SYSTEM e Administrators, nessuna junction): se non e' sicura la sposta da parte.
    Log in C:\ProgramData\Vedetta\Logs\setup.log.
    Lo script non scarica nulla dal server Vedetta: arriva dalla condivisione di dominio.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-VedettaAgent.ps1 -ServerUrl https://192.168.1.50 -EnrollmentToken xxxx -Group Server -CertThumbprint <impronta>
    A mano: -ExecutionPolicy Bypass serve se lo script viene da uno zip scaricato (non e' firmato).
.EXAMPLE
    .\Install-VedettaAgent.ps1                      # come script di avvio GPO: configurazione dal registro di policy
.EXAMPLE
    .\Install-VedettaAgent.ps1 -Uninstall -RemoveData
#>
[CmdletBinding()]
param(
    [string]$ServerUrl,
    [string]$EnrollmentToken,
    [string]$Group,
    [string]$CertThumbprint,
    [string]$PackagePath,
    [switch]$Force,
    [switch]$Uninstall,
    [switch]$RemoveData
)

$ErrorActionPreference = 'Stop'

$ServiceName = 'VedettaAgent'
$DisplayName = 'Vedetta Agent'
$MinRelease  = 461808   # .NET Framework 4.7.2
$DataDir     = Join-Path $env:ProgramData 'Vedetta'
$LogDir      = Join-Path $DataDir 'Logs'
$LogFile     = Join-Path $LogDir 'setup.log'
$LocalKey    = 'HKLM:\SOFTWARE\Vedetta\Agent'

# SYSTEM (S-1-5-18) e Administrators (S-1-5-32-544): gli unici ammessi su C:\ProgramData\Vedetta.
$TrustedSids = @('S-1-5-18', 'S-1-5-32-544')

# Finche' la cartella dati non e' protetta il log resta in memoria: scriverci prima vorrebbe dire
# scrivere come SYSTEM in una cartella che un utente potrebbe aver preparato apposta.
$script:LogReady = $false
$script:LogBuffer = New-Object System.Collections.Generic.List[string]

function Write-Log([string]$Message, [string]$Level = 'INF') {
    $line = '{0} [{1}] {2}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Level, $Message
    if ($script:LogReady) {
        try { Add-Content -LiteralPath $LogFile -Value $line -Encoding UTF8 } catch { }
    } else {
        $script:LogBuffer.Add($line)
    }
    Write-Host $line
}

function Enable-FileLog {
    if (-not (Test-Path -LiteralPath $LogDir)) { New-Item -ItemType Directory -Path $LogDir -Force | Out-Null }
    try { if ($script:LogBuffer.Count -gt 0) { Add-Content -LiteralPath $LogFile -Value $script:LogBuffer -Encoding UTF8 } } catch { }
    $script:LogBuffer.Clear()
    $script:LogReady = $true
}

function Test-ReparsePoint([string]$Path) {
    # Junction e collegamenti simbolici, cercati senza seguirli (Get-ChildItem -Recurse di PowerShell 5.1 le segue).
    $attributes = [IO.File]::GetAttributes($Path)
    if ($attributes -band [IO.FileAttributes]::ReparsePoint) { return $true }
    if (-not ($attributes -band [IO.FileAttributes]::Directory)) { return $false }
    foreach ($child in [IO.Directory]::GetFileSystemEntries($Path)) {
        if (Test-ReparsePoint $child) { return $true }
    }
    return $false
}

function Get-DataDirProblem {
    if (-not (Test-Path -LiteralPath $DataDir)) { return $null }
    if ([IO.File]::GetAttributes($DataDir) -band [IO.FileAttributes]::ReparsePoint) { return "e' un collegamento (junction)" }
    $owner = (Get-Acl -LiteralPath $DataDir).GetOwner([Security.Principal.SecurityIdentifier]).Value
    if ($TrustedSids -notcontains $owner) { return "ha un proprietario non attendibile ($owner)" }
    if (Test-ReparsePoint $DataDir) { return 'contiene collegamenti (junction)' }
    return $null
}

function Invoke-Native([string]$Exe, [string[]]$Arguments) {
    # Con ErrorActionPreference = Stop, PowerShell 5.1 trasforma la prima riga che un programma esterno scrive
    # su stderr (2>&1) in un errore che interrompe lo script: si perdono il resto dell'output e il codice di uscita.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $lines = & $Exe @Arguments 2>&1 | ForEach-Object { "$_".Trim() } | Where-Object { $_ }
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
    }
    return [pscustomobject]@{ ExitCode = $code; Output = ($lines -join ' | ') }
}

function Invoke-Icacls([string[]]$Arguments) {
    $result = Invoke-Native "$env:WINDIR\System32\icacls.exe" (@($DataDir) + $Arguments + @('/T', '/C', '/L', '/Q'))
    if ($result.ExitCode -ne 0) { throw "icacls $($Arguments -join ' ') su $DataDir non riuscito (codice $($result.ExitCode)): $($result.Output)" }
}

function Protect-DataDir {
    Invoke-Icacls @('/setowner', '*S-1-5-32-544')
    Invoke-Icacls @('/inheritance:r', '/grant:r', '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F')
}

function Move-DataDirAside([string]$Reason) {
    # Il servizio tiene aperti i suoi log: con file aperti la cartella non si puo' spostare.
    Stop-AgentService
    $aside = '{0}.non-attendibile-{1}' -f $DataDir, (Get-Date -Format 'yyyyMMddHHmmss')
    try {
        [IO.Directory]::Move($DataDir, $aside)
    } catch {
        throw "$DataDir $Reason e non si riesce a spostarla ($($_.Exception.Message)): rinominarla a mano e rilanciare lo script."
    }
    Write-Log "$DataDir $Reason`: spostata in $aside e ricreata (l'agent si registrera' di nuovo)" 'AVV'
}

function Initialize-DataDir {
    # Un utente qualsiasi puo' creare cartelle in ProgramData: se C:\ProgramData\Vedetta l'ha creata
    # lui (o contiene junction) la si sposta da parte e se ne crea una nuova. state.json contiene la
    # chiave API cifrata con DPAPI di macchina: chi lo legge puo' impersonare l'agent.
    # Stesso trattamento se i permessi non si possono correggere (es. file con elenco di accesso vuoto,
    # lasciati da un'installazione interrotta): anche gli amministratori ricevono "Accesso negato".
    for ($attempt = 1; $attempt -le 2; $attempt++) {
        try { $problem = Get-DataDirProblem } catch { $problem = "non si riesce a controllare ($($_.Exception.Message))" }
        if ($problem) { Move-DataDirAside $problem }
        if (-not (Test-Path -LiteralPath $DataDir)) {
            # Creata gia' con le ACL giuste: nessun momento in cui altri possano scriverci.
            $security = New-Object Security.AccessControl.DirectorySecurity
            $security.SetAccessRuleProtection($true, $false)
            foreach ($sid in $TrustedSids) {
                $rule = New-Object Security.AccessControl.FileSystemAccessRule(
                    (New-Object Security.Principal.SecurityIdentifier $sid), 'FullControl', 'ContainerInherit, ObjectInherit', 'None', 'Allow')
                $security.AddAccessRule($rule)
            }
            [IO.Directory]::CreateDirectory($DataDir, $security) | Out-Null
        }
        try {
            Protect-DataDir
        } catch {
            if ($attempt -eq 2) { throw }
            Move-DataDirAside "ha permessi che non si possono correggere ($($_.Exception.Message))"
            continue
        }
        # Da qui in poi solo SYSTEM e Administrators possono scrivere: un ultimo controllo e basta.
        if (-not (Test-ReparsePoint $DataDir)) {
            foreach ($dir in @($LogDir, (Join-Path $DataDir 'Queue'))) {
                if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
            }
            return
        }
    }
    throw "Impossibile preparare $DataDir in modo sicuro: controllare chi la modifica."
}

function Stop-AgentService {
    $svc = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
    if (-not $svc) { return }
    if ($svc.Status -ne 'Stopped') {
        Write-Log "Arresto del servizio $ServiceName"
        Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue
        try { $svc.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(40)) } catch { }
    }
    # Se il processo non si ferma entro il tempo, lo si chiude: altrimenti i file restano bloccati.
    Get-Process -Name 'Vedetta.Agent' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 1
}

function Invoke-Sc([string[]]$Arguments) {
    $result = Invoke-Native "$env:WINDIR\System32\sc.exe" $Arguments
    if ($result.ExitCode -ne 0) { throw "sc.exe $($Arguments -join ' ') non riuscito (codice $($result.ExitCode)): $($result.Output)" }
}

try {
    # Su Windows a 64 bit lo script deve girare in PowerShell a 64 bit (Program Files e registro corretti).
    if ([Environment]::Is64BitOperatingSystem -and -not [Environment]::Is64BitProcess) {
        $ps64 = Join-Path $env:WINDIR 'sysnative\WindowsPowerShell\v1.0\powershell.exe'
        $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath)
        foreach ($p in $PSBoundParameters.GetEnumerator()) {
            if ($p.Value -is [System.Management.Automation.SwitchParameter]) {
                if ($p.Value.IsPresent) { $arguments += "-$($p.Key)" }
            } else {
                $arguments += "-$($p.Key)"; $arguments += "$($p.Value)"
            }
        }
        & $ps64 @arguments
        exit $LASTEXITCODE
    }

    $InstallDir = Join-Path $env:ProgramFiles 'Vedetta\Agent'
    $ExePath = Join-Path $InstallDir 'Vedetta.Agent.exe'

    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Serve PowerShell come amministratore (o lo script di avvio GPO, che gira come SYSTEM).'
    }

    # ------------------------------------------------------------------ disinstallazione
    if ($Uninstall) {
        if (-not $RemoveData) { Initialize-DataDir; Enable-FileLog }
        Write-Log 'Disinstallazione di Vedetta Agent'
        Stop-AgentService
        if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
            Invoke-Sc @('delete', $ServiceName)
            Write-Log "Servizio $ServiceName eliminato"
        }
        if (Test-Path -LiteralPath $InstallDir) { Remove-Item -LiteralPath $InstallDir -Recurse -Force }
        $vendorDir = Split-Path -Parent $InstallDir
        if ((Test-Path -LiteralPath $vendorDir) -and -not (Get-ChildItem -LiteralPath $vendorDir -Force)) { Remove-Item -LiteralPath $vendorDir -Force }
        if (Test-Path $LocalKey) { Remove-Item -Path $LocalKey -Recurse -Force }
        if ($RemoveData) {
            Write-Log "Eliminazione di $DataDir (log compresi)"
            # rmdir elimina le junction senza entrare nella cartella a cui puntano (Remove-Item -Recurse di PS 5.1 le segue).
            if (Test-Path -LiteralPath $DataDir) { & "$env:WINDIR\System32\cmd.exe" /d /c rmdir /s /q "$DataDir" }
            Write-Host 'Vedetta Agent disinstallato, dati eliminati.'
        } else {
            Write-Log "Disinstallazione completata ($DataDir conservata; usare -RemoveData per eliminarla)"
        }
        exit 0
    }

    # ------------------------------------------------------------------ cartella dati e log
    Initialize-DataDir
    Enable-FileLog

    # ------------------------------------------------------------------ prerequisiti
    if (-not [Environment]::Is64BitOperatingSystem) { throw 'Vedetta Agent richiede Windows a 64 bit.' }

    $release = (Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -Name Release -ErrorAction SilentlyContinue).Release
    if (-not $release -or [int]$release -lt $MinRelease) {
        throw ".NET Framework 4.7.2 o successivo non presente (Release = $release, minimo $MinRelease): installarlo e riavviare."
    }

    if (-not $PackagePath) { $PackagePath = Join-Path $PSScriptRoot 'Agent' }
    $packageExe = Join-Path $PackagePath 'Vedetta.Agent.exe'
    $packageVersionFile = Join-Path $PackagePath 'version.txt'
    if (-not (Test-Path -LiteralPath $packageExe) -or -not (Test-Path -LiteralPath $packageVersionFile)) {
        throw "Pacchetto non trovato o incompleto in $PackagePath (servono Vedetta.Agent.exe e version.txt)."
    }
    $newVersion = (Get-Content -LiteralPath $packageVersionFile -TotalCount 1).Trim()

    # ------------------------------------------------------------------ configurazione manuale
    $settingsChanged = $false
    $values = [ordered]@{ ServerUrl = $ServerUrl; EnrollmentToken = $EnrollmentToken; Group = $Group; CertThumbprint = $CertThumbprint }
    if ($ServerUrl -and $ServerUrl -notmatch '^https://') { throw "ServerUrl deve iniziare con https:// (es. https://192.168.1.50)." }
    if ($CertThumbprint) {
        $clean = ($CertThumbprint -replace '[^0-9A-Fa-f]', '').ToUpperInvariant()
        if ($clean.Length -ne 64) { throw 'CertThumbprint deve essere l''impronta SHA-256 (64 caratteri esadecimali) della CA radice di Caddy.' }
        $values.CertThumbprint = $clean
    }
    foreach ($name in @($values.Keys)) {
        if (-not $values[$name]) { continue }
        if (-not (Test-Path $LocalKey)) { New-Item -Path $LocalKey -Force | Out-Null }
        Set-ItemProperty -Path $LocalKey -Name $name -Value ([string]$values[$name]) -Type String
        $settingsChanged = $true
        $shown = if ($name -eq 'EnrollmentToken') { '(nascosto)' } else { $values[$name] }
        Write-Log "Impostato $name = $shown in $LocalKey"
    }

    # ------------------------------------------------------------------ versione
    $installedVersionFile = Join-Path $InstallDir 'version.txt'
    $installedVersion = if (Test-Path -LiteralPath $installedVersionFile) { (Get-Content -LiteralPath $installedVersionFile -TotalCount 1).Trim() } else { '' }
    $service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue

    if (-not $Force -and $service -and $installedVersion -eq $newVersion -and (Test-Path -LiteralPath $ExePath)) {
        if ($service.Status -ne 'Running') {
            Write-Log "Versione $newVersion gia' installata, servizio fermo: avvio"
            Start-Service -Name $ServiceName
        } elseif ($settingsChanged) {
            Write-Log "Versione $newVersion gia' installata: riavvio del servizio per la nuova configurazione"
            Restart-Service -Name $ServiceName -Force
        }
        exit 0
    }

    Write-Log "Installazione di Vedetta Agent $newVersion (installata: $(if ($installedVersion) { $installedVersion } else { 'nessuna' })) da $PackagePath"

    # ------------------------------------------------------------------ copia dei file
    Stop-AgentService
    if (Test-Path -LiteralPath $InstallDir) {
        Get-ChildItem -LiteralPath $InstallDir -Force | Remove-Item -Recurse -Force
    } else {
        New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
    }
    Copy-Item -Path (Join-Path $PackagePath '*') -Destination $InstallDir -Recurse -Force
    # Lo zip scaricato dal browser marca i file come "da internet" e la copia porta con se' il segno:
    # lo si toglie, cosi' Windows non tratta exe e DLL del servizio come file scaricati.
    Get-ChildItem -LiteralPath $InstallDir -Recurse -File | Unblock-File -ErrorAction SilentlyContinue
    Write-Log "File copiati in $InstallDir"

    # ------------------------------------------------------------------ servizio
    $binPath = '"' + $ExePath + '"'
    if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
        Invoke-Sc @('config', $ServiceName, 'binPath=', $binPath, 'start=', 'delayed-auto', 'obj=', 'LocalSystem', 'DisplayName=', $DisplayName)
    } else {
        Invoke-Sc @('create', $ServiceName, 'binPath=', $binPath, 'start=', 'delayed-auto', 'obj=', 'LocalSystem', 'DisplayName=', $DisplayName)
        Write-Log "Servizio $ServiceName creato"
    }
    Invoke-Sc @('description', $ServiceName, 'Vedetta: invia al server di monitoraggio lo stato di questo computer (volumi, inventario).')
    # Riavvio automatico dopo 1 minuto ai primi tre errori; contatore azzerato dopo un giorno.
    Invoke-Sc @('failure', $ServiceName, 'reset=', '86400', 'actions=', 'restart/60000/restart/60000/restart/60000')
    # Le azioni di ripristino valgono anche quando l'agent si ferma da solo con un errore (es. cartella dati non sicura).
    Invoke-Sc @('failureflag', $ServiceName, '1')

    Start-Service -Name $ServiceName
    Write-Log "Vedetta Agent $newVersion installato e avviato. Log dell'agent in $LogDir"
    exit 0
}
catch {
    Write-Log "ERRORE: $($_.Exception.Message)" 'ERR'
    exit 1
}
