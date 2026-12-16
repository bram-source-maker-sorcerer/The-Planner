# Report: WP-6 (the after-action report)

- **Authorised:** Bram, 16 Dec 2026 ("Yes, start WP-6 now"), with decisions D10 (keep 20 s word-of-mouth orders)
  and D11 (report = visual timeline, story of the night, crew scorecards; plus the short lessons the vision requires).
- **Model:** Claude Opus 5.5.
- **Result:** complete; 60 of 60 tests pass.

## What changed for you

When a night ends, **See the report** opens the after-action report:

- **Timeline:** one lane per crew member showing moving, working, waiting, lying low, blocked, done, leaving and
  caught, plus a lane for the club's events (surprises, alarm, plan B, your orders). Hover a mark to read it,
  click it to **replay the night from just before that moment**.
- **The story of the night:** the key moments in order, with the reason for each spotting or detention.
- **The crew:** a scorecard per person: tasks done, time working, waiting and hiding, peak attention, times
  spotted, warnings heard, orders followed or ignored, and how their night ended.
- **The plan:** which objectives happened, which did not, and why.
- **Changes from the plan, money, consequences and lessons:** all drawn from what happened that night.

![Report after a failed night](img/wp6-report-failed.png)
*A failed night: Dutch's lane shows him working, lying low, then caught at the end; the story explains each step.*

![Report after a clean night](img/wp6-report-success.png)
*A clean night: Dutch lay low twice (teal) but finished every task; the money and reputation results follow.*

## Vision risk 6 (the report accurately explains what was simulated)

The report is written only from the simulation's own record. Every line carries the ids of the events it came
from: over 120 varied nights, all 2,569 lines were checked against the log automatically, along with the
timeline, scorecards and money. The same night always produces the same report.

## Limits and next

- Money, reputation and "unavailable for a while" are reported but do not carry over yet (the organization
  arrives in M3).
- **WP-7** is the last package of PT-1: a playtest build, tuning with your feedback, and the PT-1 report that
  prepares the fun gate (G1).
