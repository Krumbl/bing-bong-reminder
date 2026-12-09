# Bing Bong Reminder

A Slay the Spire 2 mod (game v0.114.0). The **Bing Bong** relic adds a copy of every card you put in your deck; this mod reminds you before you pick.

When *your* character holds Bing Bong:

- Every card you can take gets a **×2** tag: card rewards, event "choose a card" screens (outside combat), pack choices, and cards for sale in the shop.
- Preview cards for event options and loot that add a card to your deck (curses and the Lantern Key included) get ×2 too.
- Hover a card and Bing Bong pops up and hops above it. In the shop he rides the merchant's pointing hand.
- Teammates without Bing Bong see nothing, so it's multiplayer-safe.

Display only (`affects_gameplay: false`), code only (no `.pck`).

## Options

If [ModConfig](https://steamcommunity.com/sharedfiles/filedetails/?id=3747557003) is installed, **Settings → Mods → Bing Bong Reminder** has two toggles, both on by default:

| Option | What it does |
|---|---|
| Show ×2 tag on cards | The ×2 tag on each card |
| Show bouncing Bing Bong | Bing Bong popping up over hovered cards, preview cards and the shop hand |

Changes apply straight away, including to cards already on screen. ModConfig is optional: without it both stay on. The integration is reflection-only (no DLL reference), in `src/ModConfigBridge.cs`.

## Prerequisites

- **.NET 9 SDK**. Check with `dotnet --list-sdks`; you need a `9.0.x` line. If it's missing: `winget install Microsoft.DotNet.SDK.9`
- Slay the Spire 2 installed. The default path is `C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2`.

The game's own `sts2.dll`, `0Harmony.dll` and `GodotSharp.dll` are referenced from the install folder; nothing from the game is copied into the repo.

If your game is somewhere else, set the path once (`local.props` is git-ignored):

```powershell
Copy-Item local.props.example local.props
notepad local.props   # REPLACE the <Sts2Path> value
```

## Build and install

Close the game first (it locks mod DLLs), then from the repo root:

```powershell
dotnet build -c Release
```

or `.\tools\build.ps1`. The build compiles the mod, stages it in `dist\BingBongWarning\`, and copies it to `<game>\mods\BingBongWarning\`. Build without installing: `.\tools\build.ps1 -NoInstall`.

Launch the game and accept loading mods. The log is `%APPDATA%\SlayTheSpire2\logs\godot.log`; search for `[BingBongWarning]`.

## Publish to the Steam Workshop

Uses Mega Crit's official uploader: <https://github.com/megacrit/sts2-mod-uploader>.

1. Put `ModUploader.exe` in `tools\sts2-mod-uploader\` (or pass `-Uploader <path>`).
2. Run it once to get a `NewModWorkspace\workshop.json` template; copy it to `workshop\BingBongWarning\` and fill it in from `description.txt`.
3. With Steam running: `.\tools\package-workshop.ps1 -Upload`
4. Commit the `workshop\BingBongWarning\mod_id.txt` the first upload creates, so later uploads update the same item. Bump `version` in `BingBongWarning\BingBongWarning.json` for each update.
5. After subscribing to your own item, delete `<game>\mods\BingBongWarning\` so the game doesn't see two copies.

## Testing

Open the dev console with `` ` `` and run `relic add BING_BONG`, then:

- Card reward: `fight`, then `win`.
- Shop: `room Shop`, hover cards in both rows.
- Event preview: `event LOST_WISP` (hover "Capture the Wisp").

## How it works

Harmony postfixes on the card reward, choose-a-card and choose-a-bundle screens, the shop's `NMerchantCard`, `NMerchantHand.PointAtTarget`, `NEventOptionButton`, `NRewardButton` and `NHoverTipSet.CreateAndShow`. Each checks `LocalContext.IsMe(owner)` and the `BingBong` relic, then adds plain Godot controls. Tag position and Bing Bong's placement are constants at the top of `src/WarningUi.cs` and the `HandRider` section of `src/ShopAndEventPatches.cs`.

The mod's internal id stays `BingBongWarning` (folder, dll and manifest), its first working name.
