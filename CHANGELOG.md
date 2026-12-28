# Changelog

All notable changes to Game Randomiser are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [1.2.0] - 2026-12-28

### Added
- **Custom entries.** *Add custom* puts any name on the selected wheel, even if it isn't in your library. Custom entries spin, win and appear in history like games, and stay on every kind of wheel, including strict ones, until you remove them.
- **Rename on a wheel.** Tick one entry and choose *Rename selected* to change its name on that wheel only. A renamed game keeps its artwork, Launch and Install, and your library isn't changed. Leave the name empty to go back to the library name. It also fixes typos in custom entries.

### Upgrade notes
- Your wheels, history and settings are kept, and nothing behaves differently until you add a custom entry or rename something.
- The data file is upgraded to a new format on first launch. A copy of the old file is saved next to it first.
- If you go back to 1.1, it backs up the newer file but drops custom entries and new names from your wheels.

## [1.1.0] - 2026-10-04

### Added
- **Dynamic wheels.** A wheel created from criteria can now keep itself in sync with your library. Choose a policy when creating the wheel, or later under Wheels → Updates:
  - *Snapshot (update manually)*: the default, and how every wheel behaved in 1.0.
  - *Keep in sync (strict)*: always exactly the games that match.
  - *Keep in sync + pinned games*: matching games, plus games you add or pin yourself.
- Pin and unpin games on a dynamic wheel, and restore games you removed from it.
- An "auto" badge on dynamic wheels and a refresh status showing when the wheel was last checked.
- **Reroll protection** (off by default), in Settings → Reroll protection:
  - Skip the previous winner or the last 1–10 winners.
  - Limit rerolls to 1–10 per pick, with an optional 1–60 minute cooldown.
  - Accept pick and Reset buttons, and a status line explaining why a spin is limited.
- A notification when your changes could not be saved, which clears itself once a save succeeds.

### Changed
- "Refresh from criteria" now fully reconciles dynamic wheels. Snapshot wheels still only gain newly matching games.
- Library changes are grouped into a single refresh that runs in the background, so large libraries and bulk imports no longer risk stalling the interface.
- A wheel never changes while it is spinning; pending updates are applied when the spin finishes.
- Error messages say what happened and what to do, without technical details. Full details go to Playnite's `extensions.log`.
- Unchanged data is no longer rewritten to disk.

### Fixed
- A corrupt or unreadable data file is backed up before anything is written, and the previous backup is used if it is readable.
- A failed save no longer loses the change: it stays in memory and is retried on your next change.
- A refresh that fails keeps the wheel's last good list and marks it as possibly out of date, instead of emptying it.

### Upgrade notes
- Your wheels, history and settings are kept. Existing wheels become Snapshot wheels and reroll protection is off, so nothing behaves differently until you opt in.
- The data file is upgraded to a new format on first launch. A copy of the old file is saved next to it first.
- The criteria of an existing wheel cannot be edited yet; only its update policy can be changed.

### Development
- Added a packaging script (`build/pack.ps1`) that validates and builds the `.pext`.
- Added GitHub Actions CI: build, unit tests, UI integration harness, packaging, and a draft release on version tags.

## [1.0.0] - 2026-09-27

- Initial release.

[1.2.0]: https://github.com/Kyerstorm/Playnite-Game-Randomiser/compare/v1.1.0...v1.2.0
[1.1.0]: https://github.com/Kyerstorm/Playnite-Game-Randomiser/compare/v1.0.0...v1.1.0
[1.0.0]: https://github.com/Kyerstorm/Playnite-Game-Randomiser/releases/tag/v1.0.0
