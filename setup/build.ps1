# Makes the installer. It needs the .NET 10 Desktop Runtime on the PC it installs on.
$ErrorActionPreference = 'Stop'
$project = "$PSScriptRoot\..\src\SmartSidebar"
$version = ([xml](Get-Content "$project\SmartSidebar.csproj")).Project.PropertyGroup.Version
$out = "$env:LOCALAPPDATA\SmartSidebar\build\setup"
$stage = "$out\$version"
if (Test-Path $stage) { Remove-Item "$stage\*" }

dotnet publish $project -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true -p:DebugType=none -o $stage
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Copy-Item "$PSScriptRoot\..\LICENSE" "$stage\LICENSE.txt"
Copy-Item "$project\Fonts\Inter-LICENSE.txt" $stage

# The uninstaller deletes exactly what was installed, nothing else that ended up in the folder.
Get-ChildItem $stage -File | ForEach-Object { "Delete `"`$INSTDIR\$($_.Name)`"" } | Set-Content "$out\files.nsh" -Encoding ascii

& "${env:ProgramFiles(x86)}\NSIS\makensis.exe" /V2 "/DSTAGE=$stage" "/DVERSION=$version" "/DFILES=$out\files.nsh" "/DOUTFILE=$out\smart-sidebar-$version-setup.exe" "$PSScriptRoot\smart-sidebar.nsi"
exit $LASTEXITCODE
