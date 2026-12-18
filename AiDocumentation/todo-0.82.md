# To do for 0.82

Left for later during the 0.81 release. Tick things off here as they're done.

## Settings

- [ ] **Grid Size does nothing.** Settings > Viewport > Grid Size (`ApplicationSettings.VisualEditorsGridSize`) is saved
  and shown, but no code reads it, and it was already unused before 0.80. Either wire it to the 3D grid again or remove
  it from the settings window, its language keys and the Settings help page, which says "no editor uses this at the
  moment".
