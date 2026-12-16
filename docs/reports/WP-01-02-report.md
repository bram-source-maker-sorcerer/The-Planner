# Report: WP-1 (foundations) and WP-2 (world and movement)

- **Authorised:** Bram, 16 Dec 2026 ("Proceed with the first work packages"), as part of M0 + M1.
- **Model:** Claude Opus 5.5.
- **Result:** both packages complete; 22 of 22 tests pass; Windows Build 2 produced by GitHub Actions (Build 1 lacked its code folder and was replaced, see T-11).

## What you can see now

The San Corvo Yacht Club at 21:00, drawn as a 3/4 diorama in the 1979 palette (placeholder art, decision D2).
Four crew members walk a rehearsal route with thought bubbles, four guests mingle, the bartender works the bar
and the night watchman patrols. Press **B** to see the same building as a blueprint (decision D1).

![Diorama](img/wp2-diorama.png)
*Diorama at 21:02 with Teddy selected: his traits and current intention are shown bottom left.*

![Overlay](img/wp2-overlay.png)
*Diorama with the blueprint laid over it, zoomed in: the plan and the world share exactly the same map.*

![Blueprint](img/wp2-blueprint.png)
*Blueprint view: rooms, doors, the two locked doors (LOCK 1, LOCK 2) and crew positions.*

## What was built

| Package | Delivered |
| --- | --- |
| WP-1 | GitHub repository with documentation set; engine-free simulation library; fixed 10 ticks per second; seeded random numbers with independent streams; event log with causes; state checksum; self-contained test runner; GitHub Actions that test, build Windows and publish a release |
| WP-2 | Marina Club map (48×30 tiles, 10 rooms and outdoor areas, 24 named points, 2 locked doors); route finding; smooth movement; guests, bartender and patrol; Godot viewer with diorama, blueprint and overlay views, camera pan and zoom, pause and 1×/2×/4× speed, character info, event feed; automatic screenshots |

## Checks

- 22 tests, all passing (details in `docs/TESTING.md`). Highlights: the same seed gives an identical mission at
  every one of 3,000 ticks; 1×, 2× and 4× speed give identical results; 500 random routes are all valid; nobody
  ever walks through a wall.
- Speed: 10 game minutes simulate in about 7 ms, so performance will not limit PT-1.
- The three screenshots above were taken by the game itself on the development machine.

## Limits of this stage

Crew follow a scripted walk; there is no planning or decision making yet (WP-3, WP-4). Locked doors cannot be
opened yet. People can overlap. See `docs/KNOWN-ISSUES.md`.

## Next

WP-3: the objective graph and the blueprint planning screen (place objectives, assign crew, draw dependencies,
optional timing, validation with plain-language reasons). Recommended model: Opus 5.5, High.
