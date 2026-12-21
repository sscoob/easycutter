# Builds dist\EasyCutter.exe with the C# compiler that ships with Windows (.NET Framework 4.8).
# No SDK or download needed. Run:  powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$md = "$env:WINDIR\System32\WinMetadata"
New-Item -ItemType Directory -Force "$PSScriptRoot\dist" | Out-Null
$refs = @(
    "$wpf\PresentationCore.dll", "$wpf\PresentationFramework.dll", "$wpf\WindowsBase.dll", "$fw\System.Xaml.dll",
    "$fw\System.Runtime.dll", "$fw\System.Threading.Tasks.dll",
    "$md\Windows.Foundation.winmd", "$md\Windows.Storage.winmd", "$md\Windows.Media.winmd"
) | ForEach-Object { "/r:$_" }
& "$fw\csc.exe" /nologo /optimize+ /codepage:65001 /target:winexe /platform:anycpu "/win32icon:$PSScriptRoot\src\icon.ico" "/out:$PSScriptRoot\dist\EasyCutter.exe" $refs "$PSScriptRoot\src\EasyCutter.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Get-Item "$PSScriptRoot\dist\EasyCutter.exe" | Select-Object Name, Length
