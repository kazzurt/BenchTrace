# BenchTrace

BenchTrace records force from a Mark-10 force gauge and crosshead travel from the test stand's control panel on one clock. It plots force against travel while the test runs, then saves the run as raw logs, CSV tables, an Excel workbook and a one-page PDF report. It only reads the instruments. It never moves the stand, zeroes the gauge or clears its peaks.

![BenchTrace during a recording](Source%20and%20tests/Verification/BenchTrace%203.0%20screens/Window%20recording.png)

Version 3.3.1, built and tested on 64-bit Windows 11 with a Mark-10 M5-50 gauge. It reads Mark-10 Series 5 gauges (M5) and, from this version, Series 4 gauges (M4). It is one program file. It runs on the .NET Framework that is part of Windows, so the only other thing the computer needs is the Mark-10 USB driver.

## Install on the lab computer

You need an internet connection. Step 1 needs an administrator. The other steps do not.

The commands go into Windows PowerShell: press Start, type `powershell`, press Enter.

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

### 3. Install BenchTrace

Close BenchTrace if it is open, then paste this one line:

```powershell
$p="$env:LOCALAPPDATA\Programs\BenchTrace"; mkdir $p -Force | Out-Null; Invoke-WebRequest "https://raw.githubusercontent.com/kazzurt/BenchTrace/main/BenchTrace.exe" -OutFile "$p\BenchTrace.exe" -UseBasicParsing; if($?){& "$p\BenchTrace.exe"}
```

It downloads the current program into this Windows account's program folder and starts it. The first time the program starts there, it adds itself to the Start menu, the desktop and Windows' list of installed apps.

The same line also brings a version older than 3.2 up to date, and repairs an installation whose program file has gone missing.

The installation belongs to the Windows account that ran the line. If other people sign in to this computer with their own accounts, each of them runs it once.

Without PowerShell: download `BenchTrace.exe` from the [repository page](https://github.com/kazzurt/BenchTrace) in a browser and run it. A yellow bar says it is not installed for this Windows account. Select **Install it**. Windows may first show "Windows protected your PC", because the program is not code-signed: select More info, then Run anyway.

### 4. Check it

1. Open BenchTrace from the Start menu.
2. Within a few seconds the plate at the top left should turn green and read **READY**. On the right, Gauge should show a tick, the gauge's model and a COM port, and Travel a tick and a COM port. The large number follows the gauge.

   A new installation expects the M5-50 with serial number 3927403 and the control panel with serial number 4194239. With any other instrument a yellow bar asks about it: see Change the force gauge below.
3. Type a specimen ID such as `check-01`, select **Start run** (or press F5), wait a few seconds, then select **Stop** (F5 again).
4. Select the folder path in the status bar at the bottom. The data folder opens, and it should hold a folder named `check-01` with the date and time. Inside are the raw logs, the tables, the workbook (`.xlsx`) and the report (`.pdf`).

How to use the program is in [Quick start.md](<Quick start.md>), and in the program under Help, Quick start (F1).

### Where recordings go

Recordings go to `Documents\BenchTrace\Recordings` of the Windows account that is signed in. Tools, Change the data folder sets another place, for example a folder that all accounts share.

BenchTrace has not been tested with its data folder inside a folder that OneDrive synchronises. If the lab computer's Documents folder is synchronised, choose a local folder such as `C:\BenchTrace Recordings`.

## Update

BenchTrace updates itself. There is nothing to download by hand, and the lab computer needs no Git and no copy of this repository.

1. When BenchTrace starts it looks in this repository for a newer version. If there is one, a yellow bar reads "BenchTrace 3.3.0 is available" with what changed.
2. Select **Update now**. BenchTrace downloads the new program, checks it, puts it in place and starts again. Recordings and settings are kept. A run on screen with unsaved changes is offered for saving first.
3. Help, About shows the new version.

Things to know:

- Nothing is installed until someone selects Update now. **Later** leaves the version as it is until BenchTrace is next started.
- The bar does not appear while a run is recording or being saved.
- Help, Check for updates looks at any time. Help, Look for updates when BenchTrace starts switches the automatic look off and on.
- Each Windows account has its own copy, which offers the update the next time that account opens BenchTrace.
- The look is one small request to GitHub. Nothing about the tests or the computer is sent with it, other than the BenchTrace version.
- The download is checked against a hash published with the version, and it is taken only from this repository. BenchTrace therefore runs whatever this repository publishes. Keep the GitHub account that owns it protected.
- A computer that cannot reach GitHub gets no offer and carries on with the version it has.
- A version before 3.2 cannot update itself. Use the line in step 3 of Install once.

If an update fails, a bar says why and the version in use stays as it was. The line in step 3 of Install does the same job by hand.

## Change the force gauge

BenchTrace talks only to the Mark-10 devices that have been given a role, and tells them apart by serial number. That is how it keeps gauge commands away from the test stand.

1. Stop any recording. Disconnect the gauge in use, connect the other one and switch it on. Connect one gauge at a time.
2. Leave the new gauge on its measurement screen in real-time mode with signed output, with its baud rate at 115,200.
3. A gauge that BenchTrace has used before is recognised by itself. The plate turns to **READY** and the band shows the gauge's model.
4. For a gauge it has not seen, a yellow bar reads "New Mark-10 device, serial …. Is it a force gauge?" Check that number against the serial number on the gauge's label, select **Use as the force gauge** and confirm. The gauge then reports its model and serial number, and BenchTrace remembers them.

Each run's files, workbook and report name the gauge the run was recorded with.

### Series 4 gauges (M4)

A Series 4 gauge cannot list its settings or send readings by itself. What it can do is send the reading on its display when asked, and BenchTrace works with it through that:

- **The model and serial number come from the gauge**, as with a Series 5. The lab's M4-012 reports both, although Mark-10's manual does not list those commands. If a gauge cannot report them, a bar reads "The gauge with serial … cannot report its model." Select **Enter the model** and type what is on the label. Tools, Instruments has a Model button for such a gauge.
- **Set the gauge yourself, because BenchTrace cannot check it.** On the gauge:
  - real-time mode (RT), not a peak mode, or every reading will be the peak;
  - Serial/USB Settings: USB selected, baud rate 115,200;
  - Data Format: Numeric + Units, with Invert Polarity and Omit Polarity off.
- **Readings come one request at a time.** That is slower than the 250 readings per second a Series 5 sends. The side panel shows the rate while recording. A silence of more than 250 ms counts as a gap, where a Series 5 run counts 50 ms.
- **Review the first-drop settings.** The mean window and the hold count in Test, Test setup are counted in readings, so at a lower rate they span a longer time. The starting limits (minimum load 1 N, drop 0.3 N) were chosen with the M5-50: with a small gauge such as the M4-012, whose capacity is 0.5 N, no first drop can be found until they are lowered.
- **Push and pull by hand before trusting a run.** Compression should read positive and tension negative, and the number should follow the load. That is the only check there is on the gauge's mode and polarity.

Series 4 support was written from Mark-10's manual and from what the lab's M4-012 answered to version 3.3.0 on 22 December 2026. A complete run from a real Series 4 gauge has not been made yet.

**Tools, Instruments** lists every Mark-10 device and its role. Use it to answer the question after the bar was closed, to take a gauge off the list, or to set the control panel after a stand has been replaced. Each Windows account keeps its own list, so each account answers the question once for a new gauge.

Things to know when the other gauge has a different capacity:

- The screen shows force in newtons, with two to five decimal places depending on what the gauge's readings resolve. The run's raw log keeps every reading as the gauge sent it, in the gauge's own unit.
- The first-drop limits in Test, Test setup are in newtons and were chosen with the M5-50. Review them for a gauge of another capacity.
- A second Series 5 gauge was connected at the lab on 22 December 2026 and worked. A gauge has to answer either the Series 5 queries (RM, RS, LIST, ?C and AOUT) or the Series 4 reading request. If it does neither, BenchTrace says so and stops using it.
- A gauge that BenchTrace has not used before must be quiet when it is connected. If its automatic output is on, BenchTrace does not use it, because it sends a device nothing before the device has named itself.

## Remove

Windows Settings, Apps, Installed apps, BenchTrace, Uninstall. Recordings and settings are kept.

## If something does not work

| What you see | What to do |
| --- | --- |
| **NO GAUGE**, or Gauge or Travel stays on "Waiting for…" | Run the command in step 2. If the instrument is listed, select Help, Connection details in BenchTrace. Close MESUR gauge or any other program that uses the COM port: only one program can use a port. |
| The gauge is listed by Windows but does not answer | On the gauge, open Serial/USB Settings and set Baud Rate to 115,200. Leave the gauge on its measurement screen. |
| The instruments are connected and listed, and BenchTrace still shows **NO GAUGE** | A device has to be given its role once. Look for a yellow bar that asks about a new device, or select Tools, Instruments. If the bar says two force gauges are connected, disconnect one. |
| "Serial … gave no answer and is no longer used", or "… is no longer used as a gauge" | The device was given the gauge role and did not answer in three tries. The bar gives the reason. No answer: on the gauge, under Serial/USB Settings, select USB and set the baud rate to 115,200, and leave the gauge on its measurement screen. Sending data before it had named itself: its automatic output is on, and it has to be stopped first. Then select Use as the force gauge again. If the bar has gone, Tools, Instruments lists the device. |
| Help, Connection details reads "The gauge sends readings without a unit" | A Series 4 gauge has Data Format set to Numeric Only. Set it to Numeric + Units. |
| A Series 4 run shows a flat line or only rising values | The gauge is in a peak mode. Put it in real-time mode (RT) and record again. |
| Help, Connection details reads "Unexpected gauge identity" | A gauge that BenchTrace knows answered with another model or serial number. In Tools, Instruments select it, choose Do not use, then Use as the force gauge, so that it is read again. |
| No update is offered although a newer version exists | Select Help, Check for updates. The status bar says whether this is the newest version or why the repository could not be reached. Check that Help, Look for updates when BenchTrace starts is ticked. |
| "The update was not installed" | The bar gives the reason. The usual ones are no connection to GitHub, or security software holding the downloaded file. The version in use is unchanged. Try again later, or use the line in step 3 of Install. |
| The install line fails with "being used by another process" | BenchTrace is open. Close it and run the line again. |
| BenchTrace has gone from the Start menu, or its program file is missing | Security software may have removed it, because the program is not code-signed. Run the line in step 3 of Install again. If it keeps happening, ask whoever manages the computer to allow `BenchTrace.exe`. |
| "Windows protected your PC" when the program first starts | It was downloaded with a browser and is not code-signed. Select More info, then Run anyway. The line in step 3 of Install does not cause this. |
| Windows refuses to run the program at all | Smart App Control blocks programs that are not signed. Ask whoever manages the computer. |
| The report is saved as `.png`, not `.pdf` | The Windows printer "Microsoft Print to PDF" is missing or disabled on this computer. |
| "Gauge battery at minimum" on a run | The gauge reported its lowest battery level when the run started. Charge it. |
| The program closed during a run | Open it again. It offers to rebuild the run's tables from the raw logs. |
| Anything else | Help, Show the fault log. The log is in `%LOCALAPPDATA%\BenchTrace\Logs`. |

## Going back to an earlier version

Every published version keeps its program under its tag: `v3.0.0`, `v3.1.0`, `v3.2.0` and so on. Close BenchTrace, then put the version you want in place of the installed one. For 3.1.0:

```powershell
Invoke-WebRequest "https://raw.githubusercontent.com/kazzurt/BenchTrace/v3.1.0/BenchTrace.exe" -OutFile "$env:LOCALAPPDATA\Programs\BenchTrace\BenchTrace.exe" -UseBasicParsing
```

From 3.2 on, the earlier version will offer the newer one again when it starts. Select Later, or untick Help, Look for updates when BenchTrace starts. A version before 3.1 does not keep the list of instruments in the settings file, so a gauge added later has to be added again afterwards.

## Change the program

A change is made and tested on the development computer and published to this repository. Every installed BenchTrace then offers it. Nothing is edited on the lab computer.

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
   | Updating and installing | `Updater.cs`, `Install.cs` |

3. **Add or change the checks.** `Tests.cs`, `WorkbookTests.cs` and `Simulation.cs` hold them. A change to a file format gets a check that reads the new file. A change to `Devices.cs` gets a check on the simulated instruments.
4. **Raise the version number** in two places: `App.Version` in `Analysis.cs` and the two assembly version lines in `Program.cs`. Write one line on what changed in `Release note.txt`. People see it in the update bar.
5. **Build.** From the `Source and tests` folder:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\Build.ps1
   ```

   This compiles, runs every check on simulated instruments, and only then writes `BenchTrace.exe` and `latest.txt`. It stops without writing them if a check fails. `latest.txt` holds the version, the program's hash and the release note. It is what installed copies read.
6. **Record it.** Add an entry to [Build notes.md](<Source and tests/Build notes.md>): what changed, what was tested, and what was not.
7. **Publish.** Commit the source together with `BenchTrace.exe` and `latest.txt`, and tag the commit with the version, for example `v3.3.0`. Push the tag first and the branch second. Installed copies fetch the program from the tag, so the tag has to be there before `latest.txt` on the main branch announces the version.
8. **The lab computer updates itself.** The next time BenchTrace is started there, it offers the new version. GitHub can take about five minutes to show a new `latest.txt`.
9. **Confirm on the instruments.** Help, About shows the new version. Record one short run and open the file that changed. A change to `Devices.cs` also gets the live check below, on the computer the instruments are connected to.

### Changes to exported files

- Spreadsheets and scripts that read the files depend on the column names and their order. Add a column at the end. Renaming or reordering one breaks whatever reads it.
- A new version does not rewrite run folders that already exist. Each keeps its raw logs, so nothing measured is lost when a format changes.

### Get the source, test and build

These steps are for whoever changes the program. They need [Git](https://git-scm.com/download/win). Nothing else has to be installed: the C# compiler is part of Windows.

```powershell
git clone https://github.com/kazzurt/BenchTrace.git
```

From the `Source and tests` folder of the clone:

```powershell
powershell -ExecutionPolicy Bypass -File .\Build.ps1 -TestOnly
```

This runs the checks on simulated instruments. Nothing needs to be connected, and the windows it opens stay off screen. It prints a `PASS` line for each check and stops with an error if one fails.

```powershell
powershell -ExecutionPolicy Bypass -File .\Build.ps1 -TestOnly -LiveTest
```

This runs the same checks and then records about 7.5 seconds from the real instruments. Close BenchTrace first, and leave the gauge unloaded and the stand still. It sends no motion command.

```powershell
powershell -ExecutionPolicy Bypass -File .\Build.ps1 -TestOnly -NetworkTest
```

This also fetches the published list and program from this repository and checks them against their hashes.

The commands, the source files and the test records are described in [Build notes.md](<Source and tests/Build notes.md>).

## What has been tested

- 126 checks on simulated instruments, including a complete run from the real window, a fault raised in the window during a recording, a change of gauge, a run from a simulated Series 4 gauge, and an update offered and installed from the window with a stand-in for the network.
- A live check of version 3.0.0 on the gauge and the control panel on 18 December 2026, with the instruments idle: 256 force readings per second with no gaps, travel aligned to every force reading, all files written.

- After 3.2.0 was published on 22 December 2026, a copy built to believe it was an older version updated itself from this repository on the development computer, from the bar and with `--update`. The install line above was run over 3.1.0, with BenchTrace open, and with nothing installed.

Versions 3.1.0 and later have passed the simulated checks. On the lab computer, 3.2.0 was used with the M5-50 and with a second Series 5 gauge on 22 December 2026. An M4-012 was connected to 3.2.0 and 3.3.0 and was not accepted by either: it reports its model and serial number but has no settings list, which 3.3.1 allows for. No run from it has been recorded yet.

Not yet tested: pulling a USB cable during a run, a recording of an hour or more, and the accuracy of travel and its timing while the crosshead moves. The first drop is a candidate for review, and its limits have not been checked against any material. The full list is in the build notes.

## In this repository

| Path | Contents |
| --- | --- |
| `BenchTrace.exe` | The program. Placed in the program folder it is the installed copy. It also runs from any folder |
| `latest.txt` | The newest version, the hash of its program and one line on what changed. Installed copies read it |
| `Quick start.md` | How to run a test and read the screen. The same page is under Help in the program |
| `PRODUCT.md`, `DESIGN.md` | What the program is for, and its visual rules |
| `Source and tests/` | C# source, `Build.ps1`, the build notes and the tests |
| `Source and tests/Verification/` | Test records and pictures of the screens |
