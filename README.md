# Snap Orbit

**macOS-style screenshots for Windows. Press a key, drag, and the picture is on your Desktop.**

![Pressing Alt, Shift and 4, dragging a box around a window, and the picture landing on the desktop](docs/selection.gif)

Press <kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>4</kbd> and the pointer becomes a crosshair. Drag over what you want and let go. The screen stays live while you choose, no editor opens, and nothing asks where to save.

- **One small program.** Nothing to install, and no network needed.
- **Feels like the Mac.** The crosshair, drag rules, window picker and thumbnail follow measurements taken on macOS 26.
- **One wheel for the rest.** Screens, windows, selections and recordings, a click apart.
- **HDR without the settings.** Colours come out right whether or not HDR is on.
- **Quiet by design.** Frosted glass in light or dark, matching Windows.

## Get started

1. Download [`SnapOrbit.exe`](SnapOrbit.exe) and run it. It waits in the tray.
2. Press <kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>4</kbd> and drag.
3. Press <kbd>Print Screen</kbd> for the wheel, or twice for the whole screen. You can [change every key](#settings).

Requires 64-bit Windows 10 or 11 with .NET Framework 4.x, which both include. Tested on Windows 10 with one monitor.

> [!NOTE]
> The shortcut keys work in every app until you quit Snap Orbit from the tray, so they lose their usual function while it runs.

## Controls

| Keys | What happens |
|---|---|
| <kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>4</kbd> | Crosshair, with the wheel at the bottom of the screen |
| <kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>4</kbd>, then <kbd>Space</kbd> | Pick a window |
| <kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>3</kbd> | The whole screen, one file per monitor |
| <kbd>Print Screen</kbd> | The wheel, under your pointer. Press again for the whole screen. |
| <kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>5</kbd> | The wheel. Press again to close it, or to stop a recording. |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Esc</kbd> | Stop a recording |
| <kbd>Esc</kbd> or right-click | Cancel |

Add <kbd>Ctrl</kbd> to the 3 and 4 shortcuts, or hold it as you let go, to copy without saving a file.

### Selection

As in the clip at the top. While dragging:

- <kbd>Space</kbd> moves the box.
- <kbd>Shift</kbd> holds it to one direction.
- <kbd>Alt</kbd> stretches both sides at once.

### Window

![Pressing Space, pointing at two windows, and clicking one to capture it with its shadow](docs/window.gif)

Press <kbd>Space</kbd> at the crosshair, point at a window and click. It is saved on a transparent background with its shadow, even if something partly covers it. <kbd>Alt</kbd>+click leaves the shadow off.

### Wheel

![Opening the wheel, choosing a selection, moving the wheel aside, resizing the box and capturing it](docs/wheel.gif)

Clockwise from the top: screen, window, selection, settings, record selection, record screen. Click a segment, then **Capture** or <kbd>Enter</kbd>. Scroll or use the arrow keys to turn it.

- A selection segment brings back your last box. Drag its handles, drag inside to move it, or drag outside to draw a new one. <kbd>Delete</kbd> clears it.
- Move the wheel by the grip at its top right. <kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>4</kbd> will open it there next time.

### Recording

![Recording a selection from the wheel and stopping it from the bar at the bottom of the screen](docs/record.gif)

Choose one of the two record segments and press **Record**. Stop from the bar at the bottom of the screen or with the keys above. The red outline and the bar are not in the video.

## After a capture

A thumbnail slides in at the bottom right for five seconds. Click it to open the picture, drag it into another program, flick it right to dismiss it, or right-click for more.

## Settings

![The wheel in its dark and light themes](docs/themes.png)

Pictures are saved to the Desktop and also copied to the clipboard. Right-click the tray icon to change either, along with the thumbnail, window shadows, pointer, theme, recording rate, shortcut keys and starting with Windows. The theme matches Windows unless you choose Light or Dark. Choices are saved in `SnapOrbit.ini` beside the program.

## HDR

There is nothing to set. If a monitor is in HDR, Snap Orbit reads it in linear light and uses your Windows SDR brightness to convert it, so ordinary windows come out in exactly the colours the program drew. Pictures that are really HDR have their highlights eased into range.

## Limits

- Recordings are MP4 without sound.
- Pictures are saved as ordinary PNG, not HDR files.
- Some full-screen games do not let other windows appear over them. The whole-screen shortcut is the one to try there.
- Pressing Alt closes any open menu, which is Windows' doing. To capture a menu, open the wheel with Print Screen and choose the selection segment.
- On some HDR set-ups Windows draws the pointer into the screen picture, so recordings show it even with **Show the pointer** turned off. Screenshots never include it.
- Protected video comes out black.
- A window that is partly covered is asked to draw itself, and a few programs cannot.
- Not built yet: the 5 and 10 second timer, microphone sound, showing clicks, and saving in HDR.

## Build

Run `Build.ps1`. It uses the C# compiler that comes with Windows, so there is nothing to install.

| File | Contents |
|---|---|
| `SnapOrbit.cs` | Tray, shortcuts, saving, and the flow between them |
| `Capture.cs` | Reading the screen, and HDR conversion |
| `Selector.cs` | Crosshair and window picker |
| `Wheel.cs` | The wheel |
| `Thumbnail.cs` | The preview after a capture |
| `Recorder.cs` | Video |
| `Surface.cs` | See-through windows, motion, and input |
| `Settings.cs` | Saved choices and the shortcut window |

`SnapOrbit.exe /test <folder>` runs the self-test and saves pictures of the wheel. `/visible` lets Snap Orbit's own windows appear in captures, and `/stage x,y,width,height` keeps it to one part of the screen. The clips above were recorded that way.
