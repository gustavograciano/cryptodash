$ErrorActionPreference = 'Stop'
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'deadline.json') -Raw | ConvertFrom-Json
if ([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() -lt $config.deadlineEpochMs) { exit 0 }
$runtimeBase = [IO.Path]::GetFullPath((Join-Path $env:USERPROFILE 'AppData\Local\CriptoDashDemo'))
foreach ($phase in $config.phases) {
    $runtimePath = [IO.Path]::GetFullPath((Join-Path $runtimeBase $phase.runtime))
    if ((Split-Path -Parent $runtimePath) -ne $runtimeBase) { throw 'Runtime path escaped allowed parent' }
    # Stop launchers first so they cannot revive the API. Leave the static web server alone.
    $matches = Get-CimInstance Win32_Process | Where-Object {
        $_.CommandLine -and $_.CommandLine.Contains($runtimePath) -and
        ($_.CommandLine.Contains('CryptoDash.Api.dll') -or $_.CommandLine.Contains('serve-demo.py') -or $_.CommandLine.Contains('start-parallel-local.py'))
    } | Sort-Object @{Expression={if($_.Name -eq 'dotnet.exe'){1}else{0}}}
    foreach ($taskProcess in $matches) { Stop-Process -Id $taskProcess.ProcessId -Force -ErrorAction SilentlyContinue }
}
$finalPath = Join-Path $PSScriptRoot 'final-15m.json'
if (-not (Test-Path -LiteralPath $finalPath)) {
    $pythonPath = Join-Path $env:USERPROFILE 'AppData\Local\Programs\Python\Python313\python.exe'
    & $pythonPath -I (Join-Path $PSScriptRoot 'report.py') --backup (Join-Path $env:USERPROFILE 'backup-config-local') --output $finalPath --final
    if ($LASTEXITCODE -ne 0) { throw 'Final report failed; retry at next guard execution' }
}
