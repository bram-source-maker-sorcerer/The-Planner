# Decisions log

Approved decisions take precedence over earlier proposals. Never silently removed or redefined.

## Director decisions (vision document)

| ID | Decision |
| --- | --- |
| TP-01 | Detailed 2D execution environments combined with blueprint-based planning |
| TP-02 | A fictional city (San Corvo) in 1979 |
| TP-03 | Objective dependencies combined with optional timing |
| TP-04 | Contextual high-level instructions during autonomous execution |
| TP-05 | A persistent organization with an optional campaign |
| TP-06 | A persistent management base with expandable facilities |

## Director decisions (TA-01, 16 Dec 2026)

| ID | Decision |
| --- | --- |
| D1 | Execution camera: 3/4 top-down diorama on the same map as the blueprint |
| D2 | Placeholder art (code-drawn, final palette) until the fun gate; art pipeline chosen at M5 |
| D3 | No weapons or injuries; crew can be spotted, detained (unavailable for a while) or flee; missions can partly succeed |
| D4 | Orders travel through a channel (radio, lookout, line of sight), arrive with a short delay, and crew traits affect how they are followed; no fixed limit. Channel quality also depends on planning setup choices and, later, HQ-unlocked equipment |
| D5 | No dry run on the planning screen: no predicted outcome or finish time is shown. Logic checks (contradictions in the plan itself) remain (16 Dec 2026) |
| D6 | Lou becomes the getaway boat skipper: he brings the boat in on the signal; the ledger cannot leave without him (16 Dec 2026) |
| D8 | Difficulty target: a sensible (basic) plan succeeds about 2 nights in 3 (16 Dec 2026) |
| D9 | Crew only lose their nerve and leave the job when the club is Alarmed, never just from being watched (16 Dec 2026) |
| D10 | Without a radio post, orders keep travelling by word of mouth in about 20 seconds (16 Dec 2026) |
| D11 | After-action report centres on a visual timeline, the story of the night and crew scorecards; the vision's required "lessons for future missions" stay as a short section (16 Dec 2026) |
| D7 | Linking objectives (list on each card vs drawing arrows on the blueprint): decided after the Director plays Build 4 |
| — | Engine Godot 4.8 (.NET) with C#; repository `bram-source-maker-sorcerer/The-Planner`; local copy in Documents\The Planner (16 Dec 2026) |
| — | M0 + M1 authorised (16 Dec 2026): "Proceed with the first work packages" |
| — | Working model (16 Dec 2026): builds proceed with only the Director's approval; feedback is asked from the Director directly; ChatGPT only for an independent review when the Director asks |

## Technical decisions (Claude, technical lead)

| ID | Date | Decision | Why |
| --- | --- | --- | --- |
| T-01 | 2026-12-16 | Godot 4.8-stable .NET + .NET 10 SDK (`global.json`), renderer GL Compatibility | Same stack as the Director's other project; GL Compatibility runs on any PC and in automated screenshot checks |
| T-02 | 2026-12-16 | Engine-free simulation library `Planner.Sim`; Godot project `game/` only draws and passes input | Rules testable in milliseconds; art can change freely |
| T-03 | 2026-12-16 | Fixed 10 ticks per game second; integer positions (1 tile = 1000 units) | Identical results on every machine and at every speed |
| T-04 | 2026-12-16 | PCG32 random numbers with one independent stream per character/system (`Fork`) | A new roll in one system never changes another system's luck |
| T-05 | 2026-12-16 | Event log with cause text and cause links is the single source of truth for the after-action report | Report can never disagree with what happened |
| T-06 | 2026-12-16 | Grid A* (straight 10 / diagonal 14), no corner cutting, doorways only crossed straight, fixed tie-break order | Predictable, readable routes |
| T-07 | 2026-12-16 | Mission maps and missions are data files embedded in `Planner.Sim` (JSON) | New content without code changes; no file-path issues in exported builds |
| T-08 | 2026-12-16 | Self-contained test runner (no NuGet packages) | Runs anywhere the SDK is installed, including the development cloud workspace |
| T-09 | 2026-12-16 | Windows builds produced by GitHub Actions and published as GitHub releases "Build N" | The development workspace cannot download Windows runtime packages; CI can |
| T-11 | 2026-12-16 | `game/ThePlanner.sln` kept in the repository; CI fails if the exported build lacks its C# code folder | Godot's C# export needs a solution file next to the project; Build 1 was published without code and would not start |
| T-12 | 2026-12-16 | Objectives are mission data; the player's plan holds assignments, priority order, extra "waits for" links and optional start times | Plans stay readable and need no programming (vision §7) |
| T-13 | 2026-12-16 | Plan check = plain-language checks + a full dry run of the mission; the dry run decides "Ready" | The verdict always matches what will happen (500-plan test: 0 mismatches) |
| T-14 | 2026-12-16 | Crew assigned beyond a required skill stay put instead of pretending; weaker soft skills make work slower | Unsuitable crew choices show up as understandable outcomes (vision §10) |
| T-15 | 2026-12-16 | "Start anyway" is allowed with problems | Learning from failure is part of the game (vision §2, §16) |
| T-16 | 2026-12-16 | D5 implemented as a hidden logic-only check (no surprises, nobody notices anything) used only to tell plan contradictions apart; no outcome or time shown | Keeps plain-language plan checks without predicting the night |
| T-17 | 2026-12-16 | Security model: Attention (0–100%) per crew member from observers who can see them (line of sight or a watched room), scaled by how out of place they look, the observer's awareness, distance and the crew member's composure; full Attention = spotted; club Alert Calm → Wary → Alarmed; only when Alarmed can the watchman detain | Abstract, readable, low violence (D3) |
| T-18 | 2026-12-16 | Crew reactions scored from traits (daring keeps going, composure lies low and ducks out of sight, low nerve slips away), with a small seeded random element | Different characters act differently under the same conditions (vision §9) |
| T-19 | 2026-12-16 | Five complications, 1–3 per night, drawn from the night's seed, announced in the feed the moment they happen | Understandable randomness (vision §17) |
| T-20 | 2026-12-16 | Every "Start the job" is a new night (new seed); "Watch again" replays the same night exactly | Replays stay exact; retries meet new surprises |
| T-21 | 2026-12-16 | Orders: Wait (optionally timed), Carry on, Skip this task, Do next, Plan B, Call it off; to one crew member or everyone | The high-level instruction set from vision §11 |
| T-22 | 2026-12-16 | Channel (D4): radio via the lookout at his post = 3 s; otherwise word of mouth = 20 s. Very daring crew may ignore "wait"; timid crew may not dare "carry on" while hiding | Orders matter but never puppet the crew |
| T-23 | 2026-12-16 | Plan B cards: up to 3; triggers club alarmed / someone (or a named crew member) caught / objective not done by a time; responses call it off / everyone lies low a minute / someone takes over an objective; fire once, automatically or on order | Abstract contingency conditions without programming (vision §7) |
| T-24 | 2026-12-16 | Every order is recorded with its tick; "Watch again" replays the night including the orders | Exact replays for learning and for the after-action report |
| T-25 | 2026-12-16 | The report is built only from the event log, the objective tracker and a tick-by-tick recorder; every line carries the ids of its source events | Vision §16 and risk 6: the report can be checked against the night |
| T-26 | 2026-12-16 | Fictional money: ledger $30,000; expenses $2,000; $5,000 per crew member caught. Reputation and unavailability are reported now and take effect with the organization (M3) | Vision §16 financial results and consequences, without building M3 early |
| T-27 | 2026-12-16 | "Jump to a moment": clicking a timeline mark replays the same night (same orders) and pauses 5 s before that moment | Learning from results (vision §16) |
| T-10 | 2026-12-16 | Pause and speed are viewing controls and are not written to the mission event log; orders (WP-5) will be | Keeps "same plan + seed = same mission" true at every speed |
