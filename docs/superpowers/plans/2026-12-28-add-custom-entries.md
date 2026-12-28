# Add Custom Entries (Stage 1) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the user add a bare name to the selected wheel, without a matching game in the Playnite library.

**Architecture:** Each wheel stores its own `CustomEntries` (`Id` + `Name`), and the id also sits in `GameIds`, so ordering, spinning, history and reroll protection work unchanged. `WheelService` resolves a member against the wheel's custom entries first, then the library. The background refresh receives a copy of the custom entries and always keeps them.

**Tech Stack:** C#, .NET Framework 4.6.2, WPF, PlayniteSDK, Newtonsoft.Json, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-28-custom-entries-design.md` (Stage 1 only)

## Global Constraints

- Stage 1 only. **Do not start Stage 2 (Rename on this wheel) until the owner confirms Stage 1 in Playnite.**
- Target `net462`; no new dependencies.
- Rules live in `GameRandomiser.Core` with tests; the plugin project gains only UI and wiring.
- User-facing label: `Custom entry`. Button text: `Add custom`.
- Names: trimmed, 1 to 100 characters, unique among the same wheel's custom entries ignoring case. Matching a library game's name is allowed.
- Custom entries stay on every wheel type until the user removes them, including strict wheels.
- Do not change the extension version or `installer.yaml`; release is a separate decision.
- Load `playnite-development-core` and `playnite-generic-extensions` before touching the plugin project. Any Playnite member not already used in this repo must be checked against the SDK first.
- Work on branch `feature/custom-entries`. Commit locally; do not push.
- Baseline: 162 tests pass. Core test command: `dotnet test tests/GameRandomiser.Core.Tests`

## Review Focus

1. A name pasted with line breaks or tabs becomes one line, not a broken label (Task 1).
2. Adding an entry while a background refresh is running does not lose it (Task 3).
3. A custom entry with the same name as a library game on the wheel stays a separate entry (Task 2).
4. Undo after the same name has been added again shows a message and does not create a duplicate (Task 2).
5. A hand-edited file with a null list, or an entry missing from `GameIds`, loads without losing the entry (Task 1).

## File Structure

| File | Change |
|---|---|
| `src/GameRandomiser.Core/Models/CustomEntry.cs` | New: the saved type and its name rules |
| `src/GameRandomiser.Core/Models/RandomiserData.cs` | `CustomEntries`, `IsCustom` on history, schema version 3 |
| `src/GameRandomiser.Core/Models/GameInfo.cs` | `IsCustom` |
| `src/GameRandomiser.Core/Persistence/DataMigrator.cs`, `DataSanitizer.cs` | v2 to v3; repair |
| `src/GameRandomiser.Core/Services/WheelService.CustomEntries.cs` | New partial: add, restore, resolve |
| `src/GameRandomiser.Core/Services/WheelService.cs` | Made `partial`; use the resolver; remove, clear, duplicate, capture |
| `src/GameRandomiser.Core/Services/HistoryService.cs` | Record `IsCustom` |
| `src/GameRandomiser.Core/Services/MembershipReconciler.cs`, `RefreshCoordinator.cs` | Keep custom entries through a refresh |
| `src/GameRandomiser/UI/SidebarView.xaml`, `.xaml.cs`, `SidebarViewModel.cs`, `SidebarViewModel.Manage.cs` | Buttons, labels, undo |
| `tests/GameRandomiser.Core.Tests/CustomEntryTests.cs` | New: all core tests for this feature |
| `tools/VisualHarness/Program.cs`, `README.md`, `CHANGELOG.md` | UI checks and docs |

---

### Task 1: Save and load custom entries

**Files:**
- Create: `src/GameRandomiser.Core/Models/CustomEntry.cs`, `tests/GameRandomiser.Core.Tests/CustomEntryTests.cs`
- Modify: `RandomiserData.cs`, `GameInfo.cs`, `DataMigrator.cs`, `DataSanitizer.cs`

**Interfaces:**
- Produces, in `GameRandomiser.Core.Models`:
  - `class CustomEntry { const int MaxNameLength = 100; Guid Id; string Name; CustomEntry Clone(); GameInfo ToGameInfo(); static string CleanName(string name); }`
  - `RandomiserWheel.CustomEntries : List<CustomEntry>` (never null after load)
  - `RandomiserWheel.FindCustomEntry(Guid id) : CustomEntry` (null if none)
  - `SpinHistoryEntry.IsCustom : bool`, `GameInfo.IsCustom : bool`
  - `RandomiserData.CurrentSchemaVersion = 3`

- [ ] **Step 1: Create the branch.** Run: `git switch -c feature/custom-entries`

- [ ] **Step 2: Write the failing tests** in `CustomEntryTests.cs`, class `CustomEntryDataTests`

```csharp
[Theory]
[InlineData("  Catan  ", "Catan")]
[InlineData("Ticket\r\nto\tRide", "Ticket to Ride")]
[InlineData(null, "")]
public void CleanName_TrimsAndCollapsesWhitespace(string input, string expected) =>
    Assert.Equal(expected, CustomEntry.CleanName(input));

[Fact]
public void ToGameInfo_IsCustom_NotInstalled_AndLastInLibraryOrder()
{
    var entry = new CustomEntry { Id = Guid.NewGuid(), Name = "Catan" };
    var info = entry.ToGameInfo();
    Assert.Equal(entry.Id, info.Id);
    Assert.Equal("Catan", info.Name);
    Assert.True(info.IsCustom);
    Assert.False(info.IsInstalled);
    Assert.False(info.IsHidden);
    Assert.Equal(int.MaxValue, info.LibraryIndex);
}

[Fact]
public void RoundTrip_KeepsCustomEntriesAndHistoryFlag()
{
    using (var dir = new TempDirectory())
    {
        var id = Guid.NewGuid();
        var store = Build.FileStore(dir.File("data.json"));
        store.Save(new RandomiserData { Wheels = { new RandomiserWheel
        {
            Name = "Friday",
            GameIds = { id },
            CustomEntries = { new CustomEntry { Id = id, Name = "Catan" } },
            History = { new SpinHistoryEntry { GameId = id, GameName = "Catan", IsCustom = true } }
        } } });

        var wheel = store.Load().Data.Wheels.Single();
        Assert.Equal("Catan", wheel.FindCustomEntry(id).Name);
        Assert.Equal(new[] { id }, wheel.GameIds);
        Assert.True(wheel.History.Single().IsCustom);
    }
}

[Fact]
public void V2File_MigratesToV3_WithWheelsUnchanged()
{
    using (var dir = new TempDirectory())
    {
        var game = Guid.NewGuid();
        var path = dir.File("data.json");
        File.WriteAllText(path, $@"{{ ""SchemaVersion"": 2, ""Wheels"": [ {{ ""Name"": ""Old"", ""GameIds"": [ ""{game}"" ] }} ] }}");

        var result = Build.FileStore(path).Load();

        Assert.Null(result.Warning);
        Assert.Equal(3, result.Data.SchemaVersion);
        var wheel = Assert.Single(result.Data.Wheels);
        Assert.Equal(new[] { game }, wheel.GameIds);
        Assert.Empty(wheel.CustomEntries);
        Assert.NotEmpty(Directory.GetFiles(dir.Path, "data.pre-migration-v2-*.json"));
    }
}

[Fact]
public void Sanitizer_RepairsCustomEntries()
{
    var good = Guid.NewGuid();
    var orphan = Guid.NewGuid();
    var data = DataSanitizer.Sanitize(new RandomiserData { Wheels = {
        new RandomiserWheel { Name = "Null list", CustomEntries = null },
        new RandomiserWheel { Name = "Bad", GameIds = { good }, CustomEntries = {
            new CustomEntry { Id = good, Name = " Catan " },
            new CustomEntry { Id = good, Name = "Duplicate id" },
            new CustomEntry { Id = Guid.Empty, Name = "No id" },
            new CustomEntry { Id = Guid.NewGuid(), Name = "  " },
            null,
            new CustomEntry { Id = orphan, Name = "Orphan" } } } } });

    Assert.Empty(data.Wheels[0].CustomEntries);
    Assert.Equal(new[] { "Catan", "Orphan" }, data.Wheels[1].CustomEntries.Select(e => e.Name));
    Assert.Equal(new[] { good, orphan }, data.Wheels[1].GameIds); // an orphan rejoins the wheel
}
```

- [ ] **Step 3: Run** `dotnet test tests/GameRandomiser.Core.Tests`. Expected: build fails, `CustomEntry` not found.

- [ ] **Step 4: Implement the interfaces above.**
  - `CleanName`: null becomes `""`; any run of whitespace becomes one space; then trim.
  - Migration: register `AddStep(2, UpgradeV2ToV3)`, which adds an empty `CustomEntries` array to each wheel that lacks one.
  - Sanitizer: clean names with `CleanName`; drop null, empty-id, blank-name and duplicate-id entries (first wins); append ids missing from `GameIds`.

- [ ] **Step 5: Run** `dotnet test tests/GameRandomiser.Core.Tests`. Expected: all pass, including the existing v1 migration tests.

- [ ] **Step 6: Commit** the changed files: `feat: store custom entries on wheels (schema v3)`

---

### Task 2: Add, resolve, remove and undo

**Files:**
- Create: `src/GameRandomiser.Core/Services/WheelService.CustomEntries.cs`
- Modify: `WheelService.cs`, `HistoryService.cs`
- Test: `CustomEntryTests.cs`, class `CustomEntryWheelTests`

**Interfaces:**
- Consumes: Task 1 types.
- Produces, on `WheelService`:
  - `CustomEntry AddCustomEntry(Guid wheelId, string name)`: throws `ArgumentException` with a user-facing message if the name is refused
  - `void RestoreCustomEntry(Guid wheelId, Guid entryId, string name)`: same id and name rules; does nothing if that id is already on the wheel
  - `private GameInfo ResolveMember(RandomiserWheel wheel, Guid id)`: custom entry first, then `catalog.TryGet(id)`

Exact messages:

| Case | Message |
|---|---|
| Blank | `Please enter a name for the custom entry.` |
| Over 100 characters | `Custom entry names can be at most 100 characters.` |
| Duplicate | `This wheel already has a custom entry named "{name}".` |

- [ ] **Step 1: Write the failing tests.** The class has `private readonly FakeCatalog catalog = new FakeCatalog();`

```csharp
[Fact]
public void AddedEntry_IsResolved_AndSurvivesStartupCleanup()
{
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A");
    var entry = service.AddCustomEntry(wheel.Id, "  Catan ");

    Assert.Equal(0, service.CleanupInvalidEntries());
    var shown = Assert.Single(service.ResolveEntries(wheel.Id));
    Assert.Equal(entry.Id, shown.Id);
    Assert.Equal("Catan", shown.Name);
    Assert.True(shown.IsCustom);
}

[Fact]
public void RefusedNames_ExplainWhy_AndChangeNothing()
{
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A");
    service.AddCustomEntry(wheel.Id, "Catan");

    Assert.Equal("Please enter a name for the custom entry.",
        Assert.Throws<ArgumentException>(() => service.AddCustomEntry(wheel.Id, " \t ")).Message);
    Assert.Equal("Custom entry names can be at most 100 characters.",
        Assert.Throws<ArgumentException>(() => service.AddCustomEntry(wheel.Id, new string('x', 101))).Message);
    Assert.Equal("This wheel already has a custom entry named \"CATAN\".",
        Assert.Throws<ArgumentException>(() => service.AddCustomEntry(wheel.Id, "CATAN")).Message);
    Assert.Single(wheel.GameIds);

    service.AddCustomEntry(wheel.Id, new string('x', 100)); // the limit itself is allowed
}

[Fact]
public void SameNameAsLibraryGame_IsASeparateEntry()
{
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A", new[] { catalog.Add("Hades").Id });
    service.AddCustomEntry(wheel.Id, "Hades");
    Assert.Equal(2, service.ResolveEntries(wheel.Id).Count);
}

[Fact]
public void SameName_IsAllowedOnAnotherWheel()
{
    var service = Build.Service(catalog);
    service.AddCustomEntry(service.CreateWheel("A").Id, "Catan");
    var other = service.CreateWheel("B");
    service.AddCustomEntry(other.Id, "Catan");
    Assert.Single(other.CustomEntries);
}

[Theory]
[InlineData(SortMode.Alphabetical, new[] { "Alpha", "Mid", "Zed" })]
[InlineData(SortMode.Library, new[] { "Zed", "Alpha", "Mid" })]
public void Ordering_PlacesCustomEntries(SortMode mode, string[] expected)
{
    var zed = catalog.Add("Zed");
    var alpha = catalog.Add("Alpha");
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A", new[] { zed.Id, alpha.Id }, mode);
    service.AddCustomEntry(wheel.Id, "Mid");
    Assert.Equal(expected, service.ResolveEntries(wheel.Id).Select(g => g.Name));
}

[Fact]
public void RandomOrder_KeepsEveryEntry()
{
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A", new[] { catalog.Add("X").Id, catalog.Add("Y").Id }, SortMode.Random);
    service.AddCustomEntry(wheel.Id, "Catan");
    service.Shuffle(wheel.Id);
    Assert.Equal(new[] { "Catan", "X", "Y" }, service.ResolveEntries(wheel.Id).Select(g => g.Name).OrderBy(n => n));
}

[Fact]
public void RemoveThenRestore_BringsBackTheSameEntry()
{
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A");
    var entry = service.AddCustomEntry(wheel.Id, "Catan");

    Assert.Equal(1, service.RemoveGames(wheel.Id, new[] { entry.Id }));
    Assert.Empty(wheel.CustomEntries);

    service.RestoreCustomEntry(wheel.Id, entry.Id, "Catan");
    service.RestoreCustomEntry(wheel.Id, entry.Id, "Catan"); // harmless twice
    Assert.Equal(entry.Id, Assert.Single(service.ResolveEntries(wheel.Id)).Id);
}

[Fact]
public void Restore_IsRefused_WhenTheNameWasAddedAgain()
{
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A");
    var entry = service.AddCustomEntry(wheel.Id, "Catan");
    service.RemoveGames(wheel.Id, new[] { entry.Id });
    service.AddCustomEntry(wheel.Id, "Catan");

    Assert.Throws<ArgumentException>(() => service.RestoreCustomEntry(wheel.Id, entry.Id, "Catan"));
    Assert.Single(wheel.GameIds);
}

[Fact]
public void Clear_RemovesCustomEntries()
{
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A");
    service.AddCustomEntry(wheel.Id, "Catan");
    Assert.Equal(1, service.ClearGames(wheel.Id));
    Assert.Empty(wheel.CustomEntries);
}

[Fact]
public void Duplicate_CopiesEntries_Independently()
{
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A");
    var entry = service.AddCustomEntry(wheel.Id, "Catan");
    var copy = service.DuplicateWheel(wheel.Id);
    service.RemoveGames(wheel.Id, new[] { entry.Id });

    Assert.Equal("Catan", Assert.Single(service.ResolveEntries(copy.Id)).Name);
    Assert.NotSame(entry, copy.CustomEntries.Single());
}

[Fact]
public void DeletingOrHidingLibraryGames_LeavesCustomEntries()
{
    var gone = catalog.Add("Gone");
    var hidden = catalog.Add("Hidden later");
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A", new[] { gone.Id, hidden.Id });
    service.AddCustomEntry(wheel.Id, "Catan");

    catalog.Remove(gone.Id);
    service.ForgetGames(new[] { gone.Id });
    hidden.IsHidden = true;
    service.RemoveGamesFromAllWheels(new[] { hidden.Id });
    service.CleanupInvalidEntries();

    Assert.Equal("Catan", Assert.Single(service.ResolveEntries(wheel.Id)).Name);
}

[Fact]
public void History_RecordsThatTheWinnerWasCustom()
{
    var service = Build.Service(catalog);
    var wheel = service.CreateWheel("A");
    service.AddCustomEntry(wheel.Id, "Catan");
    var recorded = new HistoryService(service).Record(wheel.Id, service.ResolveEntries(wheel.Id).Single());
    Assert.True(recorded.IsCustom);
    Assert.Equal("Catan", recorded.GameName);
}
```

- [ ] **Step 2: Run** the core tests. Expected: build fails, `AddCustomEntry` not found.

- [ ] **Step 3: Implement.**
  - Add and restore share one private method: validate, add to `CustomEntries` and `GameIds`, place the entry as `AddGamesInternal` does (random position on a randomly ordered wheel, otherwise `ApplyOrdering`), then `Touch` and `Commit(EntriesChanged)`.
  - Use `ResolveMember` in `ResolveEntries`, `ApplyOrdering` and the `GameIds` check in `CleanupInvalidEntries`. Leave `AddGames`, `AddGamesInternal` and `PinGames` checking the library only.
  - `RemoveGames` and `ClearGames` also delete the matching `CustomEntries`, and must not pass custom ids to `RememberRemoval`.
  - `DuplicateWheel` copies with `Clone()`, keeping the ids.
  - `HistoryService.Record` copies `winner.IsCustom`.

- [ ] **Step 4: Run** the core tests. Expected: all pass.

- [ ] **Step 5: Commit:** `feat: add, remove and restore custom entries`

---

### Task 3: Keep custom entries on automatic wheels

**Files:**
- Modify: `MembershipReconciler.cs` (`WheelCapture`, `Reconcile`), `WheelService.cs` (`Capture`), `RefreshCoordinator.cs` (`Compute`)
- Test: `CustomEntryTests.cs`, class `CustomEntryRefreshTests`

**Interfaces:**
- Consumes: `AddCustomEntry`, `CustomEntry.ToGameInfo()`
- Produces: `WheelCapture.CustomEntries : IReadOnlyList<GameInfo>`, defaulting to an empty array

- [ ] **Step 1: Write the failing tests.** Copy the fixture from `DynamicWheelTests` in `WheelServiceTests.cs` (catalog, wheels, engine, coordinator, `ManualScheduler scheduler`, `results`, and the `Installed` and `LibraryChanged` helpers). Alpha and Bravo are installed; Charlie is not.

```csharp
[Theory]
[InlineData(MembershipPolicy.ManualSnapshot)]
[InlineData(MembershipPolicy.StrictCriteria)]
[InlineData(MembershipPolicy.CriteriaPlusPinned)]
public void CustomEntry_SurvivesAManualRefresh_UnderEveryPolicy(MembershipPolicy policy)
{
    var wheel = Installed(policy);
    var entry = wheels.AddCustomEntry(wheel.Id, "Azul");
    charlie.IsInstalled = true;

    coordinator.InvalidateWheel(wheel.Id, RefreshReason.Manual);
    coordinator.Flush();

    Assert.Contains(charlie.Id, wheel.GameIds);
    Assert.Contains(entry.Id, wheel.GameIds);
    Assert.Equal(new[] { "Alpha", "Azul", "Bravo", "Charlie" }, wheels.ResolveEntries(wheel.Id).Select(g => g.Name));
    Assert.Empty(wheel.PinnedGameIds);
}

[Fact]
public void StrictWheel_WithNoMatches_KeepsOnlyTheCustomEntry()
{
    var wheel = Installed(MembershipPolicy.StrictCriteria);
    var entry = wheels.AddCustomEntry(wheel.Id, "Azul");
    alpha.IsInstalled = bravo.IsInstalled = false;
    LibraryChanged(LibraryFields.Installed);
    Assert.Equal(new[] { entry.Id }, wheel.GameIds);
}

[Fact]
public void RemovedCustomEntry_StaysGone_AndIsNotARestorableGame()
{
    var wheel = Installed(MembershipPolicy.StrictCriteria);
    var entry = wheels.AddCustomEntry(wheel.Id, "Azul");
    wheels.RemoveGames(wheel.Id, new[] { entry.Id });
    charlie.IsInstalled = true;
    LibraryChanged(LibraryFields.Installed);
    Assert.DoesNotContain(entry.Id, wheel.GameIds);
    Assert.Empty(wheel.ExcludedGameIds);
}

[Fact]
public void SwitchingSnapshotToPinned_DoesNotPinCustomEntries()
{
    var wheel = Installed(MembershipPolicy.ManualSnapshot);
    var entry = wheels.AddCustomEntry(wheel.Id, "Azul");
    wheels.SetMembershipPolicy(wheel.Id, MembershipPolicy.CriteriaPlusPinned);
    coordinator.InvalidateWheel(wheel.Id, RefreshReason.RulesChanged, pinUnmatched: true);
    coordinator.Flush();

    Assert.Contains(entry.Id, wheel.GameIds);
    Assert.Equal(0, wheels.PinGames(wheel.Id, new[] { entry.Id }));
    Assert.Empty(wheel.PinnedGameIds);
}

[Fact]
public void EntryAddedWhileARefreshIsRunning_IsNotLost()
{
    var wheel = Installed(MembershipPolicy.StrictCriteria);
    charlie.IsInstalled = true;
    scheduler.HoldWork = true;
    LibraryChanged(LibraryFields.Installed);

    var entry = wheels.AddCustomEntry(wheel.Id, "Azul");
    while (scheduler.PendingWork > 0) { scheduler.CompleteNext(); }

    Assert.Contains(entry.Id, wheel.GameIds);
    Assert.Contains(charlie.Id, wheel.GameIds);
}

[Fact]
public void EmptyLibrary_IsNotAFailure_WhenOnlyCustomEntriesRemain()
{
    var wheel = Installed(MembershipPolicy.StrictCriteria);
    wheels.AddCustomEntry(wheel.Id, "Azul");
    var all = catalog.GetAllGames().Select(g => g.Id).ToList();
    all.ForEach(catalog.Remove);
    wheels.ForgetGames(all);
    results.Clear();

    LibraryChanged(LibraryFields.Collection);

    Assert.DoesNotContain(results, r => r.Kind == RefreshResultKind.Failed);
    Assert.Single(wheel.GameIds);
}
```

If the coordinator needs a debounce to start work after `InvalidateWheel`, call `scheduler.FireDebounce()` as the existing tests do.

- [ ] **Step 2: Run** the core tests. Expected: the new refresh tests fail because the refresh drops the custom entry.

- [ ] **Step 3: Implement.**
  - `Capture` fills `CustomEntries` using `ToGameInfo()`.
  - `Reconcile` always adds existing custom ids to the desired set, whatever the policy, and orders with a resolver that checks custom entries before the library. Custom ids never become `NewPins`.
  - `Compute` raises `LibraryUnavailableException` only when the wheel holds more ids than custom entries.

- [ ] **Step 4: Run** the core tests. Expected: all pass.

- [ ] **Step 5: Commit:** `feat: keep custom entries when wheels refresh`

---

### Task 4: Buttons, labels and undo in the sidebar

**Files:**
- Modify: `SidebarView.xaml`, `SidebarView.xaml.cs`, `SidebarViewModel.cs`, `SidebarViewModel.Manage.cs`
- Test: `tools/VisualHarness/Program.cs`

**Interfaces:**
- Consumes: `AddCustomEntry`, `RestoreCustomEntry`, `GameInfo.IsCustom`, `SpinHistoryEntry.IsCustom`
- Produces: `SidebarViewModel.AddCustomEntry()`, `WinnerViewModel.CanViewDetails : bool`

- [ ] **Step 1: Add failing harness checks.** Add a `CustomEntries(GameRandomiserPlugin plugin)` scenario, called before `Shutdown`. Mock `SelectString` to return an accepted result of `Catan`; the result type's constructor is not yet used in this repo, so check it against the SDK first. The scenario uses a new empty wheel and `WinnerBehaviour.AskMe`, and checks:
  - `vm.AddCustomEntry()` puts one custom entry named `Catan` on the active wheel
  - the Wheels tab item has `InstallText == "Custom entry"`
  - after a spin, the winner has `StatusText == "Custom entry"`, and `CanLaunch`, `CanInstall` and `CanViewDetails` are all false
  - `RemoveWinner()` empties the wheel; `UndoRemoveWinner()` restores the same id and clears `WasRemoved`
  - after removing the entry again, the history item has `StatusText == "Custom entry"` and `Name == "Catan"`
  - take screenshots of the empty wheel, Wheels tab and winner card

- [ ] **Step 2: Run** `dotnet build GameRandomiser.sln -c Release`. Expected: build fails, `AddCustomEntry` not found on `SidebarViewModel`.

- [ ] **Step 3: Implement the view model.**
  - `AddCustomEntry()`: does nothing without an active wheel. Calls `context.Api.Dialogs.SelectString("Title:", $"Add custom entry to {wheel.Name}", string.Empty)` and, if accepted, `AddCustomEntry` inside `context.SafeRun("add the custom entry", …)`. `SafeRun` already shows `ArgumentException` messages to the user.
  - `ManageGameItem.InstallText`, `UpdateWinnerStatus` and `RefreshHistory` return `Custom entry` for custom entries. `UpdateWinnerStatus` must check this before its "No longer in your library" branch.
  - `UndoRemoveWinner`: calls `RestoreCustomEntry` with the winner's id and name for a custom winner. It clears `WasRemoved` only if the entry is back on the wheel.
  - The strict-policy confirmation adds: `Custom entries are kept.`

- [ ] **Step 4: Implement the view.**
  - Wheels tab: `Add custom` directly after `Add games`, `GR.Button` style, tooltip `Add a name that isn't in your library`.
  - Empty-wheel screen: `ADD CUSTOM` below `ADD GAMES`, `GR.Button` style. Change its text to `Add games from your Playnite library, add a custom entry, or create an automatically populated wheel.`
  - Empty list on the Wheels tab: `This wheel has no games yet. Use Add games or Add custom, or right-click games in your library.`
  - Bind the visibility of `View details` (card) and `Details` (compact) to `CanViewDetails`.

- [ ] **Step 5: Build and run the harness.**

```powershell
dotnet build GameRandomiser.sln -c Release
$p = Start-Process tools/VisualHarness/bin/Release/net462/GameRandomiser.VisualHarness.exe -ArgumentList "`"$PWD/artifacts/harness`"" -Wait -PassThru; $p.ExitCode
```

Expected: exit code 0, no `FAIL` lines or binding errors in `artifacts/harness/harness-log.txt`. Look at the three new screenshots for clipped or misaligned buttons.

- [ ] **Step 6: Commit:** `feat: add custom entries from the sidebar`

---

### Task 5: Document, package and hand over

**Files:**
- Modify: `README.md`, `CHANGELOG.md`

- [ ] **Step 1: Update the README.** Describe Add custom under *Using it* and *Behaviour*. Say custom entries stay on strict wheels in the policy table. In *Data*, note that custom names are stored, the schema version is 3, and version 2 files are backed up before migrating.

- [ ] **Step 2: Add an `[Unreleased]` section to the changelog** with the new feature, and the downgrade note: version 1.1 backs up the newer file but drops custom entries.

- [ ] **Step 3: Run everything.** `dotnet test GameRandomiser.sln -c Release`, then the harness as in Task 4. Expected: all pass.

- [ ] **Step 4: Package.** Run `./build/pack.ps1`. Expected: `Package validation OK` and a `.pext` in `artifacts/`. If PowerShell's execution policy blocks the script, do not work around it: ask the owner to run it.

- [ ] **Step 5: Commit:** `docs: describe custom entries`

- [ ] **Step 6: Stop and hand over to the owner.** Remind them to copy `data.json` from the extension's `ExtensionsData` folder first, because loading this build upgrades it. Ask them to check:
  1. Add a custom entry to a normal wheel and restart Playnite: it is still there.
  2. Spin until it wins: the card says "Custom entry" with no Launch, Install or View details. Remove and Undo both work.
  3. Add one to a strict wheel and choose "Refresh from criteria": it stays.
  4. The History tab labels it "Custom entry".

**Do not begin Stage 2 until the owner confirms these.**
