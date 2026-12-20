$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '.NET Framework compiler was not found.' }
$package = Split-Path -Parent $PSScriptRoot
$wpf = Join-Path (Split-Path $compiler) 'WPF'
& $compiler "/reference:$wpf\PresentationCore.dll" "/reference:$wpf\WindowsBase.dll" /nologo /target:winexe /platform:x64 /optimize+ /utf8output "/out:$package\MeetingText.exe" "/win32manifest:$PSScriptRoot\app.manifest" "/win32icon:$PSScriptRoot\app.ico" /reference:System.Runtime.Serialization.dll "$PSScriptRoot\Transfer.cs" "$PSScriptRoot\Preferences.cs" "$PSScriptRoot\Popup.cs" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Net.Http.dll /reference:System.IO.Compression.dll "$PSScriptRoot\SharpZipLib\*.cs" "$PSScriptRoot\Desktop.cs" "$PSScriptRoot\Components.cs" "$PSScriptRoot\Speakers.cs" "$PSScriptRoot\Program.cs" "$PSScriptRoot\Transcriber.cs" "$PSScriptRoot\Forecast.cs" "$PSScriptRoot\History.cs" "$PSScriptRoot\Planning.cs" "$PSScriptRoot\Editor.cs" "$PSScriptRoot\ScrollRail.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed. Close MeetingText before rebuilding.' }
Write-Output "Built $package\MeetingText.exe"
