# Design

The visual system of BenchTrace 3.0, written from the built program. Kurt chose this direction on 18 December 2026 from two drawn candidates. The direction was dealt by the Impeccable design tool (seed c3c5534f: candidate 6 of 7, a standards-manual identity, over the drawing-sheet candidate that ranked first). The values below are the ones in `Source and tests/Theme.cs`; change them there and here together.

## Idea

A lab instrument program that reads like a standards manual: DIN lettering, one committed signal palette, and a conventional Windows application shell. It is not a dark dashboard with a glowing accent, and it is not a grey utility with one highlight colour.

The scene decides light or dark: a bench PC under bright lab lighting, read from about a metre away by someone standing at the test stand. So the ground is white, the ink is near black and the live reading is large.

## What the world lends, and what it does not

It lends type, palette, density and one signature move. It does not supply the layout or the controls. The title bar, menu bar, text boxes, dialogs, file pickers and message boxes are standard Windows controls, and every action on the drawn surface is also in the menus.

## Colour

Each colour has one job. Do not borrow a colour for another job.

| Role | Hex | Used for |
| --- | --- | --- |
| Band | `#00538A` | The shell: the band under the menu bar, the selected tab, the report's rule |
| Band, deep | `#003F6B` | Locked fields on the band |
| Review | `#DCE9F4` with deep-blue lettering | State plate when a saved run is on screen and the gauge is not answering |
| On band | `#FFFFFF`, dim `#C4DCEE` | Text on the band. Secondary text is tinted from the blue, never grey |
| Ready | `#008754` | State plate: instruments answering, nothing recording |
| Recording | `#C1121C` | State plate while a run records, and the Stop icon. Nothing else is red |
| Working | `#F7B500` | State plate while starting or saving, and the warning icon on the band |
| No gauge | `#5B6670` | State plate when the gauge is not answering |
| Trace | `#1F5FBF` | The measured line. It steps back to `#9DB9E3` while the moving mean is shown |
| Mean | `#E8590C` | The moving-mean line, drawn over the force line when shown |
| Mark | `#8E2A8B` | Analysis only: numbered result marks and their leaders |
| Ink | `#14181D`, secondary `#58636E`, disabled `#98A2AB` | Text. Text never wears a data colour |
| Surfaces | plot `#FFFFFF`, panel `#EEF2F5`, status bar `#E1E7EC` | Regions are divided by flat fields and hairlines |
| Rules | hairline `#D3DAE0`, strong `#B9C3CC`, grid `#E7EBEF`, axis `#A9B4BE` | One device pixel, solid |
| Notice | ground `#FFF3CC`, ink `#3D2F00` | The message strip under the band |

The state colours are the RAL traffic colours. A state is always a word and an icon as well as a colour. Trace, mean and mark pass the colour-blind separation check on white (`validate_palette.js`, all checks).

## Type

Bahnschrift (DIN 1451, part of Windows 10 and 11) for everything the program draws: regular for labels, SemiBold for values and headings. Segoe UI is the fallback and is what the native controls use.

Sizes in design pixels at 96 to the inch: live force 52, state word 18, run clock 25, band values and buttons 15, body 13, secondary 12, band field labels 11. Numbers are set to the right so their last digits line up. The minus sign is drawn as a bar level with the middle of the figures, because the SemiBold face has none of its own. Only the run clock uses equal-width digit cells, so that it does not shift as it counts. On paper and in the PDF a number is drawn as one piece of text so it can be copied.

## Layout

- Menu bar, native.
- Band, 60 high: state plate 196 wide at the left, Specimen and Operator fields, instrument status, Start or Stop at the right.
- Notice strip, 36 high, only when there is something to say.
- Plot on the left with a 44-high tool row: three plot tabs, the travel source, the span in view, Whole run, Last n min, Hold.
- Side panel, 348 wide: live force set to the right over the column of values, three live rows, results table, the run on screen with its notes, setup summary pinned to the bottom.
- Above the plot, on one line: the axis title at the left, and at the right the ID of the run on screen and the span of it in view.
- Status bar, 26 high: message on the left, data folder on the right.

The smallest window is 1040 by 640 design pixels. No cards, no shadows, no gradients. Corner radius is 3 to 4 on controls and 0 on regions.

## The signature move

The annotated trace. Each result is a numbered purple disc on the curve with a leader to its exact point, and the same number heads its row in the results table and on the report. The plot needs no legend for results, and a reader goes from the mark to its numbers without matching colours.

A filled number in the table means its mark is on the plot now. An outline means the result exists but its mark is outside the view. Grey means there is no such result. The marks are drawn in all three plots, and at the head of the trace while a run is recording.

## Plot rules

One axis. Solid hairline grid, never dashed. The line is 2 wide with round joins. Markers carry a white ring. The axis titles carry the units, and tick labels stay in the secondary ink. A legend appears only when the moving mean is shown. In force against travel an open ring marks where the trace starts, because the trace can double back. With nothing to plot there is no scale: the frame is empty and says what to do next.

## Report

US Letter, portrait. The specimen ID as the title, the blue rule, one plot, the numbered results, run and instrument details in two columns, notes, and a footer line that says what the signs and the first-drop mark mean. It uses the same plot routine and the same colours as the screen.

## Writing

Sentence case. Buttons name their action: Start run, Stop, Save changes, Test setup. State words on the plate are capitals because they are signs: READY, RECORDING, STARTING, SAVING, NO GAUGE, REVIEW. The Specimen field is labelled Next specimen while a finished run is on screen, and the notes box says which run it belongs to. Messages say what happened and what to do next. No exclamation marks.
