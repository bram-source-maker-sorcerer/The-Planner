# Working on The Planner

- Bram is Game Director (no programming experience): explain in plain language, use visuals where practical.
  Only Bram approves. Ask Bram directly for feedback (short multiple-choice questionnaires suit him best).
  Write a ChatGPT prompt only when Bram asks for an independent review.
- Read `docs/VISION.md` and `docs/DECISIONS.md` before changing gameplay. Never silently remove or redefine an
  approved feature; record deferrals in `docs/DEFERRED.md`.
- Escalate decisions that change gameplay, scope, visual direction or long-term maintainability. Make routine
  technical decisions yourself and log them in `docs/DECISIONS.md` (T-xx).
- Within an authorised milestone, run work packages back to back. Each package ends with: tests passing,
  `docs/STATUS.md`, `docs/TESTING.md`, `docs/KNOWN-ISSUES.md` updated, a report in `docs/reports/` with up to
  3 screenshots, a push to `main` (CI builds the Windows release), and a copy to Bram's Documents\The Planner.
- Rules live in `src/Planner.Sim` and must never reference Godot. Keep everything deterministic: integer
  positions, `SimRandom` streams, no `DateTime.Now`, no `string.GetHashCode`, no unordered iteration that affects outcomes.
- Theme: fictional, abstract, low violence (D3). No realistic criminal techniques.
