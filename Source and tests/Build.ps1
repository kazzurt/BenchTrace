[CmdletBinding()]
param([switch]$TestOnly,[switch]$LiveTest,[switch]$LegacyTests,[switch]$NoTests,[switch]$NetworkTest,[switch]$UpdateTrial)
# Builds BenchTrace with the C# compiler that ships with Windows. Nothing else is needed.
#   .\Build.ps1                 compile, run the simulated tests, build BenchTrace.exe and write latest.txt
#   .\Build.ps1 -TestOnly       compile and run the simulated tests only
#   .\Build.ps1 -NoTests        build the program and latest.txt without running the tests
#   .\Build.ps1 -TestOnly -LiveTest      with both instruments connected and idle, record about 7.5 s from them
#   .\Build.ps1 -TestOnly -NetworkTest   also fetch the published list and program from the repository and check them
#   .\Build.ps1 -TestOnly -LegacyTests   also load the original Force Trace recordings
#   .\Build.ps1 -UpdateTrial    build a copy that believes it is version 3.1.99, to try an update on the real network
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $refs=@('/r:System.Management.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Xml.dll',
        '/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll')
    $flags=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/nowarn:1591,0649')
    $product=@('Analysis.cs','Devices.cs','Files.cs','PlotData.cs','Theme.cs','Chart.cs','Dashboard.cs','Settings.cs',
        'Report.cs','Workbook.cs','Install.cs','Updater.cs','Program.cs')
    $resources=@('/resource:Wave.ico,Wave.ico','/resource:..\Quick start.md,QuickStart.md')
    if($UpdateTrial) {
        # Never published: Verification is kept out of the repository except for its records and pictures.
        $trial='Verification\Update trial'
        New-Item -ItemType Directory -Force $trial | Out-Null
        & $csc @flags @refs @resources /define:OLDVERSION /target:winexe "/out:$trial\BenchTrace.exe" /main:BenchTrace.Program /win32manifest:app.manifest /win32icon:Wave.ico @product
        if($LASTEXITCODE){throw 'Trial compilation failed.'}
        return
    }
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
        if($NetworkTest) {
            & .\BenchChecks.exe --network
            if($LASTEXITCODE){throw 'Network test failed.'}
        }
    }
    if(!$TestOnly) {
        & $csc @flags @refs @resources /target:winexe '/out:..\BenchTrace.exe' /main:BenchTrace.Program /win32manifest:app.manifest /win32icon:Wave.ico @product
        if($LASTEXITCODE){throw 'App compilation failed.'}
        # latest.txt is what an installed BenchTrace reads to learn that a newer version exists.
        # It names this build and carries the hash the download is checked against.
        $built=Get-Item -LiteralPath '..\BenchTrace.exe'
        if($built.VersionInfo.FileVersion -notmatch '^(\d+\.\d+\.\d+)\.\d+$'){throw 'The program has no version number.'}
        $version=$Matches[1]
        $hash=(Get-FileHash -LiteralPath $built.FullName -Algorithm SHA256).Hash
        $note=(Get-Content -LiteralPath 'Release note.txt' -TotalCount 1)
        if($note -notmatch '^[\x20-\x7E]{0,120}$'){throw 'Release note.txt: one line of plain characters, 120 at most.'}
        $list=Join-Path (Split-Path $PSScriptRoot -Parent) 'latest.txt'
        [IO.File]::WriteAllText($list,"version=$version`r`nsha256=$hash`r`nnotes=$note`r`n",(New-Object Text.UTF8Encoding $false))
    }
} finally {Pop-Location}
