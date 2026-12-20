param([string]$Editor="rcedit-x64.exe")
$ErrorActionPreference="Stop"
$root=Split-Path $PSScriptRoot
$version=(Select-String '^config/version="([^"]+)"' "$root/godot/project.godot").Matches[0].Groups[1].Value
if($version -notmatch '^\d+\.\d+\.\d+(-[\w.-]+)?$'){throw "Invalid semantic version"}
if((Get-FileHash -LiteralPath $Editor).Hash -ne '3E7801DB1A5EDBEC91B49A24A094AAD776CB4515488EA5A4CA2289C400EADE2A'){throw 'Unexpected rcedit hash'}
$dir="$root/build/windows"
$exe="$dir/FootballKickOff.exe"
$num=$version.Split('-')[0]+'.0'
& $Editor $exe --set-file-version $num --set-product-version $num --set-version-string ProductVersion $version --set-version-string FileVersion $version --set-version-string ProductName "Football Kick Off" --set-version-string FileDescription "Football Kick Off $version"
if($LASTEXITCODE){throw 'stamp failed'}
if((Get-Item $exe).VersionInfo.ProductVersion -ne $version){throw 'version mismatch'}
Copy-Item "$root/CREDITS.txt","$root/README.md","$root/CHANGELOG.md" $dir
$zip="$root/build/FootballKickOff-$version-win64.zip"
Compress-Archive -Path "$dir/*" -DestinationPath $zip -Force
Write-Output $zip
