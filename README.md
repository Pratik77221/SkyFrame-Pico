# SkyFrame – Sun & Moon Photo Planner for PICO

SkyFrame is a spatial app for the PICO platform that helps photographers plan shots where the
**sun or moon lines up with a famous landmark**. Pick a landmark and a spot to stand. SkyFrame shows
a tabletop 3D model in your room with the sun, the moon, their paths across the sky and your line of
sight. It then finds the next dates and times when the sun or moon appears behind the building.

Built for the **Build with AI – PICO Space Program** competition (Unity track).

## Features

- 3D diorama in passthrough: landmark, compass, photographer spot and line of sight.
- Live sun and moon positions (azimuth/altitude), moon phase and illumination.
- Sunrise, sunset, golden hour and blue hour times for the selected day.
- Light labels for photographers: daylight, golden hour, blue hour, twilight, night.
- Sun and moon paths for the selected day.
- **Alignment finder**: scans the next 60 days for moments when the sun or moon sits behind the
  landmark from your chosen spot, then reports whether it appears low, mid-height, near the top or above it.
- **Where do I stand?**: works backwards from the sky. For the current time, SkyFrame finds the exact
  spot where the sun or moon sits right on top of the landmark (direction and distance) and moves the
  photographer there. It can also search the next 45 days for the best low **full-moon** shots at golden
  or blue hour, and for **golden-hour sun** shots, each with its own spot.
- **Viewfinder**: the photo as your camera would take it, from your standing spot at eye height, aimed
  at the top of the landmark. The sun and moon are drawn at their **true size** (the moon's size follows
  its real distance), the moon shows its **real phase**, and the sky colour follows the time of day.
  Switch lenses (24, 50, 200, 600 mm) to see how big the moon will look. Ported from the Quest version of SkyFrame.
- **Timeline**: a 24-hour bar coloured by the real light at the landmark (night, twilight, blue hour,
  golden hour, daylight), with a strip showing when the moon is up and marks for found shots.
  Poke or drag along it to scrub the time; everything updates live. Ported from the Quest version.
- 8 built-in landmarks: Eiffel Tower, Empire State Building, Taj Mahal, Burj Khalifa,
  Elizabeth Tower (Big Ben), Sydney Opera House, Colosseum, Golden Gate Bridge.
- Hands-first input: poke buttons with your fingertip. Controller ray and mouse (Editor) also work.

## Viewfinder

Full moon over the Eiffel Tower, 22 Dec 2026 at 16:30, standing 1.6 km WSW: the same moment at 600 mm and 50 mm.

| 600 mm | 50 mm |
|---|---|
| ![600 mm](docs/images/eiffel-moon-600mm.png) | ![50 mm](docs/images/eiffel-moon-50mm.png) |

## Timeline

The same day as the Viewfinder shot: the full moon rises around 15:00 and the shot (amber mark) falls in the evening golden hour. Below it, a long summer day in Sydney with daylight saving.

![Timeline, Paris 22 Dec 2026](docs/images/timeline-paris-moonshot.png)
![Timeline, Sydney 21 Dec 2026](docs/images/timeline-sydney-summer.png)

## Controls

| Button | Action |
|---|---|
| `< Place` / `Place >` | Switch landmark |
| `-1 day` `+1 day` `-1 hour` `+1 hour` `-10 min` `+10 min` | Move the time |
| `Move spot` | Walk 45° around the landmark |
| `Distance` | Cycle 300 m / 600 m / 1 km / 2 km / 4 km |
| `Find Sun` / `Find Moon` | Search the next 60 days for alignments |
| `Go #1`–`Go #4` | Jump to a found result (time, and spot for shot results) |
| `Sun on top` / `Moon on top` | Move your spot to where the sun or moon sits on top of the landmark now |
| `Viewfinder` / `Lens` | Show the shot from your spot / switch between 24, 50, 200 and 600 mm |
| `Moon shots` / `Sun shots` | Find the best full-moon or golden-hour sun shots in the next 45 days |
| Timeline bar | Poke, click or drag to set the time of day |
| `Now` / `Recenter` | Reset time / place the scene in front of you |

## Tech

- Unity **6000.6.12f1**, URP, Android
- PICO OS 6 SDK `com.bytedance.pico.xr` (from the official PICOXR project template)
- XR Hands (fingertip poke), Input System (controller ray), XR Interaction Toolkit 3.7.0 rig from the template
- The template's Spatial-mode `SpatialAdapter` package is removed: SkyFrame is an XR-mode app, and that package does not compile on Unity 6.6
- Passthrough via `PXR_Manager.EnableVideoSeeThrough`
- Sun/moon math: low-precision Meeus/NOAA formulas (sun ≈ 0.1°, moon ≈ 0.5°)

All app objects are created from code at startup (`Assets/SkyFrame/Scripts/App/PlannerApp.cs`), so the
template scene stays untouched.

```
Assets/SkyFrame/Scripts/
  Astro/SunMoonCalculator.cs     sun & moon positions, phase, light labels
  Planning/Landmark.cs           landmark data and daylight saving rules
  Planning/DayLight.cs           sunrise, sunset, golden and blue hour
  Planning/AlignmentFinder.cs    alignment search and "where do I stand?" shot planner
  Interaction/PointerInput.cs    hand poke, controller ray, mouse
  Interaction/SpatialButton.cs   world-space button
  App/PlannerApp.cs              scene, panel and app logic
  App/UiFactory.cs               runtime UI & material helpers
  App/Passthrough.cs             PICO video see-through
  App/Viewfinder.cs              real-scale shot preview with true-size sun and moon
  App/TimelineBar.cs             24-hour light/moon timeline scrubber
  Editor/ViewfinderPreview.cs    renders Viewfinder shots to PNG (menu: SkyFrame > Render Viewfinder Preview), also renders the timeline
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

- Times are shown in each city's local time, including daylight saving (EU, US and south-east Australia rules).
- Landmark coordinates and heights are approximate public figures.
- Alignment uses the landmark's centre point, so double-check exact positions on a map before a real shoot.

## License

MIT, see [LICENSE](LICENSE).
