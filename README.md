# Script's Menu Restyle

A [Pulsar](https://github.com/SpaceGT/Pulsar) client plugin for Space Engineers that gives the vanilla menus a sci-fi glass look. The layout and all positions stay exactly vanilla, only the look changes.

## Features

- Petrol glass panels with ice cyan accents and glowing frames
- Restyled G menu, terminal, inventory, production, block info panel, chat, tabs, lists, scrollbars, text boxes and dropdowns
- Glass style GPS and entity markers
- Subtle animations: window frames drawing in, hover glow, tab underline slide, slot scan line, block info scan in, chat fade in and more
- Oxanium font baked into the vanilla font atlas with the same character metrics, so no text moves or overflows (characters Oxanium does not have, such as Cyrillic, stay vanilla)
- Frames stay readable at low UI background opacity

## Options

Create an empty file in `%AppData%\SpaceEngineers\Storage` to turn a part off:

| File | Effect |
|---|---|
| `ScriptsMenuRestyle_NoFont.txt` | Keep the vanilla font |
| `ScriptsMenuRestyle_NoAnim.txt` | No animations |
| `ScriptsMenuRestyle_NoSweep.txt` | No light sweep |

## Installation

Enable **Script's Menu Restyle** in the Pulsar plugin list and restart the game.

## Repository layout

- `ClientPlugin/` plugin source (compiled by Pulsar)
- `Assets/Textures/` restyled GUI textures, overlays and HUD markers
- `Assets/Fonts/` Oxanium font atlas in the vanilla font format

Pulsar copies `Assets` onto disk and passes the folder to `Plugin.LoadAssets`. Textures and fonts are only loaded from that folder.

## Building

Pulsar compiles the sources in `ClientPlugin` by itself. To build locally, install the .NET SDK and run:

```
dotnet build ClientPlugin -p:Bin64="C:\Program Files (x86)\Steam\steamapps\common\SpaceEngineers\Bin64"
```

## Credits and licenses

- Code: [MIT](LICENSE)
- Font: [Oxanium](https://github.com/sevmeyer/oxanium) by The Oxanium Project Authors, licensed under the SIL Open Font License 1.1 (see `Assets/Fonts/Oxanium_OFL.txt`)
- The GUI textures are recoloured versions of the original Space Engineers textures. Space Engineers and its assets are property of Keen Software House. This project is not affiliated with Keen Software House.
- Uses [Harmony](https://github.com/pardeike/Harmony)
