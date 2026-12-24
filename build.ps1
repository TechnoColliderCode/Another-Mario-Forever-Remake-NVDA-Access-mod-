$ErrorActionPreference = "Stop"
Set-Location "$PSScriptRoot\src\AmfrAccess"
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none -p:DebugSymbols=false -o "$PSScriptRoot\dist\win-x64"
Write-Host "Done: $PSScriptRoot\dist\win-x64\AmfrAccess.exe"
