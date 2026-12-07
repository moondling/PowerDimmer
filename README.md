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

* **Dims everything except the focused window**, across all monitors
* **Keeps the focused app's other windows bright** (dialogs, tool palettes, a render window)
* **Pin windows** so they stay undimmed alongside the focused one
* **Window shades**: darken one glaring window, or just an area of it, that has no dark mode; the shade follows the window
* **Steps aside while you drag** files, text or links, so you can see where you're dropping
* **Quick on/off** with a hotkey or a left click on the tray icon
* Adjustable brightness, optional taskbar dimming, and start-on-launch, all from the tray menu

### Shortcuts

| Shortcut | Action |
| --- | --- |
| `Ctrl + Win + Z` | Turn dimming on/off (also `Ctrl + Win + Alt + D`, or left-click the tray icon) |
| `Win + Shift + D` | Pin/unpin the focused window so it stays undimmed |
| `Win + Alt + S` | Shade/unshade the focused window |
| `Win + Alt + A` | Shade an area of the focused window (drag to select) |

### What this fork adds

* Updated to .NET 10, with a tray menu that follows the system light/dark theme
* The focused app's other windows stay undimmed
* The taskbar no longer gets stuck dimmed after Alt-Tab
* Undim while dragging, the `Ctrl + Win + Z` toggle and tray click-to-toggle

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