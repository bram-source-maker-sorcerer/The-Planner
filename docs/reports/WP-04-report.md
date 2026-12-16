# Report: WP-4 (the night fights back)

- **Authorised:** Bram, 16 Dec 2026 ("Yes, start WP-4 now"), with decisions D5 (no dry run), D6 (Lou is the boat
  skipper) and D7 (linking method decided after playing).
- **Model:** Claude Opus 5.5.
- **Result:** complete; 45 of 45 tests pass.

## What changed for you

The mission now pushes back. Guests, Sal the bartender and the night watchman notice crew members who look out
of place. Too much **Attention** and someone is **spotted**; the club goes from **Calm** to **Wary** to
**Alarmed**, and when alarmed the watchman can stop a crew member (no violence: they are simply held).

- **Your plan choices matter:** Rosa distracting Sal keeps the service corridor unwatched for a while; Teddy as
  lookout radios warnings so the others can duck out of sight in time.
- **The crew act in character:** daring Lou presses on, Dutch ducks out of sight and goes back to the lock once it
  is clear, and someone with low nerve may slip away.
- **Surprises:** 1 to 3 per night (wandering guest, locked door, changed patrol, early fireworks, late boat), each
  announced in the feed with "!".
- **Lou** now brings the boat in when Teddy signals (D6). The ledger cannot leave without him.
- **No dry run** on the planning screen (D5): the checks still explain contradictions in your plan, but they no
  longer predict the night.
- **Outcomes:** clean success, success at a cost (someone caught), failed, or stuck.
- Each **Start the job** is a new night; **Watch again** replays the same night exactly.

![Lying low](img/wp4-lying-low.png)
*Dutch ducks out of sight as the watchman comes down the corridor; a wandering guest is close by. The bar under his name is Attention.*

![Failed night](img/wp4-failed-night.png)
*A failed night: Dutch was spotted twice, the club became alarmed and the watchman held him. Every step is explained.*

![Planning](img/wp4-planning.png)
*Planning screen: the same plan tools, now with plain-language logic checks only.*

## Balance measured over 200 nights each

| Plan | Clean success | Failed |
| --- | --- | --- |
| Basic plan ("Fill in a basic plan") | 132 (66%) | 68 |
| Careless plan (no lookout, no distraction) | 7 (4%) | 193 |

A good plan usually works but can still go wrong. A careless one almost never works. This is a first balance, to
be tuned with your playtests.

## Vision risks checked

- **3. Complications create interesting situations:** all five kinds occur in about 40% of nights each and are
  announced the moment they happen.
- **4. Behaviour stays understandable:** every spotting, detention, decision and dropped objective links back to
  what caused it (automated check over 60 nights).
- **Planning value (vision §17):** careful planning clearly beats careless planning, yet the night still surprises.

## Fixed during the package

- Crew who were walking back to unfinished work forgot it when a door was locked in front of them (found by the
  300-night regression test, now covered).
- The lookout radioed himself and repeated warnings every few seconds; he now warns only exposed crew, once per approach.
- Crew lay low in plain sight; they now duck out of view and return to the job afterwards.

## Limits and next

You cannot yet give orders during the mission; that comes in **WP-5** (orders through the radio channel, plan B
cards). Guests passing the corridor cause most failed basic plans and you have no counter yet (WP-5/WP-7). Missions
average 4.3 game minutes against a 5–8 minute target. See `docs/KNOWN-ISSUES.md`.
