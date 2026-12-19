# Builds a release into .\publish.
#   .\publish.ps1                  small build, needs the .NET 7 Desktop Runtime on the target PC
#   .\publish.ps1 -SelfContained   larger build, no runtime needed on the target PC
param([switch]$SelfContained)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'src\WifiAnalyzer.Desktop\WifiAnalyzer.Desktop.csproj'
$output = Join-Path $PSScriptRoot 'publish'
$selfContainedValue = $SelfContained.IsPresent.ToString().ToLowerInvariant()

dotnet publish $project -c Release -r win-x64 --self-contained $selfContainedValue `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o $output

if ($LASTEXITCODE -ne 0) { throw "Publish failed with exit code $LASTEXITCODE" }
Write-Host "Published to $output"
