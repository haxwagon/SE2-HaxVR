#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
node "$PSScriptRoot/tests/content.cjs"
if ($LASTEXITCODE) { throw 'Cockpit content validation failed' }
pwsh -NoProfile -File "$PSScriptRoot/Test-Cockpit.ps1"
if ($LASTEXITCODE) { throw 'Cockpit interaction tests failed' }
