# BenchTrace build and verification

## Version 3.3.1, December 22, 2026 (Claude)

Version 3.3.1 corrects how 3.3.0 classifies a Series 4 gauge, after the first real one was connected.

Kurt updated the lab computer to 3.3.0 from the update bar, the first update made that way there, and plugged in the M4-012 set to real-time mode, USB and 115,200 baud. BenchTrace reported "LIST returned *10" and never asked for a model. That one line is the gauge's own answer, and it shows that the Series 4 manual is incomplete: the gauge answered `RM` and `RS` with a model and a serial number that 3.3.0 accepted, and refused only `LIST`. Version 3.3.0 had assumed, from the manual, that a Series 4 gauge refuses `RM`. Having been given a name, it treated the gauge as a Series 5 and failed at the settings list.

Published on 22 December 2026 with the tag `v3.3.1`.

### What changed from 3.3.0

- **A gauge that names itself and has no settings list is read by request under its own name.** For a device that has just named itself for the first time, `Devices.Lists` asks `LIST`. If that is refused or unanswered, the reading request is answered, and `LIST` is refused or unanswered again, the gauge is kept as `Basic` and `Named`, with the model and serial number it gave. It is saved with `|query|named` at the end of its `ForceGauge` line, which version 3.3.0 still reads as a gauge read by request.
- **No model is typed for such a gauge**, and the Model button in Tools, Instruments is not offered for it. A gauge that refuses `RM` as the manual describes is still handled as in 3.3.0, with the model entered by the user.
- **Its identity is checked at every connection**, as a Series 5's is: it is asked `RM` and `RS` and has to give the same answers before the reading request is sent.
- **Nothing changes for a gauge BenchTrace already knows.** A Series 5 in the settings is asked `RM`, `RS`, `LIST` and `?C` as before and never goes through the new questions.

### Evidence

The record of the build is [BenchTrace 3.3.1 build and test record.txt](<Verification/BenchTrace 3.3.1 build and test record.txt>). All 126 checks ran on simulated instruments: the 124 of version 3.3.0 and two new ones.

- A simulated gauge that answers `RM` and `RS` and refuses everything else but the reading request, as the M4-012 did, is taken as read by request under its own model and serial number. It was asked `RM`, `RS`, `LIST`, `?`, `LIST`, `?`, and was never asked for the list again.
- A run from it carries the model and serial number it gave and records `Protocol=polled`. It is remembered that way, and a changed model or serial number is refused as an unexpected identity.

### Independent review

The agent that reviewed 3.3.0 read this change. It confirmed that a Series 5 gauge already in the settings cannot be reclassified, that one bad `LIST` answer cannot misfile a new Series 5 gauge, and that a named Series 4 gauge is sent only `RM`, `RS` and `?`. Two points were changed on its advice: the settings line is written so that 3.3.0 can still read it, and the identity questions are sent only into a silent line. Those two were tested by the suite and not reviewed again.

### Checked after publishing, 22 December 2026

On the development PC, in the agent's own session: the published 3.3.0 program, fetched from its tag with the hash in its record, was run with `--update`. It replaced itself with the published 3.3.1, the 3.3.1 program started, and its first window removed the earlier one. This is the update the lab computer makes from the bar.

### Not yet verified in 3.3.1

- **The reading request on the real M4-012.** What is known from the lab is its answers to `RM`, `RS` and `LIST`. Its answer to `?`, and how many readings per second it gives, are still from the manual.
- The manual left out `RM` and `RS`, so it may leave out more. If the gauge also supports automatic output, BenchTrace does not use it.
- Everything listed as not yet verified for 3.3 below, except that a real Series 4 gauge has now answered.

## Version 3.3, December 22, 2026 (Claude)

Version 3.3 reads Mark-10 Series 4 gauges as well as Series 5.

On 22 December 2026 the lab computer was brought to 3.2.0 with the install line. Kurt reported that a second Series 5 gauge then worked when plugged in, which is the first time a gauge other than the M5-50 was used, and that an M4-012 was not recognised. The lab also has gauges he gave as M4-050 and M4-420. He asked for the M4 series to be recognised.

Published on 22 December 2026 with the tag `v3.3.0`. This is the first version the lab computer receives through the update bar.

### Why 3.2 refused the M4

The Series 4 user's guide, section 9.1.3, lists four commands: `?` (request the displayed reading), `MEM`, `STA` and `CLRMEM`. Anything else is answered with the error code `*10`. A Series 4 gauge therefore cannot answer `RM` or `RS` (model and serial number), `LIST` (settings) or `AOUT` (automatic output), and 3.2 asked for all four. The answer to `?` is the value, a space and the unit when the gauge's Data Format is Numeric + Units. Invert Polarity and Omit Polarity change the sign and cannot be read back. `?` returns what the display shows, so in a peak mode it returns the peak. The manuals were read from Mark-10's site on 22 December 2026: `manualSeries4.pdf` and `manualSeries5.pdf` under `mark-10.com/downloads/product-downloads/`.

### What changed from 3.2

- **A gauge that cannot name itself is taken as one read by request.** A device given the gauge role is asked `RM` as before. Only `RM` decides what it is, and only twice over: `RM` refused or unanswered, the reading request answered, and `RM` refused or unanswered again (`Devices.Names`). One slow or garbled answer therefore does not turn a Series 5 gauge into something else, and a failure of `RS` is an ordinary failed try. Such a device is kept as `Basic` in the roster, with the serial number from its USB identity. It is saved in `settings.txt` with `|query` at the end of its `ForceGauge` line.
- **The user enters the model.** A bar asks for it once, through `ModelForm`, and Tools, Instruments has a Model button. The dialog lists what has to be set on the gauge, because BenchTrace cannot read it: real-time mode, USB selected, Numeric + Units, Invert Polarity and Omit Polarity off.
- **Recording by request.** `Devices.Poll` writes `?`, reads one line and repeats as fast as the gauge answers. Each reading is timed at the middle of its request, as the travel readings are. A request is only sent into a silent line: before the first one, after anything unreadable, and whenever the gauge has sent something by itself, the line is left to fall silent first (`Settle`). After a request that got no answer in 400 ms, a late answer is waited for and dropped, so that it cannot be taken for the next request's. An answer is kept only if it is a value with the run's unit and the gauge's usual number of decimals. Anything else, such as the tail of a cut line or an error code, is left out and counted in the run note. Twenty of those in a row, or a second and a half without a reading, end the run with a message, and so does a reading in another unit. There is no stream to start, stop or restore. `Instruments.txt` records `Protocol=polled`, and the Setup line says that mode, filters and polarity are as set on the gauge.
- **Gaps.** A run read by request counts a silence of more than 250 ms as a gap, where a stream run counts 50 ms. The limit goes with the run: it is used while recording, when the run is loaded again and when it is worked out again, and the screen, the report, the workbook and `Analysis.txt` name the limit they used.
- **Decimals.** Force was shown to two decimals. It is now shown to between two and five, from what the gauge's own readings resolve: `Format.Digits`. An M4-012 reading of `0.2534 N` is shown to four. This covers the large readout, the results table, the pointer read-out on the plot, the report and the number format of the force cells in the workbook. Files were already written with full precision.
- **Messages.** A device that gives no answer is now told to check that USB is selected as well as the baud rate. A Series 4 gauge set to Numeric Only is refused with the setting to change.
- **Nothing changes for a Series 5 gauge:** the same commands in the same order, the same checks and the same stream.

### Evidence

The record of the build is [BenchTrace 3.3 build and test record.txt](<Verification/BenchTrace 3.3 build and test record.txt>). All 124 checks ran on simulated instruments: the 115 of version 3.2 and nine new ones.

- A simulated Series 4 gauge, which answers `?` and refuses everything else with `*10`, is listed, given the role, and taken as a gauge read by request. It was asked `RM` exactly twice and after that only `?`. A second one that ignores `RM` instead of refusing it is recognised the same way.
- A simulated Series 5 gauge that answers `RM` and refuses `RS` is never taken for a Series 4. It loses the role after three tries, having been sent only `RM` and `RS`.
- A run from the Series 4 gauge was recorded at the simulated gauge's pace with no gaps counted, carries the model the user entered and the USB serial number, records `Protocol=polled`, names 250 ms in `Analysis.txt`, and loads again with the same count and no gaps.
- Three answers that arrived without their beginning, `34 N` in place of `0.2534 N`, were left out and counted in the run note. Two answers that arrived after their request had timed out, and a reading sent from the DATA key, were dropped as well. None became a reading.
- A gauge that stops answering ends the run with a message and the readings so far.
- It is kept in the settings file with its model. Readings without a unit are refused and the message names the setting.
- In the real window: the model is asked for, the band names the gauge once it is entered, and the question comes back when the gauge is taken off the list and added again.
- Readings 70 ms apart are 39 gaps in a stream run and one in a run read by request, also after the run is worked out again.
- The decimals follow the gauge's reading for newtons, millinewtons and pounds-force, and stay between two and five.
- The window drawn for a small gauge shows four decimals in the readout and the results without overflowing: `Verification/BenchTrace 3.0 screens/Layout Series 4 gauge.png`.

### Checked after publishing, 22 December 2026

On the development PC, in the agent's own session, against the published repository.

- GitHub served the 3.3.0 list and the main-branch program about four minutes after the push.
- `BenchChecks.exe --network` passed: the list names 3.3.0 and that version's program has the listed hash.
- **The update the lab computer will make.** The published 3.2.0 program, fetched from its tag with the hash in its record, was run with `--update`. It replaced itself with the published 3.3.0 and kept 3.2.0 beside it as `.old`. The 3.3.0 program then started, and its first window removed the earlier one.

### Independent review

An agent that did not write the change read it against seven rules: nothing changes for a Series 5 gauge BenchTrace knows; a Series 5 gauge can never be filed as a Series 4 by accident; the control panel is still sent only `x` and a device without a role nothing; a run read by request holds correct data; the gap limit is used consistently; the decimals stay in range and lose no precision; and no new exception or race. It confirmed five as written and found defects in two, fixed in this build:

1. One bad answer could file a Series 5 gauge as a Series 4 for good: a refused `RS`, or a single garbled `RM`. Only `RM`, refused or unanswered twice, now decides.
2. Reading by request could take the tail of a cut line, or a late answer, for a reading. Requests now go only into a silent line, and an answer has to have the gauge's usual number of decimals.
3. The workbook still showed force to two decimals. Its force cells now follow the gauge.
4. The model was not asked for again after a gauge was taken off the list and added back. It is now.
5. Blank answers could keep a run alive without readings, and an answer without a unit was accepted in the middle of a run. Both now count as unreadable.

The reviewer then read the fixes and confirmed them, with one path left open: an answer that arrives just after its request has timed out could be taken for the next request's. That was closed afterwards, with the workbook's moving mean given the same decimals as the force, and both were tested by the suite but not reviewed again.

One point it raised is a limit, not a fix: a stand's control panel that someone confirmed as a force gauge by mistake is now also sent `?`, and if it passes the gauge's readings on, it could be kept as a gauge read by request. The confirmation names the serial number and says it must not be the control panel.

### Not yet verified in 3.3

- **No Series 4 gauge has been connected to this version.** The simulated gauge was built from the manual. What the code assumes and cannot know:
  - that the gauge answers `RM` with `*10`, or not at all, and does not answer with something else;
  - that Windows lists it under the same USB identity as the Series 5 gauges, so that the yellow bar appears at all. This is likely: Mark-10's USB driver 6.6.1.0 on the development PC names one identity, `VID_10C4&PID_83AA`, for every "Mark-10 USB Device";
  - that the serial number in its USB identity is the one on its label;
  - how many readings per second it gives when asked as fast as it answers. Mark-10's site says 25 to 50 per second is typical with their own software.
- **Settings BenchTrace cannot check on a Series 4:** a peak mode, inverted or omitted polarity, and the filters. A wrong one gives wrong data without a message. Pushing and pulling by hand before a run is the check.
- **How fresh a Series 4 reading is.** `?` returns the value on the display. If the display is refreshed less often than the gauge is asked, readings repeat, their times are late by up to one refresh, and a short peak can be missed.
- **What the gauge's keys do during a run:** DATA, UNITS, ZERO and MENU. A unit change ends the run with a message. A reading sent from the DATA key between two requests is dropped; one that arrives while an answer is awaited is taken as that answer, which puts a real reading about one request early. The rest was not tried.
- **Whether a Series 4 gauge always sends the same number of decimals.** The manual says the number depends on capacity and resolution. If a gauge changed it within a run, those readings would be left out and reported.
- **The first-drop rule on a slow run.** Its mean window and hold count are in readings, and its limits in newtons were chosen with the M5-50.
- Everything listed as not yet verified for earlier versions below.

## Version 3.2, December 22, 2026 (Claude)

Version 3.2 makes BenchTrace update itself, and makes it one program file with no separate Setup.

The first update of the lab computer, from 3.0 to 3.1 on 22 December 2026, did not go through. The README's update needed Git, the `BenchTrace source` folder and `BenchTrace Setup.exe`. PowerShell answered that the Setup file was not there, the folder was hard to find, and when it was found it held no Setup file. Git had already failed to be found after its own installation on 21 December. Kurt asked for an update that is easy and reliable, starting with this one. Why the Setup file was missing was not established: I have not seen the lab computer.

Published on 22 December 2026 with the tag `v3.2.0`. Before it was published, Kurt ran the new install line on the lab computer. It fetched the program then on the main branch, 3.1.0, into the program folder and BenchTrace opened. That showed that the lab computer reaches the repository and that Windows there lets the downloaded program run.

### What changed from 3.1

- **The program updates itself.** When it starts, a background thread reads `latest.txt` from the repository's main branch: the newest version, the SHA-256 of its program and one line of notes. If the version is newer, the window shows a bar with Update now and Later. Help has Check for updates, and Look for updates when BenchTrace starts switches the look off. All of this is in `Updater.cs`.
- **Update now** downloads `BenchTrace.exe` from that version's tag in the same repository, checks its hash against the list and its product name and version, and writes it beside the running program as `BenchTrace.exe.new`. Anything unsaved is then offered for saving. The running program is renamed to `BenchTrace.exe.old`, the new file takes the name, and the window closes. `Main` starts the new program with `--updated` and the run that was on screen, and waits to see it come up. If Windows will not start it, or it stops at once, the earlier program is put back under its name and started. The new program's first window deletes `.old`.
- **Limits built in.** Only addresses under `https://raw.githubusercontent.com/kazzurt/BenchTrace/` are requested, a redirect is refused, the whole download has 45 seconds, and no sign-in is offered to a proxy. Nothing is downloaded before Update now is selected. The offer is not shown while a run is recording or being saved, and it waits behind every other notice.
- **One program file.** `BenchTrace Setup.exe` and `Setup.cs` are gone. `BenchTrace.exe` placed in `%LOCALAPPDATA%\Programs\BenchTrace` registers itself each time it starts: the entry in Windows' list of installed apps, the Start menu shortcut and, the first time, a desktop shortcut. A copy run from another folder that has no `Recordings` folder beside it offers to install itself, and Help, Install on this computer does the same.
- **Install, first update and repair are one PowerShell line** in the README. It downloads the program from the main branch into the program folder and starts it.
- **For scripts.** `BenchTrace.exe --install` installs the copy it is run from, and `BenchTrace.exe --update` updates in place, both without a window. They return 0 when done, 1 when not, and 2 when a copy is open. `--uninstall` now also removes `.old` and `.new`.
- **`Build.ps1`** no longer builds Setup. After building the program it writes `latest.txt` from the program's version and hash and the first line of `Release note.txt`. `-NetworkTest` fetches the published list and program and checks them. `-UpdateTrial` builds a copy that believes it is version 3.1.99 into `Verification/Update trial`, which is not published.
- **The version number** is now in two places: `App.Version` in `Analysis.cs` and the assembly lines in `Program.cs`.
- **Publishing order.** The tag is pushed before the branch, because installed copies fetch the program from the tag that `latest.txt` on the main branch names.

### Evidence

The record of the build is [BenchTrace 3.2 build and test record.txt](<Verification/BenchTrace 3.2 build and test record.txt>). All 115 checks ran on simulated instruments: the 103 of version 3.1 and twelve new ones.

- The list is read, version numbers are compared as numbers, and a list without a proper version and hash is refused.
- A checked download takes the program's place and the earlier program is kept beside it. A download with the wrong hash, or one that is not the version in the list, is not used and leaves nothing behind.
- A swap that cannot finish leaves the program in use under its name. Tidying up never removes the only copy.
- A new program that Windows refuses to start, and one that stops at once, are taken out again and the earlier program is put back. The stand-ins were a text file and a copy of `whoami.exe`.
- In the real window, with a stand-in for the network: a newer version found during a recording is not shown until the run is saved, nothing is downloaded before Update now, and the window then closes naming the program to start and the run to open again.
- With real programs on this PC: a copy started with `--updated` waited while the copy it replaces was open and showed its window 0.3 s after that copy closed. The published 3.1.0 was put in the program folder with the README's going-back line and its hash matched its record. `BenchTrace.exe --install` run from another folder replaced it with 3.2.0, identical to the build, and registered it with the entry reading 3.2.0 and both shortcuts. The installed copy's first window removed the earlier program. `--uninstall /quiet` removed everything. These ran in the agent's own session.
- The updater's own download code fetched the published 3.1.0 program from the repository, and its hash matched the 3.1.0 record.

### Checked after publishing, 22 December 2026

These ran on the development PC, in the agent's own session, against the published repository.

- GitHub served 3.2.0 at all three addresses about 100 seconds after the push: the list and the tagged program at once, the program on the main branch last.
- `BenchChecks.exe --network` passed its three checks: the 3.1.0 program has the hash in its record, an address outside the repository is refused, and the list names 3.2.0 with a program of the listed hash.
- **A real update without a window.** A copy built with `Build.ps1 -UpdateTrial`, which believes it is version 3.1.99, was run with `--update`. It replaced itself with the published 3.2.0, hash as in the build record, and kept itself beside it as `.old`. A second `--update` changed nothing.
- **A real update from the window.** The trial copy was started with its window. It found 3.2.0 by itself and showed the bar with the release note. Update now was selected with a mouse message sent to the window. The new program's window was up 1.2 seconds later, the trial process had ended, the program file was the published 3.2.0, the running version read 3.2.0.0, one copy was running, and the new window had removed `.old`.
- **The install line, taken from the published README.** Over 3.1.0 in the program folder, which is the lab computer's state after 22 December: it put 3.2.0 in place and started it, and the program registered itself with the entry 3.2.0 and both shortcuts. With BenchTrace open: it failed with "being used by another process", started no second copy and changed nothing. With nothing installed: it installed, started and registered 3.2.0. `--uninstall /quiet` removed everything each time.

### Independent review

An agent that did not write the change read it against seven rules: nothing is downloaded or replaced without the user selecting it, and never during a recording; only the repository is asked and a tampered download never runs; a failed update leaves a working program under its normal name; the restart cannot leave two copies on the instruments or lose the run or the settings; a recording is never interrupted; no exception escapes; and nothing changes for someone who never updates. It confirmed the first, second, fifth and sixth as written. Its findings, all fixed in this build:

1. Update now could close the program with edits unsaved, when the save failed or when notes were typed during the download. The save is now asked for after the download, and a failed save stops the update.
2. The earlier program was deleted before the new one had shown it could start. It is now kept until the new program's first window, and put back if the new one will not start.
3. Installing a copy overwrote the installed program in place, which an interruption could leave half written, and carried over the mark Windows puts on downloaded files. It now writes a new file and renames it.
4. A rename that failed twice could leave no program under the normal name. Renames are retried, and tidying up gives a leftover the name when the program is missing.
5. A stalled download had no overall limit. It now has 45 seconds, and closing the window during a download cancels the update.
6. An unanswered offer hid messages about runs and instruments. Offers now wait behind them, and the install offer can be told not to ask again.
7. A shortcut that could not be made kept the program off Windows' list. The list entry is written first.
8. Windows credentials were offered to any proxy that asked. They no longer are.

The reviewer then read the fixes and confirmed them, with three further points that were changed afterwards and tested by the suite but not reviewed again: putting the earlier program back now retries its renames, the program that is put back is started as a copy taking over so that it does not report a copy already open, and tidying up stops when a download begins.

### Not yet verified in 3.2

- **3.2.0 on the lab computer.** The install line ran there once before 3.2.0 was published and gave 3.1.0. Whether security software there leaves a program alone that replaces itself is not known until the first update from the bar, which will be the version after 3.2.0. The programs are not code-signed. A program that downloads and replaces itself is something security software may object to.
- **What the hand-over cannot see.** It waits for the new program to become idle, which shows that it started, not that its window works. A new version that fails after that stays in place with the earlier program beside it as `.old` until the next start. A power cut between the two renames would leave no program under the normal name. The install line repairs both.
- **One path was not exercised by hand:** the save question before an update when the save fails, for example with the workbook open in Excel. Its logic was read by the reviewer and is not reached by the simulated window, which skips the question.
- **Trust.** The hash and the program come from the same repository. The check catches damage in transit, not a compromised GitHub account: whoever can push to the repository decides what an updating computer runs. Only signing with a key kept elsewhere would change that.
- **Proxies.** Behind a proxy that asks for a sign-in, or one that blocks GitHub, no update is offered and Check for updates says why.
- **Other Windows accounts.** Each account has its own copy. A 3.0 or 3.1 copy in another account needs the install line once.
- Everything listed as not yet verified for 3.1 and 3.0 below, including any run of 3.1 or 3.2 on the instruments.

## Version 3.1, December 21, 2026 (Claude)

Version 3.1 lets the lab change the force gauge without a new build. Version 3.0 accepted one gauge and one control panel, M5-50 serial 3927403 and control panel 4194239, fixed in `Devices.cs`. The request was to let the lab technicians swap the gauge for another model with another serial number.

Kurt reported on 21 December 2026 that version 3.0 was installed on the lab computer with the README's steps and works there. PowerShell did not find `git` after the Git installation until its program list was reloaded; the README now gives that line. I have not seen the lab computer.

Published on 21 December 2026 with the tag `v3.1.0`. The 3.0 commit of 18 December carries the tag `v3.0.0`, so the lab computer can return to it.

### What changed from 3.0

- **Instruments have roles.** `Roster` in `Devices.cs` holds which Mark-10 USB devices are force gauges, which one is the control panel and which are not to be used, by the serial number in their USB identity. It is saved per Windows user in `settings.txt` as an `Instruments=1` line followed by `ControlPanel=`, `ForceGauge=` and `NotUsed=` lines. A new installation, and a settings file written by 3.0, start with the M5-50 and the control panel, so the update needs no action at the bench.
- **A device with no role is never written to.** Detection now lists every Mark-10 USB device (`USB\VID_10C4&PID_83AA`). For one that has no role the window shows a yellow bar: "New Mark-10 device, serial …. Is it a force gauge?" with Use as the force gauge and Not a gauge. Use as the force gauge asks for confirmation and names the serial number, because gauge queries are then sent to that device.
- **A gauge names itself.** The last word of its answer to `RM` is taken as the model and of its answer to `RS` as the serial number. For a device that has not named itself before, the model has to start with M and a digit, as in M5-50, before `RS` is asked, and the serial number likewise before `LIST`. The two are stored once the gauge has also returned a settings list, and every later connection must give the same two answers. If it does not, the connection reports "Unexpected gauge identity" and asks nothing more. For the M5-50 this is the check 3.0 made.
- **A device that does not answer as a gauge loses the role.** A device given the gauge role that has not yet named itself gets three connections. After the third failure the role is removed and a bar says so. A device that is already sending data when it is connected is sent nothing at all, since stopping its output would mean writing to it before it had named itself. A gauge that has not named itself is not saved with the settings, so after a restart the question is asked again.
- **Every write is checked against the role.** The two instrument threads write through `Guarded`, which sends a command only while the device still has the role the connection was opened for. The check and the write happen under a lock that every change of roles also takes, so a role cannot change between them. Detection looks again at once when a role changes. `Begin` refuses a run unless the gauge link's device has the gauge role.
- **One gauge at a time.** With two known gauges connected neither is used and a bar names both.
- **A recording keeps its gauge.** While a run is active, detection leaves the gauge alone whatever else is plugged in.
- **Tools, Instruments** lists every device with its role, model and connection, and sets the roles, including the control panel's. OK applies only what the user changed, so what the instrument threads learned or withdrew while the dialog was open stands.
- **The band shows the model** of the gauge that is answering, next to its COM port.
- **Run records.** The model and serial number in a run's files are the ones the gauge reported. `Instruments.txt` records the control panel in use where 3.0 wrote a constant.
- **The live test** (`BenchChecks.exe --live`) uses the instruments set up for the Windows account that runs it.
- **Documents.** The README has the reload line for step 3, a section on changing the gauge and a section on how a change to the program is made. The quick start has a section on changing the gauge.

### Evidence

The record of the build is [BenchTrace 3.1 build and test record.txt](<Verification/BenchTrace 3.1 build and test record.txt>). All 103 checks ran on simulated instruments: the 89 of version 3.0 and fourteen new ones.

- A new device is listed, and nothing is written to it for two seconds while it has no role.
- Given the gauge role, a simulated M5-100 was asked `RM`, `RS`, `LIST` and `?C` in that order, named itself, and a run recorded from it carries `M5-100` and its serial number in `Instruments.txt` and after loading the run again.
- A gauge and a control panel that lose their role are sent nothing more, counted from the moment the role is removed.
- The first gauge is recognised again when it is plugged back in, and is not listed as new.
- With both gauges connected neither is written to, and the message names both.
- A known gauge that answers with another model is asked only `RM`, and one that answers with another serial number only `RM` and `RS`.
- A device that answers every command with a travel reading loses the gauge role after three connections, having been sent `RM` three times and nothing else. A device that is already sending force readings loses it having been sent nothing.
- In the real window: the question appears, and nothing is sent to the device while it is open or after the confirmation is declined. The question then comes back, accepting it makes the device the gauge, the settings file holds it with the first gauge and the control panel, and a second gauge plugged in brings up the two-gauge message. The confirmation was answered by the test, so the message box itself was not shown.
- The roles survive a save and load of the settings. A settings file from 3.0 gives the first gauge and control panel, a gauge taken off the list stays off, and a gauge that never named itself is not saved.
- OK in the Instruments dialog keeps a model learned, and a role withdrawn, while the dialog was open.
- The suite passed three times running: twice before the last change, which only clears a status-bar text, and once on the final source. One run before those stopped in the window check that 3.0 already had: the report took over four seconds to print, and the check pressed Start run at a moment when it was unavailable. The check now waits for the gauge. The program behaves as in 3.0 here: when saving a run takes more than five seconds, Start run stays unavailable for up to two seconds more, until the gauge has answered again.
- `BenchTrace.exe` 3.1.0.0 was started on this PC with nothing connected, stayed responsive, showed NO GAUGE, closed normally and wrote the three instrument lines to this account's settings.
- The update was run as the lab will run it. The published 3.0 Setup, taken from the repository with its hash matching the 3.0 record, installed 3.0.0. The 3.1 Setup run over it left `BenchTrace.exe` 3.1.0.0, identical to the built program, with the uninstall entry reading 3.1.0. `BenchTrace.exe --uninstall /quiet` then removed the program, the entry and the Start menu shortcut. This ran in the agent's own session with `/quiet /nodesktop`, so the Update button itself was not pressed.

### Independent review

An agent that did not write the change read it against seven rules: nothing is written to a device without a role; the control panel is sent only `x`; a gauge whose identity does not match is asked nothing more; a device that never names itself gets three connections; a recording is not disturbed by another device; a settings file from 3.0 behaves as before; no exception escapes a thread. It found four defects, all fixed in this build.

1. OK in the Instruments dialog put back the list as it stood when the dialog opened. A model learned meanwhile was erased, and a role withdrawn meanwhile came back with three fresh tries. The dialog now applies only the user's own changes.
2. For up to a second and a half after a role changed, the instrument threads still acted on the old roles: `x` could go to a control panel that had just lost the role, and the rest of a gauge query sequence to a device that had just been made the control panel. Every write now goes through `Guarded`, and detection looks again at once.
3. A device that was already sending data was shown as ready without being identified, and Start would have sent it `AOUT0` first. A device that has not named itself is now sent nothing while it is sending.
4. Any answer of two words passed as a model, so a device that answered with a reading was also sent `RS` and `LIST`. A new device's model now has to start with M and a digit, and its serial number has to look like one.

The reviewer also showed that five checks could pass while their claims were false. They were tightened: writes are counted from the moment a role is removed, a serial-number mismatch is tested, the imposter answers instead of staying silent, a device that is already sending is tested, and the confirmation is declined once before it is accepted.

The reviewer then read the fixes and confirmed all four, and that the first, second and fourth rules now hold. Two points from that second reading were changed afterwards and were tested by the suite but not reviewed again: the model rule was tightened from "a letter and a digit" to "M and a digit", and writes got a lock of their own so that a stalled USB write cannot hold up the screen.

### Not yet verified in 3.1

- **3.1 has not been run on the instruments.** They are on the lab computer. After the update there, the M5-50 should reach READY with no question asked, and `Build.ps1 -TestOnly -LiveTest` should pass as it did for 3.0.
- **No second gauge has been connected.** Four things are assumed about another Mark-10 gauge: that it answers `RM` and `RS` with a label followed by the value, as the M5-50 does; that its model starts with M and a digit; that its `LIST` answer has the same fields; and that the serial number in its USB identity is the one on its label. If one of the first three does not hold, BenchTrace says the device did not answer as a gauge and stops using it.
- **A new gauge whose automatic output is already on** is refused with a message. How that output is switched off at the gauge was not looked up.
- **What the stand's control panel does with anything other than `x` is not known here.** The program never sends it anything else, and a new device receives gauge queries only after a person has confirmed that it is a gauge.
- The screen shows force in newtons to two decimal places whatever the gauge's capacity. The first-drop limits are in newtons and were chosen with the M5-50.
- Everything listed as not yet verified for 3.0 below.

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
| Devices.cs | The instrument roles (`Roster`, since 3.1), USB discovery, the gauge and controller threads, start and stop. The threads are inherited from 2.1 |
| Files.cs | Raw recorder, loader, the typed measurement table, export, interrupted-run recovery |
| PlotData.cs | View state and the reduced point set for display |
| Theme.cs | Palette and the drawing helper (`Canvas`) |
| Chart.cs | The plot, shared by the window, the report and the printer |
| Dashboard.cs | Paints the window below the menu bar and publishes the click targets |
| Settings.cs | Remembered settings, the fault log, menu lifetime, the dialogs |
| Report.cs | The one-page report: PDF through the Windows PDF printer, an image when there is none, and printing |
| Workbook.cs | The Excel workbook writer |
| Install.cs | Per-user registration, installing a copy, and removal (the separate Setup program ended with 3.1) |
| Updater.cs | Since 3.2: looking for a newer version, downloading and checking it, swapping it in, and the hand-over |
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
