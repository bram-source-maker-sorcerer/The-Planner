# Testing

## How tests run

- `dotnet run -c Release --project tests/Planner.Sim.Tests` runs every simulation test (no extra packages).
- GitHub Actions runs the same tests on every push to `main` before building the Windows version.
- Visual checks: the game can take its own screenshots
  (`godot --path game -- --sim-seconds=120 --screenshot=out.png --view=diorama|overlay|blueprint --select=Name`).

## Latest results: WP-5 (16 Dec 2026)

55 passed, 0 failed (about 18 s).

| Area | Tests |
| --- | --- |
| Everything from WP-1 to WP-4 | As before (45 tests), unchanged results: basic plan 132/200 clean, careless 7/200 |
| Wait and carry on | an order to wait holds Dutch's lock work; "carry on" resumes it and the job still succeeds |
| Channel | radio orders arrive after exactly 3 s and name the radio operator; without a lookout they take exactly 20 s and say so |
| In character | over 200 nights an order to wait was ignored by daring Lou 35 times and by cautious Teddy never |
| Skip | skipping the office door is logged and makes the ledger impossible (the mission fails, explained) |
| Do next | Lou signals the boat first when told to |
| Call it off | everyone heads out; Lou leaves on the boat; outcome "called off: N got away" |
| Plan B | "if alarmed, call it off" fired on 45 of 60 careless nights and got the crew out; "someone takes over" reassigns and is logged in plain words; a too-early deadline that would call off even a quiet night is flagged in planning |
| Replay | a night with orders replayed from the order list gives identical checksums at every tick |
