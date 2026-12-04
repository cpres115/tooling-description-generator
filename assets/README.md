# Brand assets

- **`Fo_red_white_RGB.png`** - the Fischer Connectors "Fo" mark (a red "F" plus
  a white circle forming the "o"), the source file for the other two assets
  below. High-res and **not itself copied to the published app** - it only
  exists here to regenerate `logo-header.png` and `fischer.ico` if the logo
  ever changes.
- **`logo-header.png`** - the header logo actually shown next to the wordmark,
  pre-sized to fit within 240x240 (displayed at roughly 48x48px). Generated
  from the file above:
  `convert Fo_red_white_RGB.png -filter Lanczos -resize 240x240 -strip logo-header.png`
  Shipping a pre-sized image instead of the full-resolution original avoids an
  extreme runtime downscale in the app's PictureBox, which visibly degrades
  quality.
- **`fischer.ico`** - multi-resolution icon (16/32/48/256px) generated from
  `Fo_red_white_RGB.png`, used for the window title bar, taskbar, and the
  .exe file's own icon in Windows Explorer. Regenerate it if the logo changes:
  `convert Fo_red_white_RGB.png -background none -gravity center -extent 5423x5423 - | convert - -background none -define icon:auto-resize=256,48,32,16 fischer.ico`
  (pads the non-square source to a square canvas first so the mark isn't
  stretched, then bakes each icon size).

`logo-header.png` and `fischer.ico` are picked up automatically on the next
`dotnet build` / `publish.sh` / `publish.bat` run - no code changes needed if
you regenerate either in place. If a logo file is ever missing, the app falls
back to a clean text-only header and the default WinForms icon rather than
failing to start.

The brand red in `src/DescriptionGenerator.App/Theme.cs` (`#DA291C`) and the
navy (`#1B3B6E`) are shared with the Tooling Part Number Generator so the two
tools look like a matched set. If Fischer Connectors has an exact brand navy on
file, it's a one-line change in `Theme.cs`.
