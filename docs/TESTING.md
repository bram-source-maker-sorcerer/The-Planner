# Testing

## How tests run

- `dotnet run -c Release --project tests/Planner.Sim.Tests` runs every simulation test (no extra packages).
- GitHub Actions runs the same tests on every push to `main` before building the Windows version.
- Visual checks: the game can take its own screenshots
  (`godot --path game -- --sim-seconds=120 --screenshot=out.png --view=diorama|overlay|blueprint --select=Name`).

## Latest results — WP-1 + WP-2 (16 Dec 2026)

22 passed, 0 failed (0.8 s).

| Area | Tests |
| --- | --- |
| Random numbers | same seed → same numbers; different seeds differ; forked streams independent of other rolls; even distribution; pinned hash value |
| Clock | 21:00 start, 600 ticks per minute, wraps at midnight |
| Event log | causes must be earlier events; times in order; every crew/staff/guard arrival links to its departure |
| Map | Marina Club loads (48×30, 10 rooms, 24 points); lock tiers; room lookup |
| Routes | valid steps, no corner cutting, doors crossed straight; locked office needs lock skill 2; same question → same route; 500 random routes all valid and match connectivity |
| Determinism | same seed → identical checksum at every one of 3,000 ticks; different seed changes the guests but not the scripted crew |
| Speed | 1×, 2× and 4× with uneven frame times give the identical checksum at every one of 2,400 ticks |
| Pause | no ticks while paused; resumes exactly |
| Mission | all crew reach their positions; no blocked routes; watchman keeps patrolling; nobody ever stands in a wall (10 game minutes) |
| Separation | the simulation has no Godot dependency |

Measurements: 10 game minutes (6,000 ticks, 10 characters) simulate in about 7 ms; 500 routes in about 50 ms.
