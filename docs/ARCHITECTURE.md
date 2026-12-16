# Technical architecture

The game is split into a rules engine that runs without any graphics (`Planner.Sim`) and a Godot layer
(`game/`) that only draws it and passes the player's choices in.

```
game/ (Godot 4.8, C#)                         src/Planner.Sim (plain C#, no Godot)
┌───────────────────────────────┐   plan,     ┌──────────────────────────────────────────┐
│ Main      – frame loop, input │   orders    │ SimHost    – real time → ticks, pause, speed│
│ WorldView – diorama/blueprint │ ──────────▶ │ Simulation – one mission, Step() per tick   │
│ Hud       – clock, feed, info │             │ SimClock   – 10 ticks per game second       │
│ Palette   – 1979 colours      │ ◀────────── │ SimRandom  – seeded PCG32 streams           │
└───────────────────────────────┘  state and  │ EventLog   – every event + its cause        │
                                    events     │ MissionMap – tiles, rooms, doors, points    │
                                               │ Pathfinder – grid A*                        │
                                               │ Agents     – crew, guests, staff, patrols   │
                                               │ Data/      – maps and missions (JSON)       │
tests/Planner.Sim.Tests ─ runs whole missions headless, checks determinism, routes, speed, logs
```

## Key rules

- **Determinism.** Same mission + same plan + same seed = the same mission, event for event. Checked by a
  per-tick checksum (`Simulation.Checksum`). Speed and frame rate never change outcomes.
- **Integer world.** Positions are whole numbers (1 tile = 1000 units). Diagonal steps are 1414 units.
- **Independent randomness.** Each character and system rolls from its own stream (`SimRandom.Fork`).
- **Event log.** `EventLog` records what happened, to whom, when, where and why (`Cause`, `CausedBy`). The
  after-action report (WP-6) will be built only from this log.
- **Behaviours.** Agents ask their `IBehaviour` what to do whenever they are idle. WP-2 has scripted behaviours
  (route, wander, idle). WP-4 adds the crew's utility-based decision making driven by plan objectives.
- **Doors and locks.** Locked doors carry an abstract lock tier (1–2). Routes treat them as closed unless the
  character's lock skill reaches the tier; the timed "work the lock" interaction arrives in WP-4.

## Planning (WP-3)

- `ObjectiveDef` (mission data): title, place, work time, skill requirement (hard = abstract lock tier, soft =
  slower when weaker), door it opens, mission dependencies, "same person as" rule, main goal flag.
- `Plan` (player): who does what, priority order, extra "waits for" links, optional earliest start time.
- `ObjectiveTracker` (runtime): an objective starts only when all it waits for is done and its time has come;
  completing one opens doors and logs "X can now go ahead" with a cause link.
- `PlanBehaviour` (crew): works through my objectives in priority order: walk, wait, work, next.
- `PlanValidator`: plain-language checks plus a dry run; the dry run decides "Ready". `AutoAssign` = "Fill in a basic plan".
- The mission ends with **Success** when all main goals are done, or **Stalled** when no crew member has moved,
  worked or waited for a set time for 30 game seconds.

## Security, reactions and complications (WP-4)

- `SecuritySystem`: twice per game second, every observer (guests, Sal, the watchman) who can see a crew member
  adds **Attention**: more when the crew member looks out of place (staff-only rooms, working a lock, carrying the
  ledger), when the observer is alert and close, and when the club is already wary; less for composed crew.
  Full Attention = **spotted** → club Alert Calm → Wary → Alarmed (calms down after 90 s without trouble).
  When Alarmed, the watchman detains a crew member he reaches (no violence, D3). Also: lookout radio warnings
  (2 s delay, D4 channel), distraction windows, hiding-spot search.
- `GuardBehaviour`: patrol, investigate a reported spot, search a few nearby spots, hold a detained crew member.
- `PlanBehaviour` reactions: when danger is near, choose by traits: keep going, duck out of sight and return to the
  work, or slip away. Crew wait out of sight when the next objective cannot start yet.
- `Complications`: 1–3 of the mission's five possible surprises, timed by the night's seed, announced in the log.
- `SimOptions.LogicOnly` (no surprises, nobody notices) is used by the plan checks only.

## Orders and plan B (WP-5)

- `OrderSystem`: the player's orders are queued with the tick they were given, sent at the next tick, travel
  through the channel (radio via the lookout: 3 s, else word of mouth: 20 s) and are delivered to the crew, who may
  refuse in character. Plan B cards (`Contingency`, part of the `Plan`) are checked every tick and fire once.
- `PlanBehaviour` order handlers: wait (hold, optionally timed), carry on (resume, ignore danger for 20 s), skip
  (drop the current objective), do next (priority to the top), leave (call it off: nearest way out).
- `Simulation(..., replayOrders)` replays a night exactly, orders included.

## After-action report (WP-6)

- `NightRecorder` (attached to every simulation) records each crew member's state per tick as timeline segments,
  and their peak attention. It only observes.
- `AfterActionReport.Build(sim)`: objectives (done / did not happen / not in the plan), the story of the night,
  changes from the plan (orders, plan B, dropped objectives), crew scorecards, money, consequences, lessons, timeline
  segments and marks. Every line lists the event ids it was written from.
- Godot `ReportView` + `TimelineView`: the report screen; clicking a mark replays the night from just before it.

## Folders

| Path | Contents |
| --- | --- |
| `src/Planner.Sim` | Simulation library |
| `src/Planner.Sim/Data/Maps` | Map files (generated by `tools/make_marina_map.py`) |
| `src/Planner.Sim/Data/Missions` | Mission setup files |
| `tests/Planner.Sim.Tests` | Test runner: `dotnet run -c Release --project tests/Planner.Sim.Tests` |
| `game/` | Godot project (`project.godot`, `ThePlanner.csproj`, `scripts/`) |
| `.github/workflows/build.yml` | Tests + Windows build + release on every push to `main` |
| `docs/` | Project documentation and package reports |
