# Testing

## How tests run

- `dotnet run -c Release --project tests/Planner.Sim.Tests` runs every simulation test (no extra packages).
- GitHub Actions runs the same tests on every push to `main` before building the Windows version.
- Visual checks: the game can take its own screenshots
  (`godot --path game -- --sim-seconds=120 --screenshot=out.png --view=diorama|overlay|blueprint --select=Name`).

## Latest results: WP-3 (16 Dec 2026)

36 passed, 0 failed (about 4 s).

| Area | Tests |
| --- | --- |
| Random numbers, clock, event log, map, routes | As in WP-1/WP-2 (16 tests) |
| Determinism, speed, pause, patrol, walls, log consistency, speed of simulation, no Godot in rules | As in WP-1/WP-2 (9 tests) |
| Mission data | 8 objectives, 2 main goals, 4 crew, briefing |
| Basic plan | sensible assignments (Rosa social, Teddy lookout, Dutch locks, ledger carrier delivers); succeeds; dry run predicts the real run to the tick; doors opened only in that run |
| Plan checks | empty plan; required lock skill; weak social skill (warning, slower); ledger carrier rule; two-way circle; waiting for your own later task; waiting for something nobody does |
| Timing | "not before 21:06" respected and visible; extra "waits for" respected |
| **500 random plans** | no objective ever starts before what it waits for, before its start time, twice, or by the wrong person; every run ends (no silent hang); the checker's verdict matches the real outcome in all 500 (171 succeeded, 329 stalled) |
| Report links | starting the ledger traces back through cause links; door opening and job completion are logged |
| Determinism with a plan | same plan + seed gives identical checksums |

Measurements: the basic plan finishes at 21:02 (2 min 19 s of game time); a plan check including its dry run takes a few milliseconds.
