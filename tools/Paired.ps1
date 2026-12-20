param([string]$Root,[int]$First=20401,[int]$Count=100)
$ErrorActionPreference='Stop'
Add-Type -Path (@((Get-ChildItem "$Root/src/FootballSim.Core/*.cs").FullName)+"$PSScriptRoot/Paired.cs") -CompilerOptions '/optimize','/nullable:annotations'
[FootballSim.Paired]::Run($First,$Count)
