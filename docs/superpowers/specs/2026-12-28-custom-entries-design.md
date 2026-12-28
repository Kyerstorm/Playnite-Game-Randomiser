# Custom entries and nicknames: design

Status: awaiting approval. "Decided" items came from the project owner. "Proposed" items are the author's calls and open to correction.

## Why

Wheels can only hold games in the Playnite library, shown under their library names. Two things are missing:

- Putting something on a wheel that isn't in the library.
- Showing something on a wheel under a different name.

## Delivery: one feature at a time

Decided: the features are built separately, with a stop for the owner to verify each.

1. **Stage 1, Add custom.** Build, run the tests, package, then stop for the owner to check in Playnite.
2. **Stage 2, Rename on this wheel.** Starts only after the owner confirms Stage 1.

## Stage 1: Add custom

### Behaviour

Decided:

- A custom entry is a bare name: no artwork, links or launch options.
- An "Add custom" button adds it to the selected wheel only.
- It works on every wheel type, including "Keep in sync (strict)". Criteria control library games only; custom entries stay until the user removes them.

Proposed:

- The button sits beside "Add games" on the Wheels tab and on the empty-wheel screen. It opens Playnite's standard text prompt.
- Names are trimmed. Blank names, names over 100 characters, and names matching another custom entry on the same wheel (ignoring case) are refused with a clear message. Matching a library game's name is allowed.
- Every entry, custom or not, has the same chance of winning. Reroll protection applies as normal.
- The winner card, the Wheels tab badge and history say "Custom entry". Launch, Install and View details are hidden. Auto-launch does nothing.
- Undo after removing a winning custom entry restores it with the same name.
- Alphabetical and random order work normally. In Library order, custom entries go last.
- Duplicating a wheel copies its custom entries. Clearing a wheel removes them.
- Removing a custom entry from an automatic wheel deletes it. It does not count as a "removed game" to restore.
- The strict-policy confirmation says that custom entries are kept.

### Data

- `RandomiserWheel.CustomEntries`: a list of `{ Id, Name }`. The id also appears in `GameIds`, which remains the single source of wheel order.
- `SpinHistoryEntry.IsCustom`, so history is labelled correctly after an entry is removed.
- `GameInfo.IsCustom`, in memory only.
- Schema version 2 becomes 3. The migration adds an empty list to each wheel; existing wheels behave as before.
- The sanitizer drops entries with an empty id, blank name or duplicate id, and keeps `CustomEntries` and `GameIds` consistent.
- Downgrading: version 1.1 backs up the newer file, then drops custom entries from its wheels.

### Code areas

- `WheelService`: resolve an id against the wheel's custom entries first, then the library. Every current catalog check on a wheel's members uses this: ordering, resolving entries, adding and startup cleanup. **Startup cleanup currently deletes any id not in the library, so this is the critical change.**
- `MembershipReconciler` and `WheelCapture`: carry custom entries into the background refresh and always keep them, under every policy. They are never turned into pins.
- `RefreshCoordinator`: its "library returned no games" safeguard should count library games only, so a wheel holding only custom entries is not reported as failed.
- `PinGames`: ignores custom entries, which already stay on the wheel.
- UI: `SidebarView.xaml`, `SidebarViewModel` (winner, undo, history) and `SidebarViewModel.Manage.cs`.

### Tests

Written before the code:

- Custom entries survive startup cleanup and a save and reload.
- A v2 file migrates with its wheels unchanged.
- Custom entries survive a refresh under each of the three policies, including strict.
- Blank, overlong and duplicate names are refused.
- Remove then undo restores the same id and name.
- Duplicate, clear and each sort order behave as described.
- Deleting or hiding library games leaves custom entries alone.

### Owner checks in Playnite

1. Add a custom entry to a normal wheel, restart Playnite, and confirm it is still there.
2. Spin until it wins. Check the card, then Remove and Undo.
3. Add one to a strict wheel, choose "Refresh from criteria", and confirm it stays.
4. Check its label in history.

## Stage 2: Rename on this wheel

### Behaviour

Decided:

- A library game can be shown under another name and is still the real game: it keeps its cover, Launch and Install.

Proposed:

- A "Rename" button on the Wheels tab, enabled when exactly one entry is ticked.
- It applies to that wheel only and never changes the Playnite library.
- Clearing a library game's nickname restores its library name. A custom entry must always have a name.
- The nickname is used on the wheel, winner card, history and in alphabetical sorting. The library name appears as a tooltip on the Wheels tab, and search there matches either name.
- A nickname is remembered if the game leaves the wheel and returns. It is forgotten when the game is deleted from the library.
- Duplicating a wheel copies its nicknames.

### Data

- `RandomiserWheel.Nicknames`: a map of game id to name, empty by default. It is optional, so files saved by Stage 1 load without another schema change.
- Kept separate from `CustomEntries` because the rules differ when a game is not found: a custom entry stays, a renamed library game must still be cleaned up.

### Tests

- A nickname changes the display name and sort position but not the id, cover or install state.
- Clearing it restores the library name.
- It survives a refresh, a save and reload, and leaving and rejoining the wheel.
- It is forgotten when the game is deleted from the library.
- Renaming a custom entry applies the same name rules as adding one.

### Owner checks in Playnite

1. Rename a library game, spin until it wins, and launch it from the card.
2. Confirm the library name is unchanged in Playnite and on other wheels.
3. Clear the nickname and confirm the original name returns.
4. Fix a typo in a custom entry.

## Approaches considered

| Approach | Trade-off | Outcome |
|---|---|---|
| Each wheel stores its own custom entries and nicknames | Undo must restore the removed name | Chosen: matches "this wheel only" |
| Shared list of custom entries, nicknames per wheel | Reusable, but renaming an entry on one wheel changes it on others | Rejected |
| One map of names per wheel for both | Smallest, but a deleted renamed game would look like a custom entry | Rejected |
| Placeholder or hidden Playnite games | Changes the user's library, and hidden games are barred from wheels | Rejected |

## Out of scope

Custom artwork, links, bulk paste, converting a custom entry to a library game, custom entries in the wheel creation window, and renaming across all wheels.

## Constraints

- .NET Framework 4.6.2, C#, and no new dependencies.
- Rules live in `GameRandomiser.Core` with tests. The plugin project gains only UI and wiring.
- The text prompt uses `Dialogs.SelectString`, already used for renaming wheels. Any other Playnite member must be checked against the SDK first.
- README and changelog are updated with each stage. The version number and release are separate decisions.
