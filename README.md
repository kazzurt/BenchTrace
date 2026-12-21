# BenchTrace

BenchTrace records force from a Mark-10 force gauge and crosshead travel from the test stand's control panel on one clock. It plots force against travel while the test runs, then saves the run as raw logs, CSV tables, an Excel workbook and a one-page PDF report. It only reads the instruments. It never moves the stand, zeroes the gauge or clears its peaks.

![BenchTrace during a recording](Source%20and%20tests/Verification/BenchTrace%203.0%20screens/Window%20recording.png)

Version 3.1.0, built and tested on 64-bit Windows 11 with a Mark-10 M5-50 gauge. It runs on the .NET Framework that is part of Windows, so the only other thing the computer needs is the Mark-10 USB driver.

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

Close PowerShell and open it again afterwards, so that it finds `git`. If step 4 still answers that `git` is not recognized, run this line in the same window and try step 4 again. It reloads the list of places where Windows looks for programs:

```powershell
$env:Path = [Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')
```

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
2. Within a few seconds the plate at the top left should turn green and read **READY**. On the right, Gauge should show a tick, the gauge's model and a COM port, and Travel a tick and a COM port. The large number follows the gauge.

   A new installation expects the M5-50 with serial number 3927403 and the control panel with serial number 4194239. With any other instrument a yellow bar asks about it: see Change the force gauge below.
3. Type a specimen ID such as `check-01`, select **Start run** (or press F5), wait a few seconds, then select **Stop** (F5 again).
4. Select the folder path in the status bar at the bottom. The data folder opens, and it should hold a folder named `check-01` with the date and time. Inside are the raw logs, the tables, the workbook (`.xlsx`) and the report (`.pdf`).

How to use the program is in [Quick start.md](<Quick start.md>), and in the program under Help, Quick start (F1).

### Where recordings go

Recordings go to `Documents\BenchTrace\Recordings` of the Windows account that is signed in. Tools, Change the data folder sets another place, for example a folder that all accounts share.

BenchTrace has not been tested with its data folder inside a folder that OneDrive synchronises. If the lab computer's Documents folder is synchronised, choose a local folder such as `C:\BenchTrace Recordings`.

## Change the force gauge

BenchTrace talks only to the Mark-10 devices that have been given a role, and tells them apart by serial number. That is how it keeps gauge commands away from the test stand.

1. Stop any recording. Disconnect the gauge in use, connect the other one and switch it on. Connect one gauge at a time.
2. Leave the new gauge on its measurement screen in real-time mode with signed output, with its baud rate at 115,200.
3. A gauge that BenchTrace has used before is recognised by itself. The plate turns to **READY** and the band shows the gauge's model.
4. For a gauge it has not seen, a yellow bar reads "New Mark-10 device, serial …. Is it a force gauge?" Check that number against the serial number on the gauge's label, select **Use as the force gauge** and confirm. BenchTrace then asks the gauge for its model and serial number and remembers them.

Each run's files, workbook and report name the gauge the run was recorded with.

**Tools, Instruments** lists every Mark-10 device and its role. Use it to answer the question after the bar was closed, to take a gauge off the list, or to set the control panel after a stand has been replaced. Each Windows account keeps its own list, so each account answers the question once for a new gauge.

Things to know when the other gauge has a different capacity:

- The screen shows force in newtons to two decimal places whatever the gauge. The run's raw log keeps every reading as the gauge sent it, in the gauge's own unit.
- The first-drop limits in Test, Test setup are in newtons and were chosen with the M5-50. Review them for a gauge of another capacity.
- Only the M5-50 has been connected so far. Another gauge has to answer the same queries (RM, RS, LIST, ?C and AOUT). If it does not, BenchTrace says so and stops using it.
- A gauge that BenchTrace has not used before must be quiet when it is connected. If its automatic output is on, BenchTrace does not use it, because it sends a device nothing before the device has named itself.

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
| The instruments are connected and listed, and BenchTrace still shows **NO GAUGE** | A device has to be given its role once. Look for a yellow bar that asks about a new device, or select Tools, Instruments. If the bar says two force gauges are connected, disconnect one. |
| "Serial … is no longer used as a gauge" | The device was given the gauge role and did not name itself in three tries. The bar gives the reason. No answer: set the gauge's baud rate to 115,200 and leave it on its measurement screen. Sending data before it had named itself: its automatic output is on, and it has to be stopped first. Then select Use as the force gauge again. If the bar has gone, Tools, Instruments lists the device. |
| Help, Connection details reads "Unexpected gauge identity" | A gauge that BenchTrace knows answered with another model or serial number. In Tools, Instruments select it, choose Do not use, then Use as the force gauge, so that it is read again. |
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

## Change the program

A change is made and tested on the development computer, published to this repository, and then installed on the lab computer with the Update steps above. The lab computer's folder is only ever updated from the repository. An edit made in that folder blocks the next update.

### First check whether it is a setting

| To change | Use |
| --- | --- |
| The force gauge in use, or the control panel | Tools, Instruments |
| Which columns go into the tables | Test, Data columns |
| Which files a run writes: CSV table, workbook, report | Tools, Files written when a run stops |
| The first-drop limits, the loading direction, the crosshead speed | Test, Test setup (F6) |
| Where recordings are saved | Tools, Change the data folder |

### Steps for a new version

1. **Describe the change.** Say what the person at the bench should see or get. For a change to an exported file, mark up a copy of a real one.
2. **Make it in `Source and tests`.**

   | What changes | File |
   | --- | --- |
   | CSV and text files of a run | `Files.cs` |
   | Excel workbook | `Workbook.cs` |
   | One-page report | `Report.cs` |
   | Results and the first-drop rule | `Analysis.cs` |
   | The window, its menus and messages | `Program.cs`, `Dashboard.cs`, `Chart.cs` |
   | Dialogs and saved settings | `Settings.cs` |
   | Talking to the instruments | `Devices.cs` |

3. **Add or change the checks.** `Tests.cs`, `WorkbookTests.cs` and `Simulation.cs` hold them. A change to a file format gets a check that reads the new file. A change to `Devices.cs` gets a check on the simulated instruments.
4. **Raise the version number** in three places: `App.Version` in `Analysis.cs`, and the two assembly version lines in each of `Program.cs` and `Setup.cs`. The report footer and the workbook's properties carry the version, so every file shows which version wrote it.
5. **Build.** From the `Source and tests` folder:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\Build.ps1
   ```

   This compiles, runs every check on simulated instruments, and only then writes `BenchTrace.exe` and `BenchTrace Setup.exe`. It stops without writing them if a check fails.
6. **Record it.** Add an entry to [Build notes.md](<Source and tests/Build notes.md>): what changed, what was tested, and what was not.
7. **Publish.** Commit the source together with the two programs built from it, tag the commit with the version (`v3.1.0`), and push both to this repository.
8. **Update the lab computer** with the steps under Update. Every Windows account that uses BenchTrace runs Setup once.
9. **Confirm on the instruments.** Help, About shows the new version. Record one short run and open the file that changed. A change to `Devices.cs` also gets the live check under Test the installation, on the computer the instruments are connected to.

### Changes to exported files

- Spreadsheets and scripts that read the files depend on the column names and their order. Add a column at the end. Renaming or reordering one breaks whatever reads it.
- A new version does not rewrite run folders that already exist. Each keeps its raw logs, so nothing measured is lost when a format changes.

### Going back to an earlier version

Every published version stays in the repository and has a tag: `v3.0.0`, `v3.1.0` and so on. Close BenchTrace, check out the version you want and run its Setup:

```powershell
git -C "$env:PUBLIC\Documents\BenchTrace source" checkout v3.0.0
```

To return to the newest:

```powershell
git -C "$env:PUBLIC\Documents\BenchTrace source" checkout main
```

Installing an older version over a newer one has not been tried. A version before 3.1 does not keep the list of instruments in the settings file, so a gauge added in 3.1 has to be added again afterwards.

## What has been tested

- 103 checks on simulated instruments, including a complete run from the real window, a fault raised in the window during a recording, and a change of gauge.
- A live check of version 3.0.0 on the gauge and the control panel on 18 December 2026, with the instruments idle: 256 force readings per second with no gaps, travel aligned to every force reading, all files written.

Version 3.1.0 changed how the instruments are found. It has passed the simulated checks and has not yet been run on the instruments, and no gauge other than the M5-50 has been connected.

Not yet tested: pulling a USB cable during a run, a recording of an hour or more, and the accuracy of travel and its timing while the crosshead moves. The first drop is a candidate for review, and its limits have not been checked against any material. The full list is in the build notes.

## In this repository

| Path | Contents |
| --- | --- |
| `BenchTrace Setup.exe` | Installer for the current Windows account. It contains the program |
| `BenchTrace.exe` | The program. It also runs from any folder without being installed |
| `Quick start.md` | How to run a test and read the screen. The same page is under Help in the program |
| `PRODUCT.md`, `DESIGN.md` | What the program is for, and its visual rules |
| `Source and tests/` | C# source, `Build.ps1`, the build notes and the tests |
| `Source and tests/Verification/` | Test records and pictures of the screens |
