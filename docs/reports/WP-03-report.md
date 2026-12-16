# Report: WP-3 (objectives and the blueprint planning screen)

- **Authorised:** Bram, 16 Dec 2026 (builds proceed with the Director's approval only).
- **Model:** Claude Opus 5.5.
- **Result:** complete; 36 of 36 tests pass.

## What you can do now

The game opens on the **planning screen**: the clubhouse blueprint on the left and the plan on the right.

1. Press **Fill in a basic plan**, or choose **Who** for each objective yourself (basic level).
2. Change the order with **Up/Down**, or make an objective wait for another with **Waits for: + add…** (intermediate).
3. Set an earliest **Start** time, such as 21:06 (advanced).
4. Read the check box at the bottom. It says **Ready** or lists the problems in plain words, and shows a dry run:
   "the job is done by 21:02".
5. Press **Start the job** to watch the crew carry it out. **Back to the plan** returns with your plan kept.

![Planning](img/wp3-planning.png)
*Basic plan on the blueprint: numbered markers in crew colours, dashed arrows for fixed dependencies; objective 5 selected.*

![Execution](img/wp3-execution.png)
*21:01:15: Dutch works the office lock, Rosa and Teddy have done their parts; "The Job" panel tracks every objective.*

![Job done](img/wp3-job-done.png)
*21:02:30: Dutch reaches the boat with the ledger; the banner offers back to the plan, watch again, or keep watching.*

## Examples of plan feedback

- "Teddy cannot do "Open the office door": it needs Locks 7 and Teddy has 2."
- ""Bring the ledger to the boat" must be done by whoever does "Take the Harbour Ledger" (Dutch), not Lou."
- "Dutch would wait at "Take the Harbour Ledger" for "Open the office door", which is Dutch's own later task.
  Move "Open the office door" higher in the order."
- "Lou is not ideal for "Distract the bartender" (Social 6, Lou has 5): it will take about 44 s instead of 40 s."

## Checks

- **Vision risk 2 (crew understand dependencies):** 500 random plans were run to the end. Crew never started an
  objective too early, twice, or without being assigned. Every run finished as success or a detected stall,
  with no silent hangs, and the plan check's verdict matched the real outcome in all 500.
- The dry run predicts the real mission to the tick, because nothing unexpected happens yet.

## Limits of this stage

There is no tension yet: crew ignore guards and guests, and distracting the bartender or keeping watch has no
effect. The basic plan takes about 2.5 game minutes, against a 5 to 8 minute target. All of this is WP-4.
See `docs/KNOWN-ISSUES.md`.

## Next

WP-4: crew decisions driven by traits, Attention (guests and staff noticing), patrol reactions, timed lock work,
and the first complications. Recommended model: Opus 5.5, High.
