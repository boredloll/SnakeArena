param(
    [string]$Output,
    [switch]$ClientOnly
)
$ErrorActionPreference = 'Stop'
if (!$Output) {
    $Output = if ($ClientOnly) { "$PSScriptRoot/SnakeArena-Windows-x64" } else { "$PSScriptRoot/Play-Net10" }
}
$dotnet = Join-Path $PSScriptRoot '.dotnet/sdk10/dotnet.exe'
if (!(Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }
$folder = [IO.Path]::GetFullPath($Output)
if ((Test-Path -LiteralPath $folder) -or (Test-Path -LiteralPath "$folder.zip")) {
    throw 'Choose an unused output path with -Output to keep the previous release intact.'
}
$options = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
    '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true', '-p:DebugType=None')
$clientOptions = @()
if ($ClientOnly) { $clientOptions += '-p:IncludeServerAddress=false' }
& $dotnet publish "$PSScriptRoot/SnakeArena.WinForms" @options @clientOptions -o $folder
if ($LASTEXITCODE) { throw 'Client publish failed' }
if ($ClientOnly) {
    $files = @(Get-ChildItem -LiteralPath $folder -Force)
    if ($files.Count -ne 1 -or $files[0].Name -ne 'SnakeArena.exe' -or $files[0].PSIsContainer) {
        throw 'Public release must contain only SnakeArena.exe.'
    }
} else {
    & $dotnet publish "$PSScriptRoot/SnakeArena.Server" @options -o "$folder/server"
    if ($LASTEXITCODE) { throw 'Server publish failed' }
    Copy-Item -LiteralPath "$PSScriptRoot/Start-Server.cmd", "$PSScriptRoot/docs/release/Start.txt" -Destination $folder
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($folder, "$folder.zip", [IO.Compression.CompressionLevel]::Fastest, $false)
Write-Output "$folder.zip"
