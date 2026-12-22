param([switch]$NoBuild, [switch]$FailStorage, [switch]$WithUI, [string]$Screenshots = '-')
$ErrorActionPreference = 'Stop'
$dotnet = Join-Path $PSScriptRoot '.dotnet/sdk10/dotnet.exe'
if (!(Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
if (!$NoBuild) {
    & $dotnet build "$PSScriptRoot/SnakeArena.slnx" -c Release
    if ($LASTEXITCODE) { throw 'Build failed' }
}
$temp = New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N')))
$data = Join-Path $temp.FullName 'results'
if ($FailStorage) { New-Item -ItemType File -Path $data | Out-Null }
$log = Join-Path $temp.FullName 'server.log'
$server = "$PSScriptRoot/SnakeArena.Server/bin/Release/net10.0/SnakeArena.Server.dll"
$process = Start-Process $dotnet -ArgumentList @("""$server""", '--urls', 'http://127.0.0.1:0','--ResultsPath',"""$data""") -PassThru -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError "$log.err"
try {
    for ($i = 0; $i -lt 100 -and !$process.HasExited; $i++) {
        $message = Get-Content -LiteralPath $log -Raw
        if ($message -match 'Now listening on: (http://127\.0\.0\.1:\d+)') {
            $address = $Matches[1]
            break
        }
        Start-Sleep -Milliseconds 100
    }
    if (!$address) { throw "Server failed to start. See $log" }
    $options = @($address)
    if ($FailStorage) { $options += '--fail-storage' }
    & $dotnet "$PSScriptRoot/SnakeArena.NetworkTests/bin/Release/net10.0/SnakeArena.NetworkTests.dll" @options
    if ($LASTEXITCODE) { throw "Network test failed. See $log" }
    if ($WithUI) {
        & $dotnet "$PSScriptRoot/SnakeArena.WinFormsTests/bin/Release/net10.0-windows/SnakeArena.WinFormsTests.dll" $Screenshots $address
        if ($LASTEXITCODE) { throw "WinForms test failed. See $log" }
    }
}
finally {
    if (!$process.HasExited) { $process.Kill(); $process.WaitForExit() }
    Write-Output "Server log: $log"
}
