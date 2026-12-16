# Testing

## How tests run

- `dotnet run -c Release --project tests/Planner.Sim.Tests` runs every simulation test (no extra packages).
- GitHub Actions runs the same tests on every push to `main` before building the Windows version.
- Visual checks: the game can take its own screenshots
  (`godot --path game -- --sim-seconds=120 --screenshot=out.png --view=diorama|overlay|blueprint --select=Name`).

## Latest results: WP-6 (16 Dec 2026)

60 passed, 0 failed (about 20 s).

| Area | Tests |
| --- | --- |
| Everything from WP-1 to WP-5 | As before (55 tests), unchanged results |
| **Traceability (vision risk 6)** | 120 nights (basic, careless, with plan B, with orders): all 2,569 report lines link to logged events; story lines match their event's text and time; "Done" and "Did not happen" lines point to the matching completion or dropped event; every timeline mark matches its event |
| Timeline | every crew member's lane starts at 21:00, has no gaps and runs to the end; caught crew are shown as caught from the moment of detention |
| Scorecards and money | tasks done, times spotted and endings match the log; the money result equals ledger − expenses − lawyers |
| Determinism | the same night always gives the same report |
| Lessons | 1–3 per night; every night with a spotting gets a lesson linked to it |
