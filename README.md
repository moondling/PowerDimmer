# PowerDimmer

[![Main workflow](https://github.com/shayne/PowerDimmer/actions/workflows/workflow.yml/badge.svg)](https://github.com/shayne/PowerDimmer/releases/tag/main)

A simple distraction dimmer for Windows

| [<img src="https://user-images.githubusercontent.com/79330/147771591-853256ae-f4f1-42d3-8c68-ea467febeb58.png" width="800" />](https://user-images.githubusercontent.com/79330/147771591-853256ae-f4f1-42d3-8c68-ea467febeb58.png) |
| :--: |
| *Dim everything but focused window* |

| [<img src="https://user-images.githubusercontent.com/79330/147770555-5efe9efc-88e1-438e-a559-47b5f495976b.png" width="800" />](https://user-images.githubusercontent.com/79330/147770555-5efe9efc-88e1-438e-a559-47b5f495976b.png) |
| :--: |
| *Multiple focused windows via dimming toggle hotkey* |

## Features

Initial Release

* Dims all but currently focused window
* Toggle dimming for a specific window via `Win + Shift + D`
* Adjust brightness level from the system tray context menu

New features
* Toggle shade for a specific window via `Win + Alt + S`, usefull for that one bright screen without darkmode
* Shade an area of a window via `Win + Alt + A` then select the area to shade. The shade will move with the window
* Dimming steps aside while you drag files, text or links, so you can see the window you're dropping on (tray option "Undim while dragging")
* Turn dimming on or off with `Ctrl + Win + Z` (or `Ctrl + Win + Alt + D`), or a left click on the tray icon

## Requirements

* Windows 10 (build 19041 or newer) or Windows 11
* [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download) to run a release build

## Building

Install the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download) and then `dotnet run`.

`dotnet publish` produces a single `PowerDimmer.exe` of about 1.3 MB, which uses the
shared .NET runtime rather than bundling it.

## Settings

Settings live in `%APPDATA%\PowerDimmer\settings.json` and are written as you change
them from the tray menu. A `settings.json` left beside the executable by an older
build is still read once, so upgrading keeps your brightness and options.

## Context

I threw this project together after finding my own need PowerDimmer. I initially tried LeDimmer. It works well enough, but it's abandoned, closed source and very out of date.

A fan of PowerToys I checked for an open issue and found [microsoft/PowerToys#13035](https://github.com/microsoft/PowerToys/issues/13035). I decided to write this to try and gain support and get this module added to PowerToys.