[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{64}$')][string]$ExpectedFreeze,
    [Parameter(Mandatory)][string]$Python
)
$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
$runtime = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'CriptoDashDemo\tsmom60-forward-v1'
$journalDir = Join-Path ([Environment]::GetFolderPath('UserProfile')) 'backup-config-local\cryptodash-forward-paper\btc60-v1'
$configPath = Join-Path $runtime 'paper.config.json'
$manifest = Join-Path $source 'FREEZE.json'
$taskName = 'CriptoDash-BTC60-Forward-Paper-v1'
if ((Get-FileHash -LiteralPath $manifest).Hash -ne $ExpectedFreeze) { throw 'Wrong freeze hash' }
if (-not (Test-Path -LiteralPath $Python -PathType Leaf)) { throw 'Python executable missing' }
$freeze = Get-Content -Raw -Encoding UTF8 -LiteralPath $manifest | ConvertFrom-Json
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Copy-Verified([string]$name, [string]$sha) {
    if ($name -match '(^[\\/]|:|\.\.)') { throw "Unexpected release path $name" }
    $from = Join-Path $source $name
    $dest = Join-Path $runtime $name
    if ((Get-FileHash -LiteralPath $from).Hash -ne $sha) { throw "Source changed $name" }
    if (Test-Path -LiteralPath $dest) {
        if ((Get-FileHash -LiteralPath $dest).Hash -ne $sha) { throw "Installed file differs $name" }
    } else {
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest)) | Out-Null
        [IO.File]::Copy($from, $dest, $false)
    }
}
foreach ($entry in $freeze.files.PSObject.Properties) { Copy-Verified $entry.Name $entry.Value }
Copy-Verified 'FREEZE.json' $ExpectedFreeze
if (-not (Test-Path -LiteralPath $configPath)) {
    $config = [ordered]@{armed=$true;d0=$freeze.d0;journal_dir=$journalDir;freeze_sha256=$ExpectedFreeze;
                        real_money_enabled=$false;testnet_enabled=$false;global_daily_budget_usd=10}
    [IO.File]::WriteAllText($configPath, ($config | ConvertTo-Json), $utf8)
}
$installed = Get-Content -Raw -LiteralPath $configPath | ConvertFrom-Json
if ($installed.freeze_sha256 -ne $ExpectedFreeze -or $installed.journal_dir -ne $journalDir) {
    throw 'Another experiment already owns this installation'
}
$service = Join-Path $runtime 'scripts\service.py'
& $Python -I -B $service arm --config $configPath
if ($LASTEXITCODE -ne 0) { throw 'Registration failed' }
$arguments = '-I -B "' + $service + '" tick --config "' + $configPath + '"'
$backgroundPython = Join-Path ([IO.Path]::GetDirectoryName($Python)) 'pythonw.exe'
if (-not (Test-Path -LiteralPath $backgroundPython -PathType Leaf)) { throw 'Windowless Python runtime missing' }
$action = New-ScheduledTaskAction -Execute $backgroundPython -Argument $arguments -WorkingDirectory $runtime
$user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -WakeToRun -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 12) -Hidden
$first = (Get-Date).Date.AddMinutes(1)
$regular = New-ScheduledTaskTrigger -Once -At $first -RepetitionInterval (New-TimeSpan -Minutes 5)
$login = New-ScheduledTaskTrigger -AtLogOn -User $user
$existing = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
if ($existing) {
    if ($existing.Actions.Count -ne 1 -or $existing.Actions[0].Execute -ne $backgroundPython -or $existing.Actions[0].Arguments -cne $arguments) {
        throw 'Task name is already occupied by another command'
    }
    if ($existing.State -eq 'Disabled' -or $existing.Settings.MultipleInstances -ne 'IgnoreNew' -or
        -not $existing.Settings.StartWhenAvailable -or -not $existing.Settings.WakeToRun -or
        @($existing.Triggers | Where-Object { $_.Repetition.Interval -eq 'PT5M' }).Count -ne 1 -or
        $existing.Principal.LogonType -notin @('S4U','Interactive')) {
        throw 'Installed scheduler settings differ from this registration'
    }
} else {
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType S4U -RunLevel Limited
    try {
        $boot = New-ScheduledTaskTrigger -AtStartup
        Register-ScheduledTask -TaskName $taskName -Action $action -Trigger @($regular,$boot,$login) -Principal $principal -Settings $settings -ErrorAction Stop | Out-Null
    } catch {
        Write-Warning "Windows disallowed unattended S4U registration. Installing for interactive logon."
        $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
        Register-ScheduledTask -TaskName $taskName -Action $action -Trigger @($regular,$login) -Principal $principal -Settings $settings -ErrorAction Stop | Out-Null
    }
}
Start-ScheduledTask -TaskName $taskName
(Get-ScheduledTask -TaskName $taskName).Principal | Select-Object UserId,LogonType,RunLevel
