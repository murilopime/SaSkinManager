<p align="center"><img src="docs/icon.png" width="96" alt="icon"></p>

# SA Skin Manager

**English** · [Português](README.pt-BR.md)

Launcher and manager for swapping character skins in **GTA San Andreas (PC, classic version)**.
It lists every character in the game, lets you pick "replace this character with this skin" and installs it for you,
with one-click undo. The program is available in English and Portuguese.

## How it works

- **First run:** the program looks for the game folder (Steam, Rockstar, common paths). You confirm it or pick the folder.
  With *"Load every NPC model now"* checked, it reads `data/peds.ide`, `models/gta3.img` and `models/cutscene.img`
  and builds the full character list with thumbnails. After that everything is cached.
- **Characters only:** characters are recognized by their skeleton (32 bones or more). Animated cutscene objects and
  cars are left out.
- **Skin library:** import `.dff` + `.txd` files, a folder or a `.zip` (or drop them on the list).
  You can search, sort (newest, name, most used), rename (`F2`, double-click or right-click) and see how many characters
  use each skin. The **⋯** menu exports the whole library to a backup `.zip`, restores it later, or clears the library (after
  confirmation, undoing swaps and removing added skins first, and deleting saved profiles).
- **3D preview:** the original character and the new skin are shown side by side as 3D models, rotating together.
  Drag to rotate, use the mouse wheel to zoom, double-click to reset. The character grid uses 3D thumbnails and the
  characters on screen keep rotating (or only the one under the mouse, in Settings).
- **Swap:** select the character on the left, the skin on the right and click *Swap to this skin*.
  Use `Ctrl`/`Shift` to select several characters and apply the same skin to all of them.
- **Cutscenes and variants:** when you swap a story character (e.g. Big Smoke), its cutscene version (`cssmoke`) and
  mission variants (`smokev`…) are swapped too. You can uncheck the ones you don't want.
- **Install modes:**
  - **Mod Loader** (recommended, used automatically when `modloader.asi` exists): writes to
    `modloader\SaSkinManager\<model>\`. The original `.img` files are not changed.
  - **Direct IMG:** replaces the entries inside the `.img`. Before the first change it makes a full backup
    (`gta3.img.skinmanager.bak`) and keeps the original of every replaced file for *Undo*.
- **Installed drawer:** at the bottom, with the active swaps (grouped by character, with *Undo all* and *Restore all*),
  the added skins and the conflicts. You can open, close and resize it.
- **Swap profiles:** save the active swaps under a name and switch between sets. A profile can be exported to a `.zip`
  with its skins and imported on another PC.
- **Conflict warning:** shown when another mod in the `modloader` folder changes the same character.
- **Layout:** in *Layout* mode drag one panel onto another to reorder them; drag the space between panels to resize.
  *Enlarge preview* opens both models in a large window.
- **Filters:** *All*, *Swapped*, *Not swapped* and *★ Favorites* (mark them with the star).
- **Shortcuts:** `Ctrl+F` search, `Enter` swap, `Ctrl+Z` undo the last swap.
- **Settings:** language (English / Português), accent color (orange, green, yellow, purple, blue, pink),
  default install mode, grid or list, thumbnail size, show cutscene versions in the list, 3D preview and rotation,
  change the game folder and clear the cache.

### Adding skins without replacing (Skin Selector)

*Add to game* copies a library skin under a new name (up to 7 characters, never one the game already uses), so no
character is replaced. You need [Mod Loader](https://github.com/thelink2012/modloader), CLEO and a **Skin Selector**
that lists the add-on skins from a `skin.img` folder in the game directory (tested with Ryosuke's Skin Selector v2.1).
The files go to `skin.img\` (the selector's list) and `modloader\SaSkinManager\_added\` (loaded by Mod Loader).
Restart the game and pick the skin under *Add-on Actors*. Pedestrians on the street do not use added skins.

### CJ

CJ is not a regular character: his body is built from clothing parts in `models/player.img`.
Import "CJ replacement" packs with the **+ CJ pack** button: the files keep their original names and go to
`modloader\SaSkinManager\cj\player.img\` or into `player.img`.
To play as a regular NPC instead of CJ, use a mod such as Skin Selector (CLEO).

## Install

Download `SaSkinManager.exe` from the [Releases](../../releases) page and run it. No .NET install needed.

> Recommended: use a **copy** of the game folder for your first test.

## Requirements

- Windows 10/11
- Classic GTA San Andreas for PC (1.0, Steam or "downgraded"). The *Definitive Edition* uses another format and is not supported.
- Optional: [Mod Loader](https://github.com/thelink2012/modloader)

Program data lives in `%AppData%\SaSkinManager` (settings, library, cache, per-entry backups).

## 🎨 Icon wanted!

The current icon (the cheetah) is only a **placeholder**. If you'd like to make the official SA Skin Manager icon,
open an [Issue](../../issues) with your suggestion (square PNG, ideally 256×256 or larger).
Suggestions are very welcome!

## Build

```bash
dotnet build
dotnet test
dotnet publish src/SaSkinManager.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

## Layout

- `src/SaSkinManager.Core`: file formats (IMG VER2, IDE, TXD/DXT, DFF geometry), character catalog, library and swap logic. No WPF, testable.
- `src/SaSkinManager.App`: WPF user interface (.NET 8), 3D preview with WPF's built-in 3D (no extra dependencies).
- `tests/SaSkinManager.Core.Tests`: xUnit tests with synthetic IMG/TXD files.

## Roadmap

- ~~v2: 3D model preview, original vs. new side by side, grid of rotating models~~ (done in v0.4.0);
  ~~swap profiles~~ (done in v0.6.0).
- v3: vehicle swaps (cars, bikes, boats, planes, helicopters…) via `data/vehicles.ide`.

## License

[GPL-3.0](LICENSE). No game files (Rockstar Games) are distributed with this project.

## Disclaimer

SA Skin Manager is an unofficial, fan-made modding tool. It is not affiliated with, endorsed by, or sponsored by
Rockstar Games or Take-Two Interactive. *Grand Theft Auto* and *Grand Theft Auto: San Andreas* are trademarks of
Take-Two Interactive Software, Inc. You need your own legal copy of the game; the program only reads and changes
files of the copy installed on your computer.
