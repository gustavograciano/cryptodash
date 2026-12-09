$ErrorActionPreference='Stop'
$backupRoot=Join-Path $env:USERPROFILE 'backup-config-local'
$guardRoot=Join-Path $backupRoot 'cryptodash-retirement'
New-Item -ItemType Directory -Path $guardRoot -Force | Out-Null
foreach($fileName in @('Guard.ps1','deadline.json','report.py')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $fileName) -Destination (Join-Path $guardRoot $fileName) -Force }
$config=Get-Content -LiteralPath (Join-Path $guardRoot 'deadline.json') -Raw | ConvertFrom-Json
$runtimeBase=[IO.Path]::GetFullPath((Join-Path $env:USERPROFILE 'AppData\Local\CriptoDashDemo'))
foreach($phase in $config.phases) {
    $runtimePath=[IO.Path]::GetFullPath((Join-Path $runtimeBase $phase.runtime))
    if((Split-Path -Parent $runtimePath) -ne $runtimeBase){throw 'Runtime path escaped parent'}
    foreach($launcherName in @('serve-demo.py','start-parallel-local.py','Iniciar.ps1')) {
        $launcherPath=Join-Path $runtimePath $launcherName
        if(-not(Test-Path -LiteralPath $launcherPath)){continue}
        $content=Get-Content -LiteralPath $launcherPath -Raw
        if($content.Contains('CRYPTODASH_DEADLINE_20261215')){continue}
        Copy-Item -LiteralPath $launcherPath -Destination (Join-Path $guardRoot ($phase.runtime+'-'+$launcherName+'.before'))
        if($launcherName.EndsWith('.py')) {
            if($content.Contains('from __future__')){throw 'Review launcher future-import position before patching'}
            $prefix="# CRYPTODASH_DEADLINE_20261215`nimport time as _retirement_time`nif int(_retirement_time.time()*1000) >= 1797367759634: raise SystemExit('Experimento encerrado em 15/12/2026; sem prorrogacao.')`n"
        } else {
            $prefix="# CRYPTODASH_DEADLINE_20261215`nif ([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() -ge 1797367759634) { throw 'Experimento encerrado em 15/12/2026; sem prorrogacao.' }`n"
        }
        [IO.File]::WriteAllText($launcherPath,$prefix+$content,[Text.UTF8Encoding]::new($false))
    }
}
$action=New-ScheduledTaskAction -Execute 'powershell.exe' -Argument ('-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "'+(Join-Path $guardRoot 'Guard.ps1')+'"')
# Trigger at the millisecond deadline rounded up, never end the frozen test early.
$deadline=[DateTimeOffset]::FromUnixTimeMilliseconds($config.deadlineEpochMs).LocalDateTime.AddSeconds(1)
$trigger=New-ScheduledTaskTrigger -Once -At $deadline -RepetitionInterval (New-TimeSpan -Minutes 1) -RepetitionDuration (New-TimeSpan -Days 7)
$logon=New-ScheduledTaskTrigger -AtLogOn -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name)
$settings=New-ScheduledTaskSettingsSet -StartWhenAvailable -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 2) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
Register-ScheduledTask -TaskName 'CriptoDash-End-Frozen-15m' -Action $action -Trigger @($trigger,$logon) -Settings $settings -Description 'Encerra os tres testes paper congelados e exporta resultado liquido; nunca envia ordens.' -Force | Out-Null
Get-ScheduledTask -TaskName 'CriptoDash-End-Frozen-15m' | Select-Object TaskName,State
Get-ScheduledTaskInfo -TaskName 'CriptoDash-End-Frozen-15m' | Select-Object NextRunTime
