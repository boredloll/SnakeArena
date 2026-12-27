$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & dotnet build SnakeArena.slnx -c Release -warnaserror
    if ($LASTEXITCODE) { throw 'Build failed' }
    & dotnet run -c Release --no-build --project SnakeArena.SmokeTests
    if ($LASTEXITCODE) { throw 'Core tests failed' }
    & dotnet run -c Release --no-build --project SnakeArena.WinFormsTests
    if ($LASTEXITCODE) { throw 'Desktop tests failed' }
    & "$PSScriptRoot/Test-Network.ps1" -NoBuild -WithUI
    & "$PSScriptRoot/Test-Network.ps1" -NoBuild -FailStorage
    Write-Output 'All checks passed.'
} finally {
    Pop-Location
}
