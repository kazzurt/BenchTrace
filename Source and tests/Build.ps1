[CmdletBinding()]
param([switch]$TestOnly,[switch]$LiveTest,[switch]$LegacyTests,[switch]$NoTests)
# Builds BenchTrace with the C# compiler that ships with Windows. Nothing else is needed.
#   .\Build.ps1                 compile, run the simulated tests, build BenchTrace.exe and BenchTrace Setup.exe
#   .\Build.ps1 -TestOnly       compile and run the simulated tests only
#   .\Build.ps1 -NoTests        build the two programs without running the tests
#   .\Build.ps1 -TestOnly -LiveTest      with both instruments connected and idle, record about 7.5 s from them
#   .\Build.ps1 -TestOnly -LegacyTests   also load the original Force Trace recordings
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $refs=@('/r:System.Management.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Xml.dll',
        '/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
    $flags=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/nowarn:1591,0649')
    $product=@('Analysis.cs','Devices.cs','Files.cs','PlotData.cs','Theme.cs','Chart.cs','Dashboard.cs','Settings.cs',
        'Report.cs','Workbook.cs','Install.cs','Program.cs')
    $resources=@('/resource:Wave.ico,Wave.ico','/resource:..\Quick start.md,QuickStart.md')
    if(!$NoTests) {
        & $csc @flags @refs @resources /target:exe /out:BenchChecks.exe /main:BenchTrace.Tests @product Tests.cs Simulation.cs WorkbookTests.cs
        if($LASTEXITCODE){throw 'Test compilation failed.'}
        & .\BenchChecks.exe
        if($LASTEXITCODE){throw 'BenchTrace tests failed.'}
        if($LegacyTests) {
            $data=Get-ChildItem -LiteralPath '..\..\Mark-10 Force Trace\Recordings' -Filter 'M5-50_*.csv'
            foreach($file in $data) {
                & .\BenchChecks.exe $file.FullName
                if($LASTEXITCODE){throw 'Legacy import test failed.'}
            }
        }
        if($LiveTest) {
            & .\BenchChecks.exe --live
            if($LASTEXITCODE){throw 'Live hardware test failed.'}
        }
    }
    if(!$TestOnly) {
        & $csc @flags @refs @resources /target:winexe '/out:..\BenchTrace.exe' /main:BenchTrace.Program /win32manifest:app.manifest /win32icon:Wave.ico @product
        if($LASTEXITCODE){throw 'App compilation failed.'}
        & $csc @flags '/r:System.Drawing.dll' '/r:System.Windows.Forms.dll' /target:winexe '/out:..\BenchTrace Setup.exe' /main:BenchTrace.Setup `
            /win32manifest:app.manifest /win32icon:Wave.ico '/resource:..\BenchTrace.exe,BenchTrace.exe' '/resource:Wave.ico,Wave.ico' Analysis.cs Install.cs Setup.cs
        if($LASTEXITCODE){throw 'Setup compilation failed.'}
    }
} finally {Pop-Location}
