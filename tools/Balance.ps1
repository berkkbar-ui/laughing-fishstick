$ErrorActionPreference='Stop'
Add-Type -Path (Get-ChildItem "$PSScriptRoot/../src/FootballSim.Core/*.cs","$PSScriptRoot/Balance.cs" | Select-Object -ExpandProperty FullName) -CompilerOptions '/optimize'
[Balance]::Run()
