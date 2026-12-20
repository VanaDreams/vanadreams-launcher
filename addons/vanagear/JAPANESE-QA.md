# VG-4 Japanese display review

**Pending in game.** Record the addon revision, client
language, Ashita resource language, UI scale and window size with each result.

- [ ] On English and Japanese clients, run `/vg language auto`, then `/vg language`.
  Auto follows Ashita's resource setting. Test `/vg language ja` and `/vg language en`
  separately. Restore the original preference after testing.
- [ ] Open `/vg` at 720 × 480 and at your usual size. Check every tab and tooltip for
  missing glyphs, clipping, overlap and unexpected English. Item and spell names follow
  the game resources.
- [ ] In 設定, check all damage choices and the full 待機時 → 通常 description on a
  job with Refresh. Confirm clicking the translated option selects the intended mode.
  Restore the original mode.
- [ ] In マイコマンド, read the wrapped wait, then, burst and Lua instructions.
  Run a harmless saved command. Check 使い方 and 装備セット against its behavior.
- [ ] Reload the addon. Verify the preference persisted and saved sets and command
  text stayed intact. Check long chat output for broken characters.
