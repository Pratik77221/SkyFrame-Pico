# SkyFrame – Sun & Moon Photo Planner for PICO

SkyFrame is a spatial app for the PICO platform that helps photographers plan shots where the
**sun or moon lines up with a famous landmark**. Pick a landmark and a spot to stand. SkyFrame shows
a tabletop 3D model in your room with the sun, the moon, their paths across the sky and your line of
sight. It then finds the next dates and times when the sun or moon appears behind the building.

Built for the **Build with AI – PICO Space Program** competition (Unity track).

## Features

- 3D diorama in passthrough: landmark, compass, photographer spot and line of sight.
- Live sun and moon positions (azimuth/altitude), moon phase and illumination.
- Light labels for photographers: daylight, golden hour, blue hour, twilight, night.
- Sun and moon paths for the selected day.
- **Alignment finder**: scans the next 60 days for moments when the sun or moon sits behind the
  landmark from your chosen spot, then reports whether it appears low, mid-height, near the top or above it.
- 8 built-in landmarks: Eiffel Tower, Empire State Building, Taj Mahal, Burj Khalifa,
  Elizabeth Tower (Big Ben), Sydney Opera House, Colosseum, Golden Gate Bridge.
- Hands-first input: poke buttons with your fingertip. Controller ray and mouse (Editor) also work.

## Controls

| Button | Action |
|---|---|
| `< Place` / `Place >` | Switch landmark |
| `-1 day` `+1 day` `-1 hour` `+1 hour` `-10 min` `+10 min` | Move the time |
| `Move spot` | Walk 45° around the landmark |
| `Distance` | Cycle 300 m / 600 m / 1 km / 2 km / 4 km |
| `Find Sun` / `Find Moon` | Search the next 60 days for alignments |
| `Go #1`–`Go #4` | Jump to a found alignment |
| `Now` / `Recenter` | Reset time / place the scene in front of you |

## Tech

- Unity **6000.6.12f1**, URP, Android
- PICO OS 6 SDK `com.bytedance.pico.xr` (from the official PICOXR project template)
- XR Hands (fingertip poke), Input System (controller ray), XR Interaction Toolkit rig from the template
- Passthrough via `PXR_Manager.EnableVideoSeeThrough`
- Sun/moon math: low-precision Meeus/NOAA formulas (sun ≈ 0.1°, moon ≈ 0.5°)

All app objects are created from code at startup (`Assets/SkyFrame/Scripts/App/PlannerApp.cs`), so the
template scene stays untouched.

```
Assets/SkyFrame/Scripts/
  Astro/SunMoonCalculator.cs     sun & moon positions, phase, light labels
  Planning/Landmark.cs           landmark data
  Planning/AlignmentFinder.cs    alignment search
  Interaction/PointerInput.cs    hand poke, controller ray, mouse
  Interaction/SpatialButton.cs   world-space button
  App/PlannerApp.cs              scene, panel and app logic
  App/UiFactory.cs               runtime UI & material helpers
  App/Passthrough.cs             PICO video see-through
```

## Build & run

1. Install Unity 6000.6.12f1 with **Android Build Support** (SDK, NDK, OpenJDK).
2. Open this folder with Unity. Packages, including the PICO SDK, resolve from Git over HTTPS.
3. **File → Build Profiles → Android**. Build `SkyFrame.apk`.
4. Install and run on the PICO Emulator or a device with the [PICO CLI](https://www.npmjs.com/package/@picoxr/pico-cli):
   ```
   pico-cli emulator start
   pico-cli app install SkyFrame.apk
   pico-cli app launch <package-name>
   ```

A prebuilt APK is attached to the GitHub Releases page.

## Built with AI

This project was built with **Claude Code** (Anthropic, Claude Opus 5.5) as the coding agent, together
with the **PICO CLI** and the official PICOXR Unity template. The agent set up the toolchain, read the PICO SDK
to find the passthrough and hand-tracking APIs, and wrote the app code. I directed the idea, features and testing.

## Notes

- Times are shown in each city's standard time. Add 1 hour during daylight saving.
- Landmark coordinates and heights are approximate public figures.
- Alignment uses the landmark's centre point, so double-check exact positions on a map before a real shoot.

## License

MIT, see [LICENSE](LICENSE).
