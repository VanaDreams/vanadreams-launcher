# VanaGear release checklist (VG-16)

Copy this checklist into each release PR. Record the candidate version, launcher commit,
paired server commit, tester and date. Leave outstanding checks open.

Run commands in Windows PowerShell from the launcher repository root. Use Python 3.10+
with lupa, fontTools and the [server codegen dependencies](README.md#updating-the-equipment-data).
Set `$env:VANAGEAR_SERVER_ROOT` to the matching server checkout.

- [ ] Include each applicable Seeder code in the PR title, for example `VG-16 VanaGear release checklist`.
- [ ] Compare the candidate version with the last published release. For a new version,
  run `python tools/bump_vanagear.py <version> "<release title>"` with actual values once
  per release. Fill in the new changelog bullet with the changes players will see.
- [ ] Run `python addons/vanagear/tests/versions.py`. Confirm the new version matches in
  `addons/vanagear/vanagear.lua`, `catalog.json`, `launcher/VanadreamsLauncher/assets/catalog.json`
  and the newest heading in `addons/vanagear/CHANGELOG.md`.
- [ ] Run `python addons/vanagear/tests/golden.py`. Review changed jobs, sets and slots.
  Fix unexpected picks. Only for intended changes, run `python addons/vanagear/tests/golden.py --update`,
  review the resulting files and include them in the PR. Review the full PR diff under
  `addons/vanagear/tests/golden/` even if the local test passes. Record reasons or “no changes”.
- [ ] Add a player-facing entry first in the `items` array of `news.json`. Include `date`
  (YYYY-MM-DD), `by`, `title` and `body`. Mention the version and any required player action.
  Validate with `python -m json.tool news.json > $null` and check for exit code zero.
- [ ] Run `python addons/vanagear/tests/run_all.py` on Windows against the final candidate.
  Attach the summary, confirm zero failures and check for skipped tests.
- [ ] Smoke-test the candidate in Ashita with a backed-up character profile. Load the addon,
  open all four tabs, edit and undo a slot, execute a saved command, switch jobs and zone.
  Check actual equipped items after each change and verify settings survive a reload.
  For UI changes, check both `/vg language en` and `/vg language ja`, then restore the
  previous setting. Record the job, client resolution, results and any remaining issues.
