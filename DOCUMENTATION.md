# WallNote — Documentation

> Write, type and draw straight on your Windows desktop wallpaper — then go back to a normal, light desktop.

---

## 1. What is WallNote?

WallNote is a small Windows desktop app that turns your **wallpaper into a notepad**.

1. You press a button and your current wallpaper opens **full-screen** as a canvas.
2. You type text, add sticky notes, draw, add shapes.
3. You press **Save as wallpaper**. WallNote bakes everything into one picture, sets it as your wallpaper and **closes itself**.

After that **nothing is running**. The notes are simply part of your wallpaper, so the app uses no memory or CPU while you work.

You can also start from a **black page** or a **white page** instead of your wallpaper (a plain notebook that becomes your wallpaper).

Your notes are stored separately from the picture, so they stay **editable** and can **follow you onto a new wallpaper**.

### At a glance

| | |
|---|---|
| Platform | Windows 10/11, 64-bit |
| Built with | C# · .NET 10 · WPF |
| Size | ~54 MB installer (self-contained, no .NET needed) |
| Install | Per-user, no admin rights |
| Runs in background? | **No** (optional Auto mode wakes it for ~1 second every few minutes) |
| Monitors | Designed for one (primary) monitor |

---

## 2. Quick start

1. Run `dist\WallNote-Setup.exe` (close WallNote first if it is open).
2. Open **WallNote** from the Start menu.
3. Click **Edit my current wallpaper**.
4. Add things with the toolbar (see §4).
5. Click **Save as wallpaper** (or press **Ctrl+S**). Done.

To leave without saving press **Esc** (or **Cancel**). WallNote asks before throwing away changes.

---

## 3. The launcher (main window)

Opening WallNote without options shows the launcher:

| Button | What it does |
|---|---|
| **Edit my current wallpaper** / **Continue editing my WallNote** | Opens the full-screen editor. If the wallpaper on screen is your last WallNote one, everything is still editable. If it's a different wallpaper, your saved notes are placed on it. |
| **Black page / White page** | Starts a fresh blank page (no old notes). |
| **Put my notes on this wallpaper** *(only when relevant)* | Instantly draws your saved notes on the current wallpaper — **no editor opens**. |
| **Auto mode** | Notes follow new wallpapers by themselves (see §6). |
| **Shortcuts** | Rebind editor keys and set Windows-wide hotkeys (see §7). |
| **Restore my original wallpaper** *(only when relevant)* | Puts back the wallpaper without your notes (see §8). |

**Esc** closes the launcher.

---

## 4. The editor

The editor is a borderless window exactly the size of your screen, showing your wallpaper (or a black/white page). A floating toolbar sits at the top. **The toolbar is never saved into the wallpaper.**

### 4.1 Tools

| Tool | Key | What it does |
|---|---|---|
| **Pen** | `P` | Freehand drawing (pressure-aware with a stylus). |
| **Marker** | `M` | Wide, see-through highlighter. |
| **Eraser** | `E` | Erases parts of strokes (point eraser). |
| **Select** | `V` | Lasso pen strokes to move/resize/delete them; click text, notes and shapes to move, resize or edit them. |
| **Text** | `T` | Click anywhere and type. |
| **Note** | `N` | Click to drop a sticky note you can type in. |
| **Box / Circle / Line** | `B` / `C` / `L` | Drag to draw a shape. |

The blue highlight on the toolbar glides to the active tool. Hover a button to see its name and shortcut.

### 4.2 The inspector (second bar)

It shows only what the current tool needs:

* **Colours** — 9 colour dots plus a box where you can type **any colour** (`#RRGGBB`, then Enter).
* **Size slider** — thickness of pen/marker/eraser/shapes.
* **Font size** (for text and notes) — **A−**, a number box (type a size, Enter) and **A+**.
* **B (Bold)** — bold text.
* **Text colour** switch (notes only) — *On*: colours change the note's writing. *Off*: colours change the note's paper.

With the Select tool and nothing selected, the inspector hides itself.

### 4.3 Working with items (text, notes, shapes)

* **Select** an item by clicking it (Select tool) — a blue outline and four corner handles appear.
* **Move**: drag it, or use the **arrow keys** (10 px; hold **Shift** for 1 px).
* **Resize**: drag any **corner handle**; **Ctrl + mouse wheel** over the item grows/shrinks it (text also changes font size); **Ctrl + arrows** resize from the keyboard. Text keeps its own height (it grows with the words), so text only changes width.
* **Edit text**: double-click it, or select it and press **Enter**. Press **Esc** to stop typing.
* **Delete**: press **Delete** or **Backspace**, or click the **Delete** button. Emptying a text box also removes it.
* **Colour / bold / size**: change them while the item is selected.

### 4.4 Pen strokes

Strokes can be selected with the Select tool (draw a loop around them). You can then drag them, resize them with the box that appears, or press Delete.

### 4.5 Undo / redo / clear

* **Undo `Ctrl+Z`**, **Redo `Ctrl+Y`**. Every change (stroke, item, move, resize, colour…) is one step.
* **Clear all** removes every note and drawing (can be undone).

### 4.6 Hide the toolbar

**Hide** (or **Tab**) slides the toolbar away so you can see the whole wallpaper; **Show toolbar** brings it back.

### 4.7 Saving

**Save as wallpaper** (or **Ctrl+S**): hides the selection outlines, renders the picture, sets it as your wallpaper, fades out and exits.

---

## 5. How WallNote works (under the hood)

### 5.1 Finding your current wallpaper

Windows stores the wallpaper path in the registry (`HKCU\Control Panel\Desktop\WallPaper`). WallNote reads that file. If it is missing it falls back to `%AppData%\Microsoft\Windows\Themes\TranscodedWallpaper`. A solid-colour desktop becomes a black page.

### 5.2 The editor is a stack of layers

```
Window (screen-sized, topmost, transparent-capable)
└─ Stage  ← everything inside Stage becomes the wallpaper
   ├─ Background colour (black/white pages)
   ├─ Background image (your wallpaper, scaled "Fill")
   ├─ InkCanvas  (pen / marker / eraser strokes)
   └─ Canvas     (text boxes, notes, boxes, circles, lines)
└─ Toolbar / inspector  ← NOT part of Stage, so never saved
```

### 5.3 Rendering the saved picture

On save, `Stage` is drawn into a bitmap at your screen's **real pixel size** (e.g. 1920×1080), independent of Windows display scaling, and written as a PNG. Selection outlines/handles are removed first.

### 5.4 Setting the wallpaper

WallNote sets the style to **Fill** (`WallpaperStyle=10`, `TileWallpaper=0`) and calls the Windows API `SystemParametersInfo(SPI_SETDESKWALLPAPER)` with the new PNG. It alternates between two file names (`wallpaper_0.png` / `wallpaper_1.png`) so Windows always sees a *new* path and refreshes.

### 5.5 Notes are stored separately from the picture

Besides the final PNG, WallNote saves:

* `original.png` — the clean wallpaper without notes (also used for Restore),
* `strokes.isf` — your drawn strokes (Microsoft Ink format),
* `elements.json` — text, notes, shapes (position, size, colour, font size, bold…),
* `meta.json` — bookkeeping (see §10).

This is why you can re-open and keep editing, and why notes can move to another wallpaper.

### 5.6 "Is this my wallpaper?"

WallNote remembers the path of the last PNG it produced (`LastOutput`). If the current wallpaper path equals that file, it is **your WallNote wallpaper** → edit continues exactly where you stopped. Otherwise the wallpaper is "new" → your saved notes are carried onto it.

### 5.7 Undo/redo

After every change WallNote takes a snapshot (strokes + item list). Undo/redo simply restores snapshots; identical snapshots are skipped.

### 5.8 The invisible apply

"Put my notes on this wallpaper" and Auto mode reuse the editor itself in **headless mode**: an invisible, click-through window (never takes focus, not in Alt+Tab) loads the notes, renders the picture, sets the wallpaper and closes in well under a second. Using the same code guarantees the result looks exactly like the editor.

### 5.9 Animations

Windows fade/scale in and out, buttons respond to hover and press, the tool highlight glides, new items pop in, deleted items shrink away, the toolbar slides. Shared helpers live in `UiFx.cs`; shared styles in `App.xaml`.

---

## 6. Notes that follow new wallpapers

Your notes belong to **you**, not to one picture.

| Situation | What happens |
|---|---|
| Wallpaper is still your WallNote one | **Continue editing** — everything editable. |
| Wallpaper changed (new image) and you click **Edit my current wallpaper** | The new picture opens with your saved notes already on it. |
| Wallpaper changed and you click **Put my notes on this wallpaper** | Same, but instant and with no editor. |
| You want a clean start on a new wallpaper | Open it and press **Clear all**, or start a black/white page. |

### Auto mode (launcher → Auto mode)

Two switches:

1. **Keep my notes on new wallpapers** — whenever the wallpaper stops being your WallNote one, the notes are drawn onto the new picture automatically.
2. **WallNote changes my wallpaper** — pick a **folder of pictures** and a time (5 minutes or more). WallNote cycles through the pictures and puts your notes on each.

How it runs: **Windows Task Scheduler** starts `WallNote.exe --auto` every **15 minutes** (every **5** if folder rotation is on). Each run takes about a second and exits; **nothing stays in memory**. The task is named **WallNote Auto**; turning Auto mode off deletes it, and the uninstaller removes it too.

> **Windows Spotlight:** When WallNote sets a picture, Windows should treat it as a normal wallpaper and Spotlight stops changing it. To keep your wallpaper changing automatically, use the **folder** option.

---

## 7. Shortcuts

Open **Shortcuts** in the launcher or **Keys** in the editor. Click a key box, press the combination you want, **Esc** cancels, **✕** removes it. A combination can only belong to one action (assigning it moves it). Settings are saved in `shortcuts.json`.

### 7.1 Editor shortcuts (default)

| Action | Key |
|---|---|
| Pen / Marker / Eraser / Select | `P` / `M` / `E` / `V` |
| Text / Note | `T` / `N` |
| Box / Circle / Line | `B` / `C` / `L` |
| Undo / Redo | `Ctrl+Z` / `Ctrl+Y` |
| Delete selected | `Delete` (also `Backspace`) |
| Save as wallpaper | `Ctrl+S` |
| Bigger / smaller font | `Ctrl++` / `Ctrl+-` |
| Bold | `Ctrl+B` |
| Edit selected text | `Enter` |
| Show / hide toolbar | `Tab` |

Always on (not rebindable): **Esc** (stop typing → cancel), **arrow keys** (move selected), **Shift+arrows** (fine move), **Ctrl+arrows** (resize).
While typing in a text box, single-letter shortcuts are ignored so you can type normally; only Ctrl/Alt combos for Save, Bigger/Smaller font and Bold stay active.

### 7.2 Windows hotkeys (work even when WallNote is closed)

In the same window you can set a **global hotkey** for **Open the editor** (`--edit`) and **Put my notes on the current wallpaper** (`--apply`). They are stored on Start-menu shortcuts (`WallNote - Edit wallpaper.lnk`, `WallNote - Apply notes.lnk`), so **Windows itself starts WallNote** — nothing needs to run in the background.

Rules (Windows): two of **Ctrl / Alt / Shift** plus a letter, number or F-key (for example `Ctrl+Alt+N`).

---

## 8. Restore your original wallpaper

**Restore my original wallpaper** (launcher) sets back the clean picture (`original.png` or `restore.png`) without notes. It also **pauses Auto mode** so the notes don't jump straight back. Auto mode resumes the next time you save or apply notes.

> If your original was **Windows Spotlight**, Restore brings back the same *picture*, but as a normal wallpaper — re-enable Spotlight in Windows Settings → Personalization → Background if you want the daily rotation.

---

## 9. Command-line options

You can pin these as shortcuts (the installer creates Start-menu entries for them):

| Command | Result |
|---|---|
| `WallNote.exe` | Opens the launcher |
| `WallNote.exe --edit` | Opens the editor on your wallpaper |
| `WallNote.exe --black` / `--white` | Opens a blank page |
| `WallNote.exe --apply` | Puts saved notes on the current wallpaper (invisible, shows a message only if there is nothing to do) |
| `WallNote.exe --auto` | Quiet background job used by Task Scheduler (never shows messages) |

Only **one** WallNote can run at a time (extra launches exit silently).

---

## 10. Where things are stored

Everything lives in **`%AppData%\WallNote`** (`C:\Users\<you>\AppData\Roaming\WallNote`):

| File | Purpose |
|---|---|
| `wallpaper_0.png`, `wallpaper_1.png` | The finished wallpapers (two names, alternating) |
| `original.png` | Clean wallpaper behind your notes (used for editing & Restore) |
| `restore.png` | Clean wallpaper kept when you start a blank page |
| `strokes.isf` | Your pen/marker drawing |
| `elements.json` | Text, notes, shapes |
| `meta.json` | Type of project, last output path, counter, restore file, auto-pause flag |
| `shortcuts.json` | Your editor key bindings |
| `auto.json` | Auto-mode settings (folder, minutes, position in the rotation) |

Deleting this folder resets WallNote (your current wallpaper picture stays as it is).

Developer/test environment variables: `WALLNOTE_DATA` (use another data folder) and `WALLNOTE_NO_SET=1` (save pictures but don't change the real wallpaper).

---

## 11. Project layout (for developers)

```
wallNote/
├─ WallNote.csproj        .NET 10 WPF project (single-file, compressed)
├─ app.manifest           per-monitor DPI awareness
├─ build-installer.ps1    publish + build the installer
├─ DOCUMENTATION.md       this file
├─ Assets/app.ico         app icon
├─ installer/WallNote.iss Inno Setup script
├─ dist/WallNote-Setup.exe   (generated) installer
├─ publish/               (generated) single-file app
│
├─ App.xaml / .cs         theme (colours, icons, animated styles); start-up & command-line
├─ UiFx.cs                shared open/close/stagger animations
├─ LauncherWindow.*       main window
├─ EditorWindow.*         full-screen editor (tools, items, undo, save, headless apply)
├─ ShortcutsWindow.*      key + Windows-hotkey settings
├─ AutoWindow.*           Auto mode settings
├─ Shortcuts.cs           key bindings store + Windows hotkey shortcuts (.lnk)
├─ Auto.cs                auto settings, folder rotation, Task Scheduler
├─ Project.cs             notes/project storage, "is this my wallpaper", apply logic
└─ Wallpaper.cs           read/set wallpaper (registry + SystemParametersInfo)
```

### Build & package

Requirements: **.NET 10 SDK** and **Inno Setup 6**.

```powershell
# run from the project folder
dotnet build -c Release                 # debug-style build
.\build-installer.ps1                   # publish + create dist\WallNote-Setup.exe
```

### The installer

* Per-user (no admin), installs to `%LocalAppData%\Programs\WallNote`.
* Start-menu shortcuts: WallNote, Edit wallpaper, Apply notes, Black page, White page. Optional desktop shortcut.
* Appears in **Installed apps**; uninstall removes the program and the **WallNote Auto** scheduled task (your notes in `%AppData%\WallNote` are kept).

---

## 12. Limitations & things to know

* **Desktop icons are not part of the wallpaper.** Notes under your icons will be partly hidden by them — place notes in empty areas.
* **One monitor.** Only the primary screen is edited and set.
* **Notes are placed in screen pixels.** If you change your screen resolution, notes won't automatically rescale.
* **Spotlight / slideshow:** setting a picture turns them off (see §6, §8). Use Auto mode's folder rotation to keep it changing.
* **Notes are one set.** There is a single set of notes that follows your wallpaper; use *Clear all* to start over.
* **Not code-signed.** Windows **Smart App Control** blocks unsigned programs, so on a PC where it is *On*, WallNote (and its installer) won't start. Turn it off in Windows Security → App & browser control, or sign the app with a trusted certificate before sharing it with others.
* **Update the app** by running the new installer (close WallNote first).

---

## 13. Troubleshooting

| Problem | Fix |
|---|---|
| "An Application Control policy has blocked this file" | Smart App Control is On — see §12. |
| Notes don't move to my new wallpaper | Click **Put my notes on this wallpaper**; or Auto mode may be **paused** (you pressed Restore) — save or apply once to resume. |
| Wallpaper looks stretched | Windows must use style **Fill**; WallNote sets this on save. |
| Wallpaper stopped rotating | Spotlight/slideshow is off after WallNote sets a picture — use Auto mode folder rotation, or re-enable Spotlight in Settings. |
| Auto mode doesn't run | Open Task Scheduler → look for **WallNote Auto**; re-save Auto mode. |
| Windows hotkey does nothing | It needs two modifiers + a letter/number/F-key and the Start-menu shortcut must exist; set it again in Shortcuts. |
| Editor won't close | Press **Esc** (or **Alt+F4**). |
| Want a clean slate | Close WallNote and delete `%AppData%\WallNote`. |

---

## 14. Status — what has and hasn't been tested

Tested: opening/saving, pen drawing, text tool, rendering of text/notes/shapes/bold/colours onto a wallpaper (headless apply), notes following a new wallpaper, auto-mode pause logic, the installer build.

**Not yet tested end-to-end:** the scheduled task actually being created and firing, Windows hotkeys, folder rotation, the Shortcuts and Auto windows in use, and the look of the animations in motion. Please report anything that behaves oddly.
