param(
    [switch]$Authenticated,
    [string]$CredentialsFile = 'C:\Users\gusta\backup-config-local\cryptodash-testnet.env',
    [string]$DatabasePath = 'C:\Users\gusta\backup-config-local\cryptodash-testnet-probe.db',
    [string]$Output = ''
)
$ErrorActionPreference = 'Stop'
$spotImported = @{}
$spotPrevious = @{}
if ($Authenticated) {
    if (!(Test-Path -LiteralPath $CredentialsFile)) { throw 'Arquivo de credenciais Spot Testnet ausente; não use chaves de produção.' }
    $spotAllowedNames = @('BinanceSpotTestnet__ApiKey', 'BinanceSpotTestnet__ApiSecret')
    foreach ($spotLine in Get-Content -LiteralPath $CredentialsFile) {
        if ($spotLine -match '^\s*(BinanceSpotTestnet__ApiKey|BinanceSpotTestnet__ApiSecret)\s*=\s*(.+?)\s*$') {
            $spotName = $Matches[1]; $spotValue = $Matches[2].Trim().Trim('"').Trim("'")
            if ($spotAllowedNames -contains $spotName) { $spotImported[$spotName] = $spotValue }
        }
    }
    foreach ($spotName in $spotAllowedNames) {
        if (!$spotImported.ContainsKey($spotName) -or [string]::IsNullOrWhiteSpace($spotImported[$spotName])) { throw 'O arquivo deve conter as duas credenciais exclusivas de teste.' }
        $spotPrevious[$spotName] = [Environment]::GetEnvironmentVariable($spotName, 'Process')
    }
}
try {
    if ($Authenticated) { foreach ($spotName in $spotAllowedNames) { [Environment]::SetEnvironmentVariable($spotName, $spotImported[$spotName], 'Process') } }
    $spotArguments = @('run', '--project', (Join-Path $PSScriptRoot '../tests/CryptoDash.SpotProbe'), '--')
    if ($Authenticated) { $spotArguments += @('--authenticated', '--database', $DatabasePath) }
    if ($Output) { $spotArguments += @('--output', $Output) }
    & dotnet @spotArguments
    if ($LASTEXITCODE -ne 0) { throw 'Probe Testnet falhou; preserve o diário para consultar ordens incertas.' }
} finally {
    if ($Authenticated) {
        foreach ($spotName in $spotAllowedNames) { [Environment]::SetEnvironmentVariable($spotName, $spotPrevious[$spotName], 'Process') }
    }
}
