# BenchTrace

BenchTrace records force from a Mark-10 M5-50 gauge and crosshead travel from the test stand's control panel on one clock. It plots force against travel while the test runs, then saves the run as raw logs, CSV tables, an Excel workbook and a one-page PDF report. It only reads the instruments. It never moves the stand, zeroes the gauge or clears its peaks.

![BenchTrace during a recording](Source%20and%20tests/Verification/BenchTrace%203.0%20screens/Window%20recording.png)

Version 3.0.0, built and tested on 64-bit Windows 11. It runs on the .NET Framework that is part of Windows, so the only other thing the computer needs is the Mark-10 USB driver.

## Install on the lab computer

You need an internet connection. Step 1 needs an administrator. The other steps do not, unless Windows asks for approval when Git installs.

All commands go into Windows PowerShell: press Start, type `powershell`, press Enter.

### 1. Install the Mark-10 USB driver

Skip this step if the computer has already been used with Mark-10 instruments.

1. Open [Mark-10 Software and Driver Downloads](https://mark-10.com/resources/software-drivers/).
2. Under Drivers, download **Mark-10 USB Driver – Windows**.
3. Extract the ZIP file and install the driver it contains. Mark-10's manual says to do this before the gauge is connected.

### 2. Connect the instruments and check that Windows sees them

Connect the gauge and the stand's control panel by USB and switch both on. Then run:

```powershell
Get-PnpDevice -Class Ports -PresentOnly | Format-Table Status, FriendlyName
```

The list should have two lines that read `Mark-10 USB Device (COM…)`, both with status `OK`. The COM numbers do not matter: BenchTrace finds the instruments by their serial numbers. If the two lines are missing, the driver is not installed, a cable is loose or an instrument is off.

### 3. Install Git

```powershell
winget install --id Git.Git -e --source winget
```

Close PowerShell and open it again afterwards, so that it finds `git`.

### 4. Download BenchTrace

```powershell
git clone https://github.com/kazzurt/BenchTrace.git "$env:PUBLIC\Documents\BenchTrace source"
```

This puts the files in `C:\Users\Public\Documents\BenchTrace source`, where every Windows account on the computer can reach them.

### 5. Install BenchTrace

```powershell
& "$env:PUBLIC\Documents\BenchTrace source\BenchTrace Setup.exe"
```

Select Install. Setup copies the program to `%LOCALAPPDATA%\Programs\BenchTrace` and adds it to the Start menu and, if you leave the box ticked, to the desktop.

The installation belongs to the Windows account that ran it. If other people sign in to this computer with their own accounts, each of them runs the line above once.

### 6. Check it

1. Open BenchTrace from the Start menu.
2. Within a few seconds the plate at the top left should turn green and read **READY**, and Gauge and Travel on the right should each show a tick and a COM port. The large number follows the gauge.
3. Type a specimen ID such as `check-01`, select **Start run** (or press F5), wait a few seconds, then select **Stop** (F5 again).
4. Select the folder path in the status bar at the bottom. The data folder opens, and it should hold a folder named `check-01` with the date and time. Inside are the raw logs, the tables, the workbook (`.xlsx`) and the report (`.pdf`).

How to use the program is in [Quick start.md](<Quick start.md>), and in the program under Help, Quick start (F1).

### Where recordings go

Recordings go to `Documents\BenchTrace\Recordings` of the Windows account that is signed in. Tools, Change the data folder sets another place, for example a folder that all accounts share.

BenchTrace has not been tested with its data folder inside a folder that OneDrive synchronises. If the lab computer's Documents folder is synchronised, choose a local folder such as `C:\BenchTrace Recordings`.

## Install without Git

1. On the [repository page](https://github.com/kazzurt/BenchTrace), select Code, then Download ZIP.
2. Right-click the downloaded ZIP file, select Properties, tick Unblock, and select OK. Without this, Windows shows a warning when Setup starts.
3. Extract the ZIP file and run `BenchTrace Setup.exe` from the extracted folder.

## Update

```powershell
git -C "$env:PUBLIC\Documents\BenchTrace source" pull
```

Close BenchTrace, then run `BenchTrace Setup.exe` again as in step 5. The button now reads Update. Recordings and settings are kept.

If Git answers that local changes would be overwritten, the tests or a build have been run in that folder. They rewrite the programs and the pictures. Put the files back as downloaded, then pull again:

```powershell
git -C "$env:PUBLIC\Documents\BenchTrace source" restore .
```

## Remove

Windows Settings, Apps, Installed apps, BenchTrace, Uninstall. Recordings and settings are kept.

## If something does not work

| What you see | What to do |
| --- | --- |
| **NO GAUGE**, or Gauge or Travel stays on "Waiting for…" | Run the command in step 2. If the instrument is listed, select Help, Connection details in BenchTrace. Close MESUR gauge or any other program that uses the COM port: only one program can use a port. |
| The gauge is listed by Windows but does not answer | On the gauge, open Serial/USB Settings and set Baud Rate to 115,200. Leave the gauge on its measurement screen. |
| The instruments are connected and listed, and BenchTrace still waits | This version accepts one gauge and one control panel: M5-50 serial 3927403 and control panel USB serial 4194239. For other units, change `ForceId` and `PanelId` in `Source and tests/Devices.cs` and build again. |
| "Windows protected your PC" when Setup starts | The programs are not code-signed. Select More info, then Run anyway. A clone made with Git does not normally show this. |
| Windows refuses to run the program at all | Smart App Control blocks programs that are not signed. Ask whoever manages the computer. |
| The report is saved as `.png`, not `.pdf` | The Windows printer "Microsoft Print to PDF" is missing or disabled on this computer. |
| "Gauge battery at minimum" on a run | The gauge reported its lowest battery level when the run started. Charge it. |
| The program closed during a run | Open it again. It offers to rebuild the run's tables from the raw logs. |
| Anything else | Help, Show the fault log. The log is in `%LOCALAPPDATA%\BenchTrace\Logs`. |

## Test the installation (optional)

The repository carries the program's own tests. They are compiled with the C# compiler that is part of Windows.

```powershell
cd "$env:PUBLIC\Documents\BenchTrace source\Source and tests"
powershell -ExecutionPolicy Bypass -File .\Build.ps1 -TestOnly
```

This runs the tests on simulated instruments. Nothing needs to be connected, and the windows it opens stay off screen. It prints a `PASS` line for each check and stops with an error if one fails.

```powershell
powershell -ExecutionPolicy Bypass -File .\Build.ps1 -TestOnly -LiveTest
```

This runs the same tests and then records about 7.5 seconds from the real instruments. Close BenchTrace first, and leave the gauge unloaded and the stand still. It sends no motion command.

## Build from source

You do not need to build: `BenchTrace.exe` and `BenchTrace Setup.exe` in this repository are the tested builds. To build them again:

```powershell
cd "$env:PUBLIC\Documents\BenchTrace source\Source and tests"
powershell -ExecutionPolicy Bypass -File .\Build.ps1
```

This runs the tests and then writes both programs to the top folder. The commands, the source files and the test record are described in [Build notes.md](<Source and tests/Build notes.md>).

## What has been tested

- 89 checks on simulated instruments, including a complete run from the real window and a fault raised in the window during a recording.
- A live check on the gauge and the control panel on 18 December 2026, with the instruments idle: 256 force readings per second with no gaps, travel aligned to every force reading, all files written.

Not yet tested: pulling a USB cable during a run, a recording of an hour or more, and the accuracy of travel and its timing while the crosshead moves. The first drop is a candidate for review, and its limits have not been checked against any material. The full list is in the build notes.

## In this repository

| Path | Contents |
| --- | --- |
| `BenchTrace Setup.exe` | Installer for the current Windows account. It contains the program |
| `BenchTrace.exe` | The program. It also runs from any folder without being installed |
| `Quick start.md` | How to run a test and read the screen. The same page is under Help in the program |
| `PRODUCT.md`, `DESIGN.md` | What the program is for, and its visual rules |
| `Source and tests/` | C# source, `Build.ps1`, the build notes and the tests |
| `Source and tests/Verification/` | Test records and pictures of the 3.0 screens |
