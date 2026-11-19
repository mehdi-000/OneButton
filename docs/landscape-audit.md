# Landscape support — audit (1920×1080, 2560×1080)

State before any change, from a recorded 1920×1080 run of `Game.unity` plus a static read of the UI and camera code.

## Why it breaks

The UI panel scales with a 450×800 reference and match 0.5. At 1920×1080 that gives a logical panel of about 800×450 (924×390 at 21:9): every layout built for 800 px of height gets 450.

## Menus

| Screen | State in landscape | Cause |
|---|---|---|
| Game over | Broken: labels overlap values, top-three names cut off, card runs off the bottom | Fixed-height stack (score band 92, tiles 148, rows) with no room |
| Title | Logo clipped at the top | `.title-image` 243 px high, shifted up 50% in a 450 px panel |
| New challenger | Headline hidden behind the card, stars cross the tape | Positions in % of a very short panel, fixed star radius 175 px |
| Leaderboard | At risk: podium plus rows has no height limit | No max-height / scrolling |
| End screen and credits | At risk of clipping | 62/50 px headings, four credit blocks, no height limit |
| Combo bubble | Too large for the height | Starts at 22% height, labels up to 182 px |
| Cheering crowd | Flattened | Sized in % of width and height |
| HUD corners, options, player panel | Fine | Anchored to corners / small cards |

## Code that assumes portrait

- Start-screen tap zones are fixed screen fractions (bottom 12%, top-right 12%×40%).
- Safe-area padding is set in percent; on a wide panel percent padding resolves against width.
- Off-screen dog markers are spaced by `Screen.width` (269 px apart at 1920).
- Gull fly-in distance grows with the view width while its duration stays fixed.
- Fixed pixel radii in the combo and challenger star bursts.

## Camera

- Base view is 12 world units high on every aspect; at 16:9 that is 21.3 wide, at 21:9 28 wide.
- A wide screen gives the dog no extra headroom, and nothing opens the frame sooner.
- Scene values: expand speed 1.5, pack influence 0.45, max ortho 250.

## Backgrounds

- Sky, parallax and space layers size themselves from the camera aspect: no gaps.
- Kitchen sheets are 34.4 wide: enough for 21.3 (16:9) and 28 (21:9, about 3 units spare per side).
- In the recorded run no edge or gap showed up to 500 m. Not yet checked: maximum zoom and 21:9.

## What was changed

- **Menus:** on a wide screen the panel matches height at 620 units (about 1100 wide at 16:9) and the root carries a `landscape` class. Portrait keeps 450×800 with match 0.5. The document works on its own copy of the panel settings, so the project asset is never modified.
- **Camera (wide screens only):** base ortho 7 (was 6), headroom above the landing dog 10 (7), pack influence 0.6 (0.45), expand speed 2.4 (1.5).
- **Zoom ceiling (wide screens only):** capped so the frame never shows more than 215 world units either side of the pan (the kitchen walls end at about ±340; at 325 the walls stayed hidden but the view felt too far out). That is ortho 121 at 16:9 and 92 at 21:9 instead of 250. Fly-in and override cameras go through the same cap.
- **Window resized mid-run:** the camera drops inside the new ceiling at once and the zoom latch is earned again.
- **Start screen:** on a wide screen the three buttons are hit by their own bounds; the phone's screen-fraction zones stay for portrait.
- **Off-screen dog markers:** shoulder to shoulder and centred on a wide screen; unchanged in portrait.

## Checked after the change

| Check | Result |
|---|---|
| 1920×1080, 5-minute run to space | No wall edges or gaps, HUD and markers in place |
| 2560×1080, 200 s run | Same, no edges |
| Title, options, scores, player, game over at 1920×1080 | All fit, nothing overlaps |
| 452×980 portrait | Layout and run identical to before |

## Not checked

- A real Windows machine (the build was only produced on macOS).
- End screen and credits (only reachable in the finite end mode).
- 4:3 and 16:10 windows.
