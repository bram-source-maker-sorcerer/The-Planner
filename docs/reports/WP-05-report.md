# Report: WP-5 (orders and plan B)

- **Authorised:** Bram, 16 Dec 2026 ("Yes, start WP-5 now"), with decisions D8 (a sensible plan succeeds about 2
  nights in 3) and D9 (crew only leave the job when the club is alarmed).
- **Model:** Claude Opus 5.5.
- **Result:** complete; 55 of 55 tests pass.

## What changed for you

- **Orders during the job.** Pick who (everyone or one crew member) and give a high-level order: **Wait**, **Carry
  on**, **Skip this task**, **Do next…**, **Plan B…**, **Call it off**. You never steer anyone's steps: the crew carry
  out your decision themselves (vision §11).
- **The channel matters (D4).** With Teddy at the radio post, orders arrive in about 3 seconds. Without a lookout
  they travel by word of mouth and take about 20 seconds. The orders bar always shows which applies.
- **In character.** Daring Lou sometimes ignores an order to wait (35 of 200 nights in testing); cautious Teddy
  never does. A nervous crew member hiding from the watchman may not dare to carry on straight away.
- **Plan B cards.** On the planning screen you can prepare up to three "If … then …" cards: if the club becomes
  alarmed / someone is caught / an objective is not done by a time, then call it off / everyone lies low for a
  minute / someone else takes over an objective. They fire by themselves, or when you choose them during the job.
- **Calling it off** sends everyone to the nearest way out (Lou leaves on the boat); the night ends as "called off".
- **Watch again** replays the night exactly, including your orders.
- **D9:** crew now only lose their nerve and leave when the club is alarmed. The balance is unchanged: the basic plan
  succeeds 132 of 200 nights (D8: about 2 in 3).

![Plan B fires](img/wp5-plan-b-fires.png)
*A careless plan (no lookout): the club becomes alarmed, plan B calls it off, but the order goes by word of mouth and arrives too late for Dutch.*

![Plan B cards](img/wp5-plan-b-cards.png)
*The plan B editor at the bottom of the plan: one card made, a second being composed.*

![Called off](img/wp5-called-off.png)
*The same night a little later: three crew members got away, Dutch was caught; "called off" is the result.*

## Vision risk 5 (intervention meaningful without undermining autonomy)

Orders change outcomes (plan B turned 45 of 60 alarmed nights into a call-off with most of the crew safe),
but they pass through a channel with a delay and the crew can refuse in character. You decide; they act.

## Limits and next

- The report after the job is still only the banner and the feed. **WP-6** adds the after-action report:
  timeline, what went to plan and what didn't, causes, crew performance, lessons, and replay viewing.
- Without a lookout, calling it off often arrives too late for whoever is in trouble. That is intended (D4), but
  tell me if it feels harsh (KI-13).
