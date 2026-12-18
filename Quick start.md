# BenchTrace 3.0

BenchTrace records force from the Mark-10 M5-50 and crosshead travel from the stand's control panel on one clock. It reads both instruments. It never moves the stand, zeroes an instrument or clears the gauge's peaks.

## Run a test

- Connect both USB cables and switch both instruments on. Leave the M5-50 on its measurement screen in real-time mode with signed output.
- Wait for READY on the left of the blue band. The band also shows the COM port of each instrument. NO GAUGE means the gauge is not answering: select Help, Connection details.
- Type the specimen ID and your name in the band. The ID becomes the name of the run's folder. An ID that ends in a number moves on by one after each saved run, and the field is then labelled Next specimen.
- Select Start run, or press F5. The plate turns red and shows the run clock. The ID and operator are locked for the run. Notes can be typed at any time.
- Drive the stand from its own control panel as usual.
- Select Stop, or press F5 again. The plate shows SAVING while the files are written, then READY.

A missing control panel does not stop a run. Force is recorded and the travel columns stay blank.

## Read the screen

- The large number is the gauge's reading now. Compression is positive and tension is negative.
- Results lists peak compression, peak tension and the first drop candidate. Each row has a numbered mark at that point on the trace. A number shown as an outline means its mark is outside the part of the run in view.
- The line above the plot names the run on screen and the span of it in view.
- The first drop is a candidate for review. It is where the moving mean fell by the limits in Test setup and the load then rose again. It is not a finding of failure, and its starting limits have not been checked against any material. View, Show the moving mean draws that mean over the force line.
- Force vs travel, Force vs time and Travel vs time change the plot (F2, F3, F4).
- Whole run shows everything. Type a number of minutes after Last to follow only the end of a long run: 0.5 is 30 seconds.
- Hold freezes the view while recording continues (Space). Scroll to zoom in time, and drag to move along the run.
- Point at the trace to read force, travel and time at that reading.

## What is saved

Each run has its own folder in the data folder, named for the specimen and the start time. The status bar shows the data folder: select it to open it.

- Raw force.csv and Raw travel.csv are written during the run. They are never changed afterwards.
- Measurements.csv is the table for Excel. Choose its columns in Test, Data columns.
- Results.csv holds the two peaks and the first drop.
- The workbook (.xlsx) holds a summary, charts and the full table.
- The report (.pdf) is one page: the plot, the results, the run details and your notes.
- Analysis.txt, Run settings.csv, Test info.txt and Instruments.txt record how the run was made.

Tools, Files written when a run stops turns the table, the workbook and the report on or off. The raw logs and the results are always written.

## After a run

- Notes typed after the run belong to the run on screen, as the label over the box says. Select Save changes to write them into its files. Starting the next run saves them first.
- Test setup changes the travel calculation and the first-drop rule. With a run on screen it shows that run's own settings, and OK works the run out again. A tick box says whether the same values are used for the next runs: it starts ticked for the run just recorded and clear for a run opened from a file. Select Save changes to write the result into the run, or File, Export a copy to write a second folder and leave the first as it was.
- If a file of the run is open in Excel or a PDF viewer while it is saved, that file is left as it was and a message names it. Close it and select Save changes again.
- File, Open run shows an earlier run: choose its Raw force.csv.
- File, Print report sends the page to a printer.

## Travel

- Position is the control panel's own reading in millimetres. Displacement is the change in position since the run started. The panel's zero is not touched.
- Each force reading gets a travel value interpolated between the two nearest panel readings. Where the panel readings are more than 200 ms apart the travel is left blank.
- Travel includes the deflection of the fixture and the machine.
- If the control panel is not connected, enter the crosshead speed in Test setup. BenchTrace then works out travel as speed multiplied by time. That assumes constant motion from the start time you give.

## If something goes wrong

- If the program closes during a run, the raw logs are safe to within half a second. The next time it opens, BenchTrace offers to rebuild the tables from them, with the settings the run was started with. Check the gauge afterwards: its output may still be switched on.
- If a fault closes the window during a run, the recording carries on and the window opens again with a message.
- Faults are written to a log. Select Help, Show the fault log.
- Gauge battery at minimum means the gauge reported its lowest battery level (B3) when the run started.
- Only one program can use a COM port. Close MESUR gauge or any other recorder before starting BenchTrace.

## Keys

- F5 starts and stops a run. F6 opens Test setup. F1 opens this page.
- F2, F3 and F4 choose the plot. Space holds the view. Home shows the whole run.
- Ctrl+O opens a run. Ctrl+E exports a copy. Ctrl+P prints the report.
