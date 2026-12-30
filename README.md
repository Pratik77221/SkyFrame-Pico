# SkyFrame – Sun & Moon Photo Planner for PICO

SkyFrame helps photographers plan shots where the **sun or moon lines up with a landmark**. A round 3D
map of a real city sits on your table, with the paths of the sun and moon drawn above it. Pinch a
building, and SkyFrame shows **where to stand and at what time** for the sun or moon to sit right behind it.

Built for the **Build with AI – PICO Space Program** competition (Unity track).

![Paris in the PICO Emulator](docs/images/app-pico-emulator.png)

*SkyFrame running in the PICO Emulator: the sun behind the Eiffel Tower, with the standing spot, time window and viewfinder.*

## Features

- **3D city map on your table** (Google Photorealistic 3D Tiles). Resize it with both hands.
- **Any place in the world**: search by name, or start from 8 landmarks (Eiffel Tower, Big Ben,
  Empire State Building, Golden Gate Bridge, Tokyo Tower, Sydney Opera House, Burj Khalifa, Gateway of India).
- **Sun and moon paths** for the chosen day, drawn on a dome above the map.
- **Pinch a building to target it.** The result card gives the time window, distance, bearing and a suggested lens.
- **Standing spot on the street**, with a warning when the spot is inside a building or the view is blocked.
- **Viewfinder**: a preview of the shot from your spot at 24, 50, 200 and 600 mm, with the sun and moon at true size.
- **Hold a spot** and scrub through the day to see when the alignment comes.
- **Timeline and calendar**, with full and new moons marked.
- **Saved plans**, a step-by-step guide on first start, and a menu for sound, music and moving the map.

## Controls

| Do this | To |
|---|---|
| Rest both hands flat on the table | Place the map there |
| Touch a panel with your fingertip | Press buttons, drag the timeline |
| Pinch thumb and index finger at a building | Choose it as the target |
| Pinch the map's rim with both hands and pull | Resize the map |
| Gear on the Place panel | Open the menu |
| Wait 8 seconds without hands in view | Open the map in front of you |

A PICO controller also works: point the ray and pull the trigger to press a panel button or to choose
a building on the map. The mouse works on the panels in the Editor.

## Tech

- Unity **6000.6.12f1**, URP, Android (ARM64, IL2CPP)
- PICO OS 6 SDK `com.bytedance.pico.xr` (from the official PICOXR project template), with passthrough
- XR Hands for hand tracking, XR Interaction Toolkit 3.7.0 for panel input
- Cesium for Unity 1.26.1 for the 3D map
- Sun and moon positions follow Meeus, *Astronomical Algorithms*, with refraction and lunar parallax

| Folder | What it holds |
|---|---|
| `Assets/CosmicFrame` | The app (ported from the Quest version, hence the name) |
| `Assets/CosmicFrame/Scripts/Platform` | The PICO parts: hands, passthrough, panel input |
| `Assets/SkyFrame` | The first, simpler PICO version. It only runs in scenes without the full app |
| `Assets/Scenes/SkyFrame.unity` | The scene that ships |

## Build & run

1. Install Unity 6000.6.12f1 with **Android Build Support** (SDK, NDK, OpenJDK), and Git.
2. Open this folder with Unity. The PICO SDK is downloaded from Git.
3. Add a map key. Keys are never committed: create `Assets/CosmicFrame/Settings/MapKeys.asset`
   (**Create > CosmicFrame > Map Keys**) and paste a Google Maps Platform key with the Map Tiles API and
   Places API (New) enabled. Restrict the key to this app, because an APK's contents can be read.
4. Choose **SkyFrame > Build APK**. The result is `Builds/SkyFrame.apk`.
5. Install and run it with the [PICO CLI](https://www.npmjs.com/package/@picoxr/pico-cli):
   ```
   pico-cli emulator start
   pico-cli app install Builds/SkyFrame.apk
   pico-cli app launch com.skyframe.pico
   ```

## Built with AI

This project was built with **Claude Code** (Anthropic, Claude Opus 5.5) as the coding agent, together
with the **PICO CLI** and the official PICOXR Unity template. The agent set up the toolchain, read the PICO SDK
to find the passthrough and hand-tracking APIs, and wrote the app code. I directed the idea, features and testing.

## Notes

- Results are estimates from 3D map data. Check the location on site before a real shoot.
- An internet connection is needed to load the map.

## License

MIT, see [LICENSE](LICENSE).
