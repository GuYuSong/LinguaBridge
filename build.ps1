#Requires -Version 5.1
# Builds bin\LinguaBridge.exe. Needs the .NET 10 SDK or newer. Temporary files stay outside of the project.
$ErrorActionPreference = 'Stop'
$bin = Join-Path $PSScriptRoot 'bin'
$work = Join-Path ([IO.Path]::GetTempPath()) 'LinguaBridge-build'
& dotnet publish (Join-Path $PSScriptRoot 'src\LinguaBridge.csproj') --configuration Release --output $bin --nologo `
    "-p:BaseIntermediateOutputPath=$work\obj\" "-p:BaseOutputPath=$work\bin\"
if ($LASTEXITCODE -ne 0) { throw 'Build failed. The .NET 10 SDK or newer is required.' }
& (Join-Path $bin 'LinguaBridge.exe') bridge status | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'The new program does not start.' }
