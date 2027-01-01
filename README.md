<h1 align="center">BHL Armor Colors</h1>

<p align="center">Dye the armor you wear in <a href="https://store.steampowered.com/app/1122490">Battleheart Legacy</a>.</p>

<p align="center">
  <img src="screenshots/red.png" alt="The hero with other colors" width="220">
  <img src="screenshots/blue.png" alt="The hero with other colors" width="220">
  <img src="screenshots/purple.png" alt="The hero with other colors" width="220">
</p>

<h2>👀・What it does</h2>

Two arrows beside your character in the inventory change the color of your armor, and **Original color** below brings its own color back. The color stays when you change your armor, and is saved with your character. This works for all armor, also from other mods, and the settings have room for one color of your own.

<h2>⚙️・Settings</h2>

Change them in [BHL Mod Manager](https://github.com/Master3307/BHL-Mod-Manager), or in the file of this mod in `BepInEx/config`.

| Setting | At first | |
| :--- | :---: | :--- |
| Arrows in the inventory | On | Shows the two arrows beside your character. Without them your colors stay as they are. |
| Own color | #7FBF3F | One more color to choose from, as on websites: # and six digits. |

<h2>📦・Install</h2>

**The easy way:** `Battleheart-Legacy-Mods.zip` from [the mod manager's releases](https://github.com/Master3307/BHL-Mod-Manager/releases) has an installer for Windows, Linux and Steam Deck, with this mod and all others from the family.

**By hand:** with [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (32-bit, `win_x86`) in the game folder, put `BHLArmorColors.dll` and `BHLLibrary.dll` from [BHL Library](https://github.com/Master3307/BHL-Library) into `BepInEx/plugins`.

To remove the mod, use the mod manager or delete the file. Your saves keep working.

<h2>🧩・More</h2>

- **[All mods](https://github.com/Master3307/BHL-Mod-List)**: every mod for the game, with pictures of what they do
- **[Mod Manager](https://github.com/Master3307/BHL-Mod-Manager)**: install, update and set up mods inside the game
- **[Library](https://github.com/Master3307/BHL-Library)**: the shared engine behind the mods
- **[Modding guide](https://bhl-modding-guide.master3307.org)**: play with mods or make your own, step by step

<h2>🔨・Build</h2>

With the [.NET SDK](https://dotnet.microsoft.com/download) installed, and the folder of [BHL Library](https://github.com/Master3307/BHL-Library) next to this one:

```sh
dotnet build -c Release
```

You find the mod in `bin/Release/net35`.

<h2>❕・Credits</h2>

Battleheart Legacy is made by Mika Mobile. This is a fan mod, not made or supported by them, and it contains no game files. The mod is vibecoded with [Claude AI](https://claude.com/claude-code) and released under the [MIT License](LICENSE).
