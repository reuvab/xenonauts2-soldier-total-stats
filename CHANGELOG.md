# Changelog

## 1.0.2 — 2026-12-31

- Support the experimental 8.x versions of the game, where the TOT column did not appear.
  The same download still works on 7.29. Tested on 7.29.0 and 8.5.0.
- Fix the TOT colours, which now run from red (lowest) to green (highest) as intended. Before,
  Manage and the dropship picker showed every total in the same yellow, and Recruit copied the
  colour of another column.
- If a future game update changes one soldier screen, only that screen loses its TOT column
  instead of the whole mod being turned off.
- `SoldierTotalStats.log` now records the game version and what is missing when a screen
  cannot be extended.

## 1.0.1 — 2026-11-26

- Fix a crash when opening the Soldiers screen on game version 7.29, whose TextMeshPro
  no longer has `TextWrappingModes`.

## 1.0.0 — 2026-11-12

First public release.

- TOT column (Health + Time Units + Accuracy + Strength + Reflexes + Bravery) on the
  Soldiers > Manage and Recruit screens and in the dropship soldier picker.
- Click the header to sort by total; click again to reverse.
- Totals coloured red to green relative to the soldiers on the same screen.
- Stat columns are narrowed slightly so the extra column fits and every column stays aligned.
- Declared incompatible with Soldier Total Column, which covers the same screens.
