# Tiny Robot Workshop — Helper Robot (Free Sampler)

Version **1.0.0**

A cute top-down helper robot with four-direction idle and walk animations, ready for
cozy top-down games, workshop sims and robot adventures.

## Contents

```
exports/
  sheets/helper_robot_idle.png  4 cols × 4 rows  (192 × 192)
  sheets/helper_robot_walk.png  6 cols × 4 rows  (288 × 192)
  sheets/helper_robot_all.png   6 cols × 8 rows  (288 × 384)
  shadows/helper_robot_idle_shadow.png   same layout as the idle sheet
  shadows/helper_robot_walk_shadow.png   same layout as the walk sheet
  shadows/helper_robot_all_shadow.png    same layout as the combined sheet
  frames/helper_robot_<anim>_<dir>_<nn>.png   40 individual 48 × 48 frames
  metadata/helper_robot.json    frame rects, durations, anchor, layouts
  palette/helper_robot_palette.gpl   GIMP / Aseprite palette (the colours below)
previews/
  helper_robot_contact_sheet.png, helper_robot_animation_preview.gif, helper_robot_cover.png
docs/                           this README and the license
```

## Specifications

| Item | Value |
|---|---|
| Frame size | 48 × 48 px, no trimming, no rotation |
| Robot height | 36 px including antenna (rows 8–43) |
| View | top-down RPG three-quarter view |
| Directions | south, west, east, north (no diagonals) |
| Row order | south, west, east, north |
| Ground anchor | **(24, 44)** in pixel-edge coordinates in every cell: bottom-centre of the feet. The lowest boot pixels sit on row 43, centred on the line between columns 23 and 24. In the south and north walk the stepping foot sometimes reaches row 44 (the nearer foot in perspective). |
| Palette | 14 opaque colours on the character, plus a shadow colour (#141a26 at alpha 96) |
| Background | transparent |

### Animations

| Tag | Frames | Duration per frame (ms) | Loop |
|---|---|---|---|
| idle_south / idle_west / idle_east / idle_north | 4 | 400, 400, 120, 400 | yes |
| walk_south / walk_west / walk_east / walk_north | 6 | 100 each | yes |

40 animation frames in total. Idle: head settles 1 px, the antenna springs a frame later,
and the eyes blink on the short 120 ms frame (not in the north view). The feet never move.
Walk animations play in place: move the character in your engine.

### Combined sheet

Rows 0–3 hold idle (south, west, east, north) and rows 4–7 hold walk in the same order.
Idle has only 4 frames, so **columns 4 and 5 of rows 0–3 are empty transparent cells.
They are padding, not animation frames.** The JSON lists them under `unused_transparent_cells`.

## Shadow

The character art has **no baked shadow**. Each sheet has a matching shadow sheet with
the same layout, so a cell at the same rectangle lines up exactly. Draw the shadow
beneath the character, or skip it and use your own.

## Importing

**Any engine:** slice a sheet into 48 × 48 cells using the rects in `helper_robot.json`,
or load the individual frames. Use nearest-neighbour filtering, no mipmaps, and
integer scaling.

**Godot 4:** set Project Settings → Rendering → Textures → Default Texture Filter to *Nearest*.
Make an `AnimatedSprite2D`, add one animation per tag and add frames from `helper_robot_all.png`
as `AtlasTexture` regions (the rects are in the JSON). Use a frame duration of 1.0 at 10 FPS for
100 ms, so idle frames are 4.0, 4.0, 1.2 and 4.0. Turn off *Centered* and set *Offset* to `(-24, -44)`
so the node origin is the ground anchor. Put the shadow sheet on a second `AnimatedSprite2D`
behind it with the same settings.

**Unity:** Texture Type *Sprite (2D and UI)*, Sprite Mode *Multiple*, Filter *Point*,
Compression *None*, slice by cell size 48 × 48, and set the pivot to *Custom* (0.5, 0.083).
That is 4 px from the bottom, which is the anchor y = 44.

**Tiled / other tools:** tile size 48 × 48, no spacing, no margin.

## Palette

Recolour-friendly palette used by the character (also in `exports/palette/helper_robot_palette.gpl`): `#16212c` `#22374a` `#fdf8ea` `#ebe0c5`
`#c7b897` `#958a73` `#72aca6` `#3f7f81` `#2a5662` `#c4f8ff` `#3fd2f4` `#ffc56b` `#f28a1e`
`#b45619`. Shadow: `#141a26` at alpha 96.

Source files (.aseprite) are not included in this pack.

## Four directions in your game

For diagonal movement, pick a cardinal facing (for example, horizontal wins) and normalise the
speed. The pack has no diagonal art.

## License

See `docs/LICENSE.txt`. In short: use it in games, apps, videos and streams, free or commercial,
and modify it as you like. Credit is optional. Don't resell or redistribute the assets themselves,
and don't use them in logos, trademarks or NFTs.

## Known limitations

- Four directions only. Idle and walk only.
- In the side views the near arm covers most of the torso, so the side body reads mostly through the head and boots.
- The south and north walk dip the nearer foot 1 px below the ground row for perspective. Engines that snap sprites to the lowest pixel should use the documented anchor instead.
