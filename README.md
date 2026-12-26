# RA2 Launcher

A small Windows launcher for **Command & Conquer: Red Alert 2 – Yuri's Revenge** mods. Each mod gets its own folder, so mods don't conflict and your original game is never modified.

## What it does

- Lists your mods, with one **Play** button.
- **Add mod from zip / folder**
  - A complete game (a mod with its own client) is used as it is.
  - Loose mod files are combined with a fresh copy of your clean game.
- **Clean copy** makes a fresh game folder for mods that come with an installer.
- **Edit** changes which program starts a mod, and its options.
- **Remove from list** never deletes a mod's files.

It doesn't download mods and contains no game or mod files.

## Requirements

- Windows 10 or 11
- Your own copy of Red Alert 2 with Yuri's Revenge, without mods installed in it

## Getting started

1. Put `RA2 Launcher.exe` in a folder you can write to, such as `C:\Games\RA2 Launcher` (not Program Files).
2. Start it. The Steam version of the game is found automatically. For other versions, choose the game folder in **Settings**.
3. Add your mods.

New mods go in a `Mods` folder next to the launcher. You can change that in **Settings**. Each mod made from loose files uses about 2 GB, because it gets a full copy of the game.

Only add mods from sources you trust: the launcher doesn't check them for viruses.

## Building

Run `source\build.bat`. It uses the C# compiler included with Windows, so there is nothing to install. Then run the tests:

```powershell
powershell -ExecutionPolicy Bypass -File tests\run-tests.ps1
```

## Known limits

- Only `.zip` files can be added directly. Extract `.rar` and `.7z` files yourself, then add the folder.
- Combining loose mod files with the game has only been tested with dummy files. You may need to choose the start program under **Edit**.

## Licence

[MIT](LICENSE). This is an unofficial fan project, not affiliated with or endorsed by Electronic Arts.
