<p align="center"><img src="src/Icon.png" width="76" alt=""></p>
<h1 align="center">DeskRestore</h1>
<p align="center">Save a window layout and bring it back when you switch tasks.</p>
<p align="center"><b>Windows x64</b> &nbsp; · &nbsp; C# / WPF &nbsp; · &nbsp; English &amp; العربية &nbsp; · &nbsp; Offline</p>

[Download for Windows](https://github.com/abdu123111/DeskRestore/releases/latest) · [الدليل بالعربي](README.ar.md)

Keep one layout for coding, another for research, and a third for writing. Pick the windows you want, preview their positions, and restore the group together. The illustration below uses a sample layout.

![DeskRestore showing a code editor beside a browser and terminal](docs/english.png)

## Save your first layout

1. Run `DeskRestore.exe` directly or use `DeskRestore-Setup.exe` to install for the current Windows account.
2. Arrange your windows. Click **Refresh** on the current desktop, or **New layout** when viewing a saved group.
3. Uncheck any windows you want to leave out. Click **Save layout** and give it a name.
4. Move a window, choose the saved layout, then click **Restore layout**. **Undo** returns the previously open, matched windows to their earlier positions while the app is running.

Hover over a window row to bring its outline to the front of the preview. Minimized windows appear in the list and can be previewed on hover. Unchecking a row during restore skips it for this operation. Extra windows stay open.

DeskRestore 1.1 starts with your Windows app theme. Change **Dark mode** in Settings to choose a different one. [See the light theme](docs/light.png).

## Work with a busy desktop

- Press **Ctrl + F** to filter by application name or window title. The header checkbox affects visible rows. Hidden rows retain their selections. The count above the table always includes all selected windows.
- Click an app icon in the monitor preview to locate its row. This clears the filter. Small numbers in the preview correspond to the display column when more than one monitor is present.
- Icons come from locally installed applications when available. The preview uses the built-in Windows background if available, with a solid fallback. No personal wallpaper or live window contents are read.

## What comes back

- The app records window size, position, display work area and normal, maximized or minimized state. If a display is missing, DeskRestore scales and fits the saved layout to the primary work area.
- Existing windows are matched by executable, window identity, title and class. Several windows of the same program can swap positions after a restart if their titles change.
- **Reopen missing apps** is off by default. It can start a supported program once from a recognized local installation. See the [supported paths](src/Core/LaunchPolicy.cs). No saved arguments or arbitrary scripts are launched. Undo leaves newly opened apps running.
- Documents, browser tabs, text, virtual desktops, stacking order and Windows snap groups are outside the snapshot. Any content an application reopens itself is controlled by that application.
- Hidden, untitled, tool, system and inaccessible windows are skipped. Some programs restrict movement or enforce minimum sizes. A restore report lists missing or unverified placements.

## Shortcuts

| Keys | Action |
| --- | --- |
| Ctrl + N | Capture a new layout |
| Ctrl + F | Filter the window list |
| F5 | Refresh the current capture |
| Ctrl + S | Save the current capture |
| F2 | Rename the selected saved layout |
| Ctrl + , | Open or close settings |
| Esc | Cancel a dialog or leave settings |

## Local storage

Window titles can contain filenames and other private information. Layouts are stored under `%LOCALAPPDATA%\DeskRestore\Layouts` using Windows user-scope data protection. The vector preview comes from window geometry. No screen images are captured or uploaded. Preferences are stored in `%LOCALAPPDATA%\DeskRestore\settings.ini`.

Sign-in launch and closing to the tray are optional. Exit from the tray before updating. Uninstall in Windows Settings. Saved layouts and preferences are kept. If using the standalone file, disable sign-in launch before moving or deleting it.

## Build and test

Double-click `build.cmd` to run the core tests and build both executables in `dist`. This option works without PowerShell scripts.

Use x64 Windows with .NET Framework 4.8 or later. From the repository root, run these PowerShell commands.

```powershell
.\test.ps1
.\build.ps1
.\dist\DeskRestore.exe
```

No package downloads are needed. In an interactive desktop session, run `.\obj\EngineTests.exe --integration` after the unit tests to exercise capture and placement on a disposable window. This test only moves the fixture and checks its state transitions. Physical display changes and launching third-party apps require separate testing.

The [Windows workflow](.github/workflows/build.yml) runs the core tests and uploads the standalone app and per-user installer as a build artifact. Both executables are unsigned.
