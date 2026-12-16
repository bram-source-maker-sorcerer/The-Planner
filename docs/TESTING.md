# Testing

## How tests run

- `dotnet run -c Release --project tests/Planner.Sim.Tests` runs every simulation test (no extra packages).
- GitHub Actions runs the same tests on every push to `main` before building the Windows version.
- Visual checks: the game can take its own screenshots
  (`godot --path game -- --sim-seconds=120 --screenshot=out.png --view=diorama|overlay|blueprint --select=Name`).

## Latest results: WP-4 (16 Dec 2026)

45 passed, 0 failed (about 20 s).

| Area | Tests |
| --- | --- |
| Core, map, routes, determinism, speed, pause, walls, event log | As before |
| Planning and checks | As in WP-3; the checks now use a hidden logic-only run and show no predicted outcome or time (D5) |
| 500 random plans | each run twice (logic only, and the full night with surprises and reactions): dependency rules never broken, every run ends, checker verdict matches the logic run in all 500 |
| Planning matters | basic plan over 200 nights: 132 clean successes, 68 failed; careless plan (no lookout, no distraction): 7 clean, 193 failed |
| Sound plans never get stuck | basic plan over 300 nights: no "stalled" outcome (regression for crew forgetting interrupted work) |
| Explanations | every spotting names who, where and raises the alert; every detention traces back to a spotting; every decision links to what prompted it; every dropped objective links to its cause; every failure names who was lost |
| Distraction | Sal never notices anything while distracted (40 nights) |
| Lookout | 60 nights: 121 radio warnings, 91 duck-outs; never radios himself; no warnings without a lookout |
| Complications | 1–3 a night within 0:45–4:00; all five kinds occur 72–96 times in 200 nights; same seed gives the same surprises |
| Walls | nobody stands in a wall on 40 real nights (basic and careless plans) |
| Determinism | same plan + seed gives the same final checksum and event count; speed 4× gives identical checksums for 3,000 ticks |

Average mission length with the basic plan: 4.3 game minutes.
