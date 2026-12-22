# Product

<!-- impeccable:product-schema 1 -->

## Platform

windows-desktop

A native Windows application (Windows Forms on .NET Framework 4.8). It is not a web page and not a mobile app.

## Stack

C# Windows Forms, compiled with the .NET Framework compiler that ships with Windows (C# 5, no packages, no SDK). The interface is drawn with GDI+ plus native Windows controls. The build has to keep working on a PC with nothing extra installed.

## Users

Engineers and technicians who run force tests on a Mark-10 test stand in the lab. Engineers set up tests and review results. Technicians run tests by procedure. Kurt confirmed on 18 December 2026 that both groups will use it, so the run screen stays simple and the setup and analysis sit one step away.

## Product Purpose

BenchTrace records force from a Mark-10 force gauge and crosshead travel from the stand's digital control panel against one clock. It shows force against travel or time while the test runs, reports peak compression, peak tension and a first-drop candidate, and saves every run in files the team can open in Excel. Success is a run that is saved completely, named for its specimen, and readable by someone who was not at the bench.

A coworker's four requirements started it:

1. Time and force data out to an Excel table or another tabulated format.
2. Peak compressive and peak tensile force recorded.
3. The initial failure point identified where the force drops and then climbs to a later peak, using a moving average or a 5 to 10 point trend.
4. Distance calculated from an entered crosshead speed and written beside the time and force data.

## Positioning

BenchTrace reads both instruments at once and never commands the stand. It sends no motion, zero or peak-clear commands. The gauge's output rate is changed for the run and restored afterwards.

## Operating Context

A lab bench PC running Windows 11 Pro, with the gauge and the control panel each on a USB cable. The operator stands at the test stand, drives the crosshead from the control panel, and glances at the screen from about a metre away. Runs last seconds to minutes. Results go into Excel and into test reports.

## Capabilities and Constraints

- Mark-10 gauges and the stand's control panel are found by the serial number in their USB identity and used only in the role a person gave them. A new installation knows gauge M5-50 serial 3927403 and control panel 4194239. Both at 115200 baud. Series 5 gauges name themselves and stream. Series 4 gauges are read one request at a time and named by the user.
- Force at about 256 readings per second. Travel polled about 40 times per second and interpolated to each force reading.
- Compression is positive, tension negative.
- Raw logs are written during the run. Tables are written when the run stops.
- The first-drop marker is a candidate for review, not a finding of failure. Its starting rule values have not been validated for any material.
- Kurt asked on 18 December 2026 for specimen ID, operator and notes with each run, an Excel workbook, and a one-page test report. He did not ask for other gauges or stands.

## Brand Commitments

- The name BenchTrace, chosen by Kurt on 18 December 2026.
- The waveform icon in `Source and tests/Wave.ico`.
- Kurt on the 2.1 interface, 18 December 2026: "looks like one-shot AI generated software - basic, not professional looking", with screen layout and readability named as the other problem. He asked for "a professional looking standalone application".

## Evidence on Hand

- Real recordings in `Recordings/` and `Example export/`, including the run of 18 December that a crash interrupted.
- Hardware check records in `Source and tests/Verification/`.
- No customer logo or company colours have been supplied for this app. Do not invent any.

## Product Principles

1. The recording comes first. No fault in the interface may cost a run.
2. Read-only toward the stand.
3. Every number on the screen is in the saved files.
4. Simple to run, with setup and analysis one step away.
