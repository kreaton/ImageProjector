# ImageProjector

[![Release](https://img.shields.io/github/v/release/kreaton/ImageProjector)](https://github.com/kreaton/ImageProjector/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Windows](https://img.shields.io/badge/platform-Windows-lightgrey)
![.NET 10](https://img.shields.io/badge/.NET-10-lightgrey)
![WPF](https://img.shields.io/badge/UI-WPF-lightgrey)
[![GitHub stars](https://img.shields.io/github/stars/kreaton/ImageProjector?style=flat&logo=github&color=yellow)](https://github.com/kreaton/ImageProjector/stargazers)

⭐ If ImageProjector earns a place on your machine, [star it on GitHub](https://github.com/kreaton/ImageProjector) — it's free, made by one developer, and stars are how other people find it. I'd also be grateful if you <a href="https://www.buymeacoffee.com/phejndorf"><img src="https://img.shields.io/badge/buy%20me%20a%20coffee-FFDD00?style=flat&logo=buymeacoffee&logoColor=black" alt="buy me a coffee ☕" align="top"></a> to show your appreciation.

⬇️ **[Download the installer](https://github.com/kreaton/ImageProjector/releases/latest/download/ImageProjector-win-Setup.exe)** · [How to install](#install)

<img src="images/icon.png" alt="ImageProjector icon: a fifties slide projector" width="128" align="right">

**A slide show the old-fashioned way.**

Fill a slide tray with photos, put them in order, dim the lights and click through, on your TV or a projector if you have one, while the tray stays on your own screen.

![ImageProjector: a slide tray with numbered slide mounts, notes and a photo's location, next to the selected slide's note and the projector settings: slide change, sound, notes, date on the photo, running time, Retro mode and white light](images/screenshot.png)

## Install

**[Download the installer](https://github.com/kreaton/ImageProjector/releases/latest/download/ImageProjector-win-Setup.exe)** and run it. If your PC doesn't have the .NET 10 Desktop Runtime yet, the installer adds it.

The installer isn't code-signed and not many people have downloaded it yet, so expect warnings along the way.

The [illustrated install guide](https://kreaton.github.io/WindowsApps/#install) shows each step, and also covers [other blockers](https://kreaton.github.io/WindowsApps/#blocked) such as Smart App Control, antivirus and work PCs.

**You only need to install it once: the app updates itself.** It checks for a newer version each time it starts, downloads it in the background and installs it when you close the app.

## Using it

Drag photos or whole folders onto the window, or use **Add images** and **Add folder**. A folder adds its pictures sorted like File Explorer, then those in its subfolders; untick **Include subfolders** in the File menu to leave them out. JPEG, PNG, GIF, BMP, TIFF and WebP show as pictures, and so do HEIC and AVIF when Windows has their extensions installed. Photos are turned the right way up from their EXIF.

Each slide sits in a card mount with its number written on it, the file name, file date and folder, where the photo was taken if it knows, and the first line of its note. Drag slides to put them in order, several at once if you like. Select a slide to see it larger on the right, with its note. Right-click a slide for everything you can do with it.

Press **F5** to start the show from the first slide, or **Shift+F5** from the selected one.

| Key | Action |
| --- | --- |
| Ctrl+I, Ctrl+Shift+I | Add images, add a folder |
| Ctrl+↑, Ctrl+↓ | Move the selected slides up, down |
| Ctrl+Home, Ctrl+End | Move them to the start, end |
| Delete | Remove from the tray (the files stay where they are) |
| Ctrl+Delete | Delete the picture file: to the Recycle Bin, and out of the tray |
| F2 | Edit the note |
| Enter, Ctrl+E | Open in the default program |
| L | Show where the photo was taken on a map |
| Ctrl+N, Ctrl+O | New tray, open a tray |
| Ctrl+S, Ctrl+Shift+S | Save the tray, save it as |
| F5, Shift+F5 | Start the show from the first, the selected slide |
| F1 | Every key, on one card |

During the show, in either window:

| Key | Action |
| --- | --- |
| → ↓ Space Page Down, click, wheel down | Next slide |
| ← ↑ Backspace Page Up, right-click, wheel up | Previous slide |
| Home, End | First, last slide |
| L | The map over the slide, on and off |
| P | Advance automatically; then pause and go on |
| N | Notes on the screen, on and off |
| D | The file date on the photo, on and off |
| T | How long the show has run, on and off |
| B | Blank the screen, like a hand in front of the lens |
| Esc | Stop |
| Double-click a slide in the tray | Jump to it |

Presentation clickers send Page Up and Page Down, so they work as they are.

## Trays

**Save** writes the tray to an `.iptl` file (Image Projector Tray List). The tray only links to the pictures, it never copies or changes them, so it stays small. Notes are saved with it, and so are the show settings: transition, timing, sound, and what's shown on the screen. Opening the tray sets them again, so a show looks and sounds the same every time. Changing a setting marks the tray as changed. The app also remembers the last settings between runs, for new trays.

Each slide's path is stored both in full and relative to the tray file. A tray saved in the same folder as its pictures, or next to it, still opens after the whole lot is moved to another drive or PC. A picture that can't be found is kept in the tray, marked in red, so you can see what's missing.

Open a tray with **Open tray**, **Recent trays**, by dropping the `.iptl` file on the window, or by passing it on the command line.

## On a TV or projector

**Project on** lists your screens. With a second screen, such as a TV or a projector, choose it there: the show runs full screen on it, while the tray stays on your own screen, where you see the slide that's showing, what comes next and your notes. The keys work in both windows. If you connected the screen after starting the app, click ↻ next to the list.

With only one screen, the show covers the window. Press **N** to see the notes on the screen itself.

**Show the file date on the photo** (D) prints the picture's date and time in its lower right corner, in the orange-yellow of an old camera's date back. **Show how long the show has run** (T) puts a clock in the top right corner of the screen, counting from when the show started.

## The slide change

- **Cut**: straight to the next slide.
- **Fade out and in**: through black.
- **Slide changer**: like an old projector. The slide slides out to the left, the lamp shines through the empty gate for a moment, and the next slide slides in from the left and lands with a little jolt.

The slider sets how long a change takes. **Retro mode** makes it look thrown by an old projector: the slide gets rounded corners and softly blurred edges, and the lens darkens toward the edges of the screen. **White light around the slide** shows the lamp's light where the slide doesn't cover the screen, instead of black. The two go well together, but each works on its own.

**Advance automatically** changes slides every 1 to 60 seconds; **P** pauses and goes on. **Start over after the last slide** loops the show.

## The sound

Choose what plays at each slide change:

- **Silent**
- **Built-in projector clack**: a latch, the changer arm, and the slide landing in the gate, synthesized by the app.
- **My own sound file**: a WAV, MP3, WMA or M4A of your choice, such as a recording of a real projector.

**Test** plays it, at the volume set with the slider.

## The map

A photo with a GPS position in its EXIF, as most phone photos have, shows where it was taken in the tray. **L** (for location), or the **Map** button, opens OpenStreetMap in a small window that follows the selection until you close it. Zoom and drag it to frame the place, then **Save image…** (Ctrl+S) keeps the map as a PNG, marker and credits included. During the show, **L** lays the map over the slide on the screen and moves with it from slide to slide, until you press **L** again.

A map can take a while to load. Until it has, it says so, and **L** cancels it; after 30 seconds without a map it offers to open the place in your browser instead.

Map tiles come from openstreetmap.org, so which part of the map you're looking at goes there, but only while a map is open. The update check contacts GitHub when the app starts, and when you choose **Check for updates**. Nothing else leaves the PC. The map needs the WebView2 runtime that comes with Windows 11; without it, or offline, it offers to open the place in your browser. The map page itself is drawn by [Leaflet](https://leafletjs.com) 1.9.4, in `ImageProjector.Wpf\Map`.

## Good to know

- **Removing a slide never touches the picture.** The tray only holds links. To get rid of a picture for good, **Ctrl+Del** (Edit › Delete picture file…) asks first, then moves the file to the Recycle Bin and takes it out of the tray.
- **Edit › Remove missing pictures** looks through the tray again and takes out the slides whose picture has been deleted, moved or renamed since.
- **Changes are saved when you say so.** A • after the tray's name means it has unsaved changes, and the app asks before closing or opening another tray.
- **Large photos are fine.** Each slide is decoded at the size of the screen it's shown on, and the next and previous ones load ahead, so changing slides doesn't wait on the disk.
- **The cursor hides** on the screen after two seconds without moving the mouse.
- Settings, and the built-in sound, live in `%LOCALAPPDATA%\ImageProjector`.

## Credits

Made by Per Hejndorf, with Claude (Anthropic). The same credits are on the About card, behind the ⓘ button at the top right.

- [MetadataExtractor](https://github.com/drewnoakes/metadata-extractor-dotnet) by Drew Noakes (Apache-2.0), for photo locations
- [Leaflet](https://leafletjs.com) by Volodymyr Agafonkin (BSD-2-Clause), for the map page
- Map data © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors
- WebView2 by Microsoft, for the map
- Segoe Fluent Icons by Microsoft
- [Velopack](https://velopack.io), for installs and updates

© 2026 Per Hejndorf

---

## For developers

| Project | Description |
| --- | --- |
| `ImageProjector.Core` | The tray and its `.iptl` format, finding images, ordering, and reading GPS from EXIF, with no UI |
| `ImageProjector.Wpf` | The app, built with WPF's Fluent theme in dark, styled like the other apps with a warm lamp-light accent |
| `ImageProjector.Tests` | xUnit tests of the core |
| `tools/IconMaker` | Draws the projector icon in code: `dotnet run --project tools/IconMaker -- .` writes `app.ico` and the PNGs |

### Build and run

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project ImageProjector.Wpf
```

```bash
dotnet test ImageProjector.Tests
```

### Releases

Every push to `main` runs the tests, builds the app on GitHub Actions and publishes a new release, one patch version higher than the last (`.github/workflows/release.yml`). To push without releasing, add `[skip ci]` to the commit message. You can also start a release by hand from the repository's Actions tab, or run `ImageProjector.Wpf\BuildRelease.ps1` locally. Add `-LocalOnly` to build without uploading.

The repository must stay public, because the update check reads its releases without logging in.

## Changelog

See [CHANGELOG.md](https://github.com/kreaton/ImageProjector/blob/changelog/CHANGELOG.md) for what changed in each release. It is rebuilt from the commit history after every release (`.github/workflows/changelog.yml`).

## License & Authorship

This project is distributed under the terms of the [MIT License](LICENSE).

**AI authorship note:** Most of the source code in this repository was generated with AI coding agents (Claude Code), under my direction and review. Purely AI-generated material may not be eligible for copyright protection in some jurisdictions. To the extent any part of this project is protected by copyright, it is licensed under the MIT License, and the license's warranty and liability disclaimers apply to the project as a whole.

<!-- notices:start -->
### Independent development

ImageProjector is an independent, personal project developed by Per Hejndorf. It is not affiliated with, endorsed by or sponsored by Microsoft or any other rights holder (including OpenStreetMap Foundation). Product names and logos are trademarks of their respective owners and are used only to identify the services and tools the project works with.

### Third-party notices and asset provenance

[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) lists every third-party library, font and online service the project uses, with version, licence, source and whether it was modified. It also records where the icons, images, audio and video came from and how they are licensed.
<!-- notices:end -->
