# ImageProjector

![License: MIT](https://img.shields.io/badge/license-MIT-blue)
![Windows](https://img.shields.io/badge/platform-Windows-lightgrey)
![.NET 10](https://img.shields.io/badge/.NET-10-lightgrey)
![WPF](https://img.shields.io/badge/UI-WPF-lightgrey)

<img src="images/icon.png" width="128" align="right" alt="Image Projector icon: a fifties slide projector">

**A slide show the old-fashioned way.** Fill a slide tray with photos, put them in order, dim the lights and click through, on a projector if you have one.

## Building the tray

- **Drag** pictures or whole folders onto the window, or use **Add images** (Ctrl+I) and **Add folder** (Ctrl+Shift+I). A folder adds its pictures sorted like Explorer, and its subfolders' too unless you turn that off in the File menu.
- Each slide shows in its card mount, numbered, with the file name, file date and folder.
- **Reorder** by dragging slides (several at once works too), or with Ctrl+↑/↓, Ctrl+Home/End. The Edit menu can also sort by name or file date, or reverse the tray.
- **Del** takes slides out of the tray. The picture files themselves are never touched.
- Write a **note** for any slide in the panel on the right (F2).
- **Open** (Enter or Ctrl+E) opens the picture in the program Windows uses for it; **Show in folder** opens Explorer on it.

### Tray files (.iptl)

**Save** (Ctrl+S) writes the tray to an `.iptl` file: JSON with each slide's path and note. The tray links to the pictures; it doesn't copy them. Each slide's path is also stored relative to the tray file, so a tray saved next to its pictures still opens after the whole folder is moved. Drop a `.iptl` file on the window, pass it on the command line, or use **Open tray** (Ctrl+O) or **Recent trays**.

## Running the show

Press **F5** to start from the first slide, or **Shift+F5** to start from the selected one.

| Key | During the show (in either window) |
| --- | --- |
| → ↓ Space Page Down, left click, wheel down | Next slide |
| ← ↑ Backspace Page Up, right click, wheel up | Previous slide |
| Home, End | First, last slide |
| P | Automatic advance on; then pause and go on |
| N | Notes on the screen on or off |
| B | Blank the screen, like a hand in front of the lens |
| Esc | Stop |
| Double-click a slide in the tray | Jump to it |

Presentation clickers send Page Up and Page Down, so they work as they are.

### On a projector

**Project on** lists your screens. With a second screen (a projector or a TV), choose it there: the show runs full screen on it while the tray stays on your own screen, where you see the next slides and the notes. The keys work in both windows. Plugged in the projector after starting the app? Click ↻ next to the list.

### The projector settings

- **Slide change**: *Cut*; *Fade out and in*; or *Slide changer*, like an old projector: the slide slides out to the left, the lamp shines through the empty gate for a moment, and the next slide slides in from the left and lands with a little jolt. The slider sets how long a change takes.
- **Advance automatically** every 1–60 seconds; **Start over** after the last slide.
- **Sound on slide change**: silent, a built-in synthesized projector clack, or **your own sound file** (WAV, MP3, WMA, M4A…), such as a recording of a real projector. Test it with the ▶ button.
- **Lamp vignette** darkens the edges the way a projector lens does.

Settings are kept in `%LOCALAPPDATA%\ImageProjector`.

## Building from source

```powershell
dotnet build ImageProjector.slnx
dotnet test ImageProjector.Tests
```

The icon is drawn in code: `dotnet run --project tools/IconMaker -- .` regenerates `ImageProjector.Wpf/app.ico` and the PNGs.

## License

MIT, see [LICENSE](LICENSE).
