# Current status

**16 Dec 2026: WP-1, WP-2 and WP-3 complete.** Next is WP-4: crew decisions and reactions, Attention, patrols, Alert and complications.

| Area | State |
| --- | --- |
| Simulation core (ticks, seeded randomness, event log, checksum) | Done, tested |
| Marina Club map (48×30 tiles, 10 rooms and outdoor areas, 2 locked doors) | Done |
| Navigation (A*) | Done, tested on 500 random routes |
| Guests, bartender, night watchman patrol | Done (scripted behaviours) |
| Objectives (8, 2 main goals), dependencies, optional start times, priority order, door opening | Done, tested on 500 random plans |
| Planning screen: blueprint, objective cards, crew cards, basic plan, checks, dry run | Done |
| Crew follow the plan: walk, wait for others or a time, work, hand over | Done (simple rules; trait-driven decisions in WP-4) |
| Job panel, outcome banner, back to the plan, watch again | Done |
| Viewer: 3/4 diorama, blueprint, overlay, HUD, camera, pause/speed, character info | Done (placeholder art) |
| Windows build | Built by GitHub Actions as a "Build N" release; latest copy in Documents\The Planner\Builds |
| Crew reactions, complications, orders, after-action report | Not started (WP-4 to WP-6) |

Reports: `docs/reports/`.
