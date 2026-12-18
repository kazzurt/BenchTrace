# BenchTrace build and verification

## Version 3.0, December 18, 2026 (Claude)

Version 3.0 is a rebuild of the interface on the 2.1 acquisition code, with protection for the recording, run identity, an Excel workbook, a one-page report, remembered settings and an installer. The product facts are in [PRODUCT.md](<../PRODUCT.md>) and the visual system in [DESIGN.md](<../DESIGN.md>). The 2.1 source and program are kept in `Verification/BenchTrace 2.1 before menu crash fix`.

### Repository

The project is published at [github.com/kazzurt/BenchTrace](https://github.com/kazzurt/BenchTrace) since 18 December 2026. The repository is public. Installation on a lab computer is described in [README.md](<../README.md>).

- Published: the source, `Build.ps1`, these notes, the documents at the top level, the two built programs, the written records (`.txt`) in `Verification` and `Verification/BenchTrace 3.0 screens`.
- Kept on the development PC only, by `.gitignore`: `Recordings`, `Example export`, `BenchChecks.exe`, and in `Verification` the run folders, the workbooks and the copies of versions 2.0 and 2.1. Links in these notes to those folders do not work on GitHub.
- `.gitattributes` turns off line-ending conversion, so a clone holds the same bytes as the development PC. The two programs in the repository are the builds whose hashes are in the build record.
- Building replaces the two programs with a new compile, which Git then shows as changed. The tests rewrite five files in `Verification/BenchTrace 3.0 screens` as well. Commit the programs together with the source they were built from and a new build record.
- Checked on 18 December 2026 after the first push: a clone made with the README's command held 51 files, each identical to the development copy, and the two programs matched the hashes in the build record. In that clone `Build.ps1 -TestOnly` passed all 89 checks in 25 seconds and `Build.ps1 -NoTests` built both programs. Installing from a clone on another computer has not been tried.

### Build

Standalone x64 Windows Forms program for .NET Framework 4.8, built with the C# 5 compiler that ships with Windows. No SDK, package restore or Python is needed. Run from this folder in PowerShell with BenchTrace closed. On a PC whose PowerShell refuses scripts, start it with `powershell -ExecutionPolicy Bypass -File .\Build.ps1`.

| Command | Purpose |
| --- | --- |
| `.\Build.ps1` | Compile, run the simulated tests, then build `BenchTrace.exe` and `BenchTrace Setup.exe` in the parent folder |
| `.\Build.ps1 -TestOnly` | Compile and run the simulated tests only |
| `.\Build.ps1 -NoTests` | Build the two programs without running the tests |
| `.\Build.ps1 -TestOnly -LiveTest` | With both instruments connected and idle, record about 7.5 seconds from them and check alignment, the files and the gauge's restored rate |
| `.\Build.ps1 -TestOnly -LegacyTests` | Also load the original Force Trace recordings |
| `.\BenchChecks.exe --recover-copy "<run folder>"` | Rebuild the tables for a copy of an interrupted run. The original is only read |

The simulated tests open windows off screen and do not take the keyboard focus. They write their pictures to `Verification/BenchTrace 3.0 screens` and their runs to dated folders in `Verification`.

### Source files

| File | Contents |
| --- | --- |
| Analysis.cs | Version, run identity (`RunInfo`), analysis options, the run model, peaks and the first-drop search |
| Devices.cs | USB discovery, the gauge and controller threads, start and stop. Inherited from 2.1 |
| Files.cs | Raw recorder, loader, the typed measurement table, export, interrupted-run recovery |
| PlotData.cs | View state and the reduced point set for display |
| Theme.cs | Palette and the drawing helper (`Canvas`) |
| Chart.cs | The plot, shared by the window, the report and the printer |
| Dashboard.cs | Paints the window below the menu bar and publishes the click targets |
| Settings.cs | Remembered settings, the fault log, menu lifetime, the dialogs |
| Report.cs | The one-page report: PDF through the Windows PDF printer, an image when there is none, and printing |
| Workbook.cs | The Excel workbook writer |
| Install.cs, Setup.cs | Per-user installation and removal |
| Program.cs | The session, the main window, the quick-start window and the entry point |
| Tests.cs, Simulation.cs, WorkbookTests.cs | The test program and the simulated instruments. Not part of the desktop program |

### What changed from 2.1

- **The recording no longer depends on the window.** The instruments and the run belong to a session that outlives the window. If a fault escapes the message loop, `Program.Run` logs it and opens a new window on the same session while the acquisition threads carry on. Three such faults within two minutes stop and save the run and close the program. Faults raised inside an event handler are logged and the program continues. The fault log is in `%LOCALAPPDATA%\BenchTrace\Logs`.
- **Interrupted runs are recovered.** A run folder with raw readings and no `Analysis.txt` is offered for rebuilding when the program starts. `Analysis.txt` is the last file an export writes, so a run cut off while its tables were being saved is caught as well. The run's identity and analysis settings are written when it starts, so it is rebuilt with the settings it was recorded with. The loader leaves out a half-written last line and says so in the run note.
- **A file that is open elsewhere no longer spoils a save.** Every derived file is written under a temporary name and then put in place. If `Measurements.csv`, the workbook or the report is open in another program, that file is left as it was, the others are written, and a message names it. The list is rebuilt on every save and recorded in `Analysis.txt`.
- **A second copy does not start.** It brings the running copy forward. Two copies would contend for the COM ports.
- **Serial ports close without raising.** `Wire.Dispose` swallows the errors a pulled USB device causes, and the port stream's finalizer is suppressed after opening, because that finalizer can throw on the finalizer thread and end the process.
- **Run identity.** Specimen ID, operator and notes are saved in `Test info.txt` when the run starts and again when it stops. The folder is named for the specimen and the start time. An ID that ends in a number advances after each saved run.
- **Excel workbook.** Summary with charts, a reduced plot table, and the complete measurement table from the same typed rows the CSV uses.
- **Report.** One page with the plot, numbered results, run details and notes. It is printed to `Microsoft Print to PDF` on a helper thread with a 30 second limit, under a temporary name that replaces the report only when the spooler has finished it. If that printer is missing or does not answer, a PNG is written instead, so a printer problem cannot hold up the end of a run.
- **Settings are remembered** per Windows user in `%APPDATA%\BenchTrace\settings.txt`: analysis options, columns, the speed unit, operator, next specimen ID, view, window position, data folder, and which files are written.
- **Data folder.** A `Recordings` folder beside the program is used when there is one. Otherwise recordings go to `Documents\BenchTrace\Recordings`. Tools, Change the data folder sets another.
- **A run with no readings leaves no folder.**
- **Opening an old run no longer changes the settings for the next run.** With a run on screen, Test setup shows that run's own settings and a tick box decides whether they are also used for new runs. The box starts clear for a run opened from a file.
- **The Data columns choice no longer hides things on the screen.** It selects columns in the tables only.
- **The gauge's battery flag is read as the manual defines it.** The last LIST field is the remaining battery power, B0 full to B3 minimum ([Series 5 user's guide](https://mark-10.com/downloads/product-downloads/manualSeries5.pdf), section 9.7). The M5-50 reported B3 at the start of every run on December 18.

### Independent reviews

Two agents that did not write the code reviewed it before release, one for defects and one for the interface. Their findings were fixed in this build.

Code review, thirteen findings:

1. Closing the window while changes were being saved ahead of a new run started a run that could not be stopped. `StartNow` now refuses once the window is closing.
2. Notes typed while a run was being saved were marked as saved and never written. Typing now reaches the run only while it records, and anything typed later shows as an unsaved change.
3. A fault in painting or on the timer could leave a dead window or append to the fault log 25 times a second. Both are caught, the log writes a repeated fault once in ten seconds with a cap per session, and after three faults in a row the window is replaced.
4. A recovered run was analysed with the current settings. `Run settings.csv` is now written at the start of a run.
5. A run cut off after `Results.csv` was written was never offered for recovery. The marker is now `Analysis.txt`.
6. The report check could take an old PDF for a new one, or miss a PDF the spooler finished late. See Report above.
7. Test setup could overwrite a loaded run's own analysis settings with the current ones. With a run on screen the dialog now opens with that run's settings, and whether they carry over to new runs is a tick box.
8. A table open in Excel left the run's files half updated and blocked the next start. See above.
9. The run note grew with every failed save. File problems are now kept apart from the run note and rebuilt each time.
10. Uninstall could leave the program behind and would have deleted everything in its folder. It now reports first, then deletes only the program file and removes the folder only if it is empty.
11. On exit the program waited 12 seconds for the run to be saved and then released the instruments. It now waits for the recording thread to finish.
12. A long specimen ID could push the workbook and report past the 260-character path limit. The folder label is capped at 40 characters.
13. A recovery notice clicked during a run was dismissed without acting, and unsaved notes were dropped on Exit, Open run and recovery. The notice now waits, and those three ask first.

The reviewer then checked the fixes. Nine were confirmed and four were tightened: derived files are replaced in one step where the disk allows it; window faults stop a run only when three fall within two minutes, so an occasional display glitch cannot; a second copy started while the first is still saving says so; a recovery notice comes back if the save question is cancelled; and "save before closing" keeps the window open when a file could not be written. Those last changes were tested by the simulated suite and were not reviewed again.

Design review, six findings: result numbers in the table now show whether their mark is on the plot, and the marks are drawn in every plot and at the head of a live trace. The moving mean is drawn over a lighter force line. The band says Next specimen after a run, the line above the plot names the run on screen, and the notes box says which run it belongs to. The span in view is always shown. The minus sign is drawn level with the figures. An empty plot shows no made-up scale.

### Evidence

The record of the final build is [BenchTrace 3.0 build and test record.txt](<Verification/BenchTrace 3.0 build and test record.txt>). All checks ran on simulated instruments.

- Analysis, CSV, split tables and the 2.1 raw format: the 2.1 checks, unchanged.
- The typed table equals `Measurements.csv` in every cell of a 1,281-row run with all 26 columns.
- Specimen, operator, multi-line notes and start time survive a save and load.
- A run cut off in the middle of a line is found, also when its first table had already been written, is rebuilt less only that line, and is then no longer listed.
- A save made while `Measurements.csv` is held open by another program names that file, leaves it unchanged, writes the others, and leaves no temporary file. The next save clears the problem.
- Settings survive a save and load.
- The report is saved as a PDF. Its text can be selected, and the page was rendered and read.
- The workbook writer was checked against Excel itself by a separate agent: five sample workbooks, the recorded run of 09:28 and a 1,050,000-row run opened without repair. The record is in [Workbook checks 2026-12-18](<Verification/Workbook checks 2026-12-18/Excel checks.txt>).
- The real window ran a complete test on simulated instruments: named folder, raw logs, tables, workbook, report, next specimen ID.
- A fault was raised in the message loop during a second run. The recording continued without a gap, a new window opened with a notice, the run was saved and the fault was logged.
- Ten menu open and close cycles for five close reasons, without the 2.1 disposal fault.
- `BenchTrace.exe` was started on this PC, stayed responsive, deferred a second copy and closed normally.
- `BenchTrace Setup.exe /quiet /nodesktop` installed the program, the Start menu shortcut and the uninstall entry. `BenchTrace.exe --uninstall /quiet` removed all three and kept the settings. This ran in the agent's own session.
- The run that the 09:33 crash interrupted was rebuilt from a copy: 2,959 force readings to 11.555 s and 369 travel readings, with tables, workbook and report. The copy is in `Verification/Recovery check of Test 2026-12-18 093305.704 …`. The original in `Recordings` was not touched and will be offered for rebuilding when BenchTrace 3.0 first opens.

### Checked on the instruments, 18 December 2026, 12:50

The instruments were unplugged during the rebuild and reconnected afterwards. The record is in [BenchTrace 3.0 live instrument check 2026-12-18.txt](<Verification/BenchTrace 3.0 live instrument check 2026-12-18.txt>).

- `BenchChecks.exe --live` passed all five checks on the M5-50 (COM11) and the control panel (COM12): 1,934 force readings in 7.55 s (256 per second, no gap over 50 ms), 232 travel readings, every force reading aligned, all twelve files written, both connections ready afterwards. The run is in `Verification/Hardware check 2026-12-18 125042`.
- The gauge reported `AOUT250` before and after, and battery state `B3` with the USB cable connected.
- `BenchTrace.exe` was started with both attached and reached READY with both ports ticked, live force and position shown, and the notice for the interrupted 09:33 run offered. Capture: `Verification/BenchTrace 3.0 screens/Window ready on the instruments.png`.
- The instruments were idle: no load on the gauge and no crosshead motion.

### Not yet verified

- A run started from the window's Start button on the instruments. The window was tested on simulated instruments and the acquisition code on the real ones, not yet both together.
- Pulling a USB cable during a run. The simulated outage test covers lost replies, not a removed device.
- Installing on the lab computer from a real Windows session. The programs are not code-signed, so Windows may ask for confirmation when the file arrives by download or e-mail.
- The lab computer needs the Mark-10 USB driver. This PC uses version 6.6.1.0 from Mark-10 Corporation.
- A long recording at the real 256 readings per second. Memory use grows by roughly 100 bytes per reading, about 90 MB per hour.
- Synchronisation and travel accuracy during motion, and the first-drop limits against any material. Both are open from 2.1.

## Earlier versions

### Menu crash fix, version 2.1.1, December 18, 2026 (Claude)

Versions 2.0 and 2.1 each ended once with an unhandled `System.ObjectDisposedException` (Windows Application log, .NET Runtime event 1026, 09:21:37 and 09:33:17). The stack was the same both times: `ToolStripDropDown.SetVisibleCore` → `ReparentToDropDownOwnerWindow` → `Control.CreateHandle`, reached from `ModalMenuFilter.ProcessMouseButtonPressed`. The second crash interrupted the run in `Recordings/Test 2026-12-18 093305.704`. Its raw logs hold 2,959 force readings to 11.55 s. The tables were never written and the gauge was left at AOUT250.

Cause: the Data menu, the Measured / From speed menu and the two pickers in Test setup each disposed themselves in their own `Closed` event. Windows Forms uses the menu's window handle again after raising `Closed`, so every close threw. A close caused by clicking elsewhere throws inside the message filter, where nothing catches it. A standalone reproduction of the 2.1 pattern threw on click-away, item selection and focus change, and closed cleanly once the dispose was removed.

Fix: `Menus.Own` in Settings.cs holds every menu. A closed menu is released when the next one opens or when the main window is disposed. The [regression record](<Verification/Menu crash 2.1.1 regression checks.txt>) shows the full simulated suite of that build passing. In 3.0 the Data menu and the pickers are ordinary dialogs, and the one remaining pop-up menu goes through `Menus.Own`.

### Version 2.1, December 18, 2026 (Codex)

Devices.cs contains automatic USB discovery by VID, PID and serial, the gauge and stand workers, and stop handling. The December 17 observations were M5-50 serial 3927403 on COM11 and controller USB serial 4194239 on COM12. Both replied at 115200 8N1. The gauge responded at about 256 readings per second for AOUT250 and rejected AOUT500. The controller replied to a single lowercase x with 02.859 in. The exact stand model remains unconfirmed. See the [Series 5 communication commands](https://mark-10.com/downloads/product-downloads/manualSeries5.pdf#page=22) and [Mark-10 travel request reference](https://mark-10.com/downloads/product-downloads/manualESM303.pdf#page=35).

Analysis.cs normalizes signed N, handles the controller's mm and inch replies, and calculates peaks, first-drop candidates and aligned travel. The original Force Trace files supplied no polarity metadata. Legacy replay assumes their recorded signs were standard, as verified at initial setup.

The [2.0 regression record](<Verification/Build and regression checks.txt>) covers the simulated two-port test, outage recovery, CSV selection and splitting, first-drop cases, loading both legacy runs, and matching the 72,206-row export against its source.

#### USB fix and physical verification

The initial 2.0 build was tested offline. When the user reconnected both instruments, COM11 was already transmitting about 256 readings per second. COM12 passed copies of force and configuration replies through from the gauge. Version 2.0 rejected both inputs because they were not quiet on opening. The original executable and affected code are under Verification/BenchTrace 2.0 before USB fix.

Version 2.1 observes pre-existing force output at idle, pauses it for the run handshake, and verifies the previous selected rate at stop. The stand's travel reply can interrupt a force line, as in `0-02.279 in`. On the controller side the program discards queued forwarded text before sending x, ignores non-travel lines and identifies the complete signed travel field at the end of a reply. COM11 remains the sole source of force. The [regression tests](<Verification/USB 2.1 regression checks.txt>) cover mixed messages, existing automatic output, positive and negative travel, hotplug, outages and recovery.

The first physical test aligned 1,923 readings with 246 travel replies. The [second physical test](<Verification/USB 2.1 hardware checks.txt>) began with AOUT250 already streaming. Over 7.5588 s it aligned 1,936 gauge samples to 247 controller replies. Every controller reading was −2.279 in (−57.8866 mm) and the mean controller round trip was 2.42 ms. All 1,936 aligned positions were interpolated. The pre-test and post-test LIST replies matched. The [measurements](<Verification/Test 2026-12-18 092818.567/Measurements.csv>) and separate raw logs are retained.

No motion commands were sent. A stationary test cannot verify dynamic synchronization or travel accuracy during motion. The next engineering check is comparison against known travel and representative material failure data.
