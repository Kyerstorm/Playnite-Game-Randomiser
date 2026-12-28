using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using GameRandomiser.Core.Models;
using GameRandomiser.Core.Services;
using GameRandomiser.Services;

namespace GameRandomiser.UI
{
    /// <summary>The Wheels tab: wheel management, the active wheel's game list and its membership policy.</summary>
    public sealed partial class SidebarViewModel
    {
        // ---- Manage tab ----

        public ICollectionView ManageGamesView { get; }

        public string ManageSearch
        {
            get => manageSearch;
            set
            {
                if (Set(ref manageSearch, value ?? string.Empty))
                {
                    ManageGamesView.Refresh();
                }
            }
        }

        public string ManageHeader => ActiveWheel == null ? string.Empty : $"{ActiveWheel.Name} — {RandomiserContext.Plural(ActiveWheel.GameIds.Count, "game")}".ToUpperInvariant();

        public string ActiveWheelDescription => ActiveWheel?.Population?.Description;

        public bool CanRefreshFromCriteria => ActiveWheel?.Population != null;

        public bool HasManageGames => manageGames.Count > 0;

        // ---- Dynamic membership ----

        public IReadOnlyList<Option<MembershipPolicy>> PolicyOptions => MembershipPolicyOptions.All;

        public Option<MembershipPolicy> SelectedPolicy
        {
            get => selectedPolicy;
            set
            {
                if (value == null || suppressSelection || value == selectedPolicy)
                {
                    return;
                }

                ChangePolicy(value.Value);
            }
        }

        public bool IsActiveWheelDynamic => ActiveWheel?.IsDynamic == true;

        /// <summary>The games shown may no longer match the library because the last refresh failed.</summary>
        public bool IsRefreshStale => refreshInfo.IsStale;

        public bool ShowRefreshStatus => refreshInfo.Status != RefreshStatus.NotApplicable;

        /// <summary>One line on the Wheels tab: where the list stands and when it was last confirmed.</summary>
        public string RefreshStatusText
        {
            get
            {
                var when = refreshInfo.LastRefreshUtc?.ToLocalTime().ToString("d MMM, HH:mm", CultureInfo.CurrentCulture);
                switch (refreshInfo.Status)
                {
                    case RefreshStatus.Refreshing: return "⟳ Refreshing…";
                    case RefreshStatus.Refreshed: return $"✓ Up to date. Last checked {when}.";
                    case RefreshStatus.Ready: return "Waiting for the first refresh.";
                    case RefreshStatus.Failed: return "⚠ Refresh failed. " + refreshInfo.Error;
                    case RefreshStatus.FailedUsingLastKnownGood:
                        return $"⚠ Refresh failed, so this list may be out of date. Showing the games from {when}.";
                    default: return string.Empty;
                }
            }
        }

        /// <summary>Secondary detail for tooltips: the failure reason, or what the policy does.</summary>
        public string RefreshStatusDetail =>
            refreshInfo.Error ?? selectedPolicy?.Description ?? string.Empty;

        /// <summary>Compact marker beside the game count on the wheel tab. Null for ordinary wheels.</summary>
        public string DynamicBadgeText
        {
            get
            {
                switch (refreshInfo.Status)
                {
                    case RefreshStatus.NotApplicable: return null;
                    case RefreshStatus.Refreshing: return "auto · refreshing…";
                    case RefreshStatus.Failed:
                    case RefreshStatus.FailedUsingLastKnownGood: return "⚠ auto · may be out of date";
                    default: return "auto";
                }
            }
        }

        public string DynamicBadgeToolTip =>
            refreshInfo.Status == RefreshStatus.NotApplicable
                ? null
                : $"This wheel keeps itself in sync with its criteria ({ActiveWheelDescription}).\n{RefreshStatusText}"
                  + (refreshInfo.Error == null ? string.Empty : "\n" + refreshInfo.Error);

        public bool CanPin => ActiveWheel?.MembershipPolicy == MembershipPolicy.CriteriaPlusPinned && ActiveWheel.Population != null;

        public int RemovedCount => IsActiveWheelDynamic ? ActiveWheel.ExcludedGameIds.Count : 0;

        public bool CanRestoreRemoved => RemovedCount > 0;

        public string RestoreRemovedText => "Restore " + RandomiserContext.Plural(RemovedCount, "removed game");

        // ---- Wheel management ----

        public void CreateWheel() => context.CreateWheelInteractive();

        public void RenameWheel()
        {
            var wheel = ActiveWheel;
            if (wheel == null)
            {
                return;
            }

            var result = context.Api.Dialogs.SelectString("Wheel name:", "Rename wheel", wheel.Name);
            if (result.Result)
            {
                context.SafeRun("rename the wheel", () => context.Wheels.RenameWheel(wheel.Id, result.SelectedString));
            }
        }

        public void SetWheelIcon(string icon)
        {
            var wheel = ActiveWheel;
            if (wheel != null)
            {
                context.SafeRun("change the icon", () => context.Wheels.SetWheelIcon(wheel.Id, icon));
            }
        }

        public void DuplicateWheel()
        {
            var wheel = ActiveWheel;
            if (wheel != null)
            {
                context.SafeRun("duplicate the wheel", () => context.Wheels.DuplicateWheel(wheel.Id));
            }
        }

        public void DeleteWheel()
        {
            var wheel = ActiveWheel;
            if (wheel == null)
            {
                return;
            }

            var answer = context.Api.Dialogs.ShowMessage(
                $"Delete the \"{wheel.Name}\" wheel and its spin history?\n\nYour games stay in your Playnite library.{CustomEntryLossWarning(wheel)}",
                "Delete wheel", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes)
            {
                context.SafeRun("delete the wheel", () => context.Wheels.DeleteWheel(wheel.Id));
            }
        }

        public void ClearWheel()
        {
            var wheel = ActiveWheel;
            if (wheel == null || wheel.GameIds.Count == 0)
            {
                return;
            }

            var answer = context.Api.Dialogs.ShowMessage(
                $"Remove all {wheel.GameIds.Count} games from \"{wheel.Name}\"?\n\nThis does not affect your Playnite library.{CustomEntryLossWarning(wheel)}",
                "Clear wheel", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes)
            {
                context.SafeRun("clear the wheel", () => context.Wheels.ClearGames(wheel.Id));
            }
        }

        /// <summary>Unlike games, custom entries exist only on the wheel, so confirmations must say they'll be lost.</summary>
        private static string CustomEntryLossWarning(RandomiserWheel wheel) =>
            wheel.CustomEntries.Count == 0 ? string.Empty : " Custom entries will be deleted.";

        /// <summary>How a custom entry is described wherever a game would show its install state.</summary>
        internal const string CustomEntryLabel = "Custom entry";

        public void AddGames() => context.AddGamesInteractive(ActiveWheel);

        /// <summary>Asks for a name and puts it on the current wheel, whether or not the library has such a game.</summary>
        public void AddCustomEntry()
        {
            var wheel = ActiveWheel;
            if (wheel == null)
            {
                return;
            }

            var result = context.Api.Dialogs.SelectString("Title:", $"Add custom entry to {wheel.Name}", string.Empty);
            if (result.Result)
            {
                context.SafeRun("add the custom entry", () => context.Wheels.AddCustomEntry(wheel.Id, result.SelectedString));
            }
        }

        /// <summary>A name is given to one entry at a time.</summary>
        public bool CanRenameChecked => manageGames.Where(g => g.IsChecked).Take(2).Count() == 1;

        /// <summary>Asks for the name this wheel shows the ticked entry under. The library is never changed.</summary>
        public void RenameCheckedEntry()
        {
            var wheel = ActiveWheel;
            if (wheel == null || !CanRenameChecked)
            {
                return;
            }

            var game = manageGames.First(g => g.IsChecked).Game;
            var prompt = game.IsCustom
                ? "Name:"
                : $"Name on this wheel. Leave empty to use \"{game.LibraryName ?? game.Name}\":";
            var result = context.Api.Dialogs.SelectString(prompt, $"Rename on {wheel.Name}", game.Name);
            if (result.Result)
            {
                context.SafeRun("rename the entry", () => context.Wheels.RenameEntry(wheel.Id, game.Id, result.SelectedString));
            }
        }

        public void RemoveCheckedGames()
        {
            var wheel = ActiveWheel;
            var ids = CheckedIds();
            if (wheel == null || ids.Count == 0)
            {
                return;
            }

            context.SafeRun("remove games", () => context.Wheels.RemoveGames(wheel.Id, ids));
        }

        public void PinCheckedGames()
        {
            var wheel = ActiveWheel;
            var ids = CheckedIds();
            if (wheel != null && ids.Count > 0)
            {
                context.SafeRun("pin games", () => context.Wheels.PinGames(wheel.Id, ids));
            }
        }

        public void UnpinCheckedGames()
        {
            var wheel = ActiveWheel;
            var ids = CheckedIds();
            if (wheel != null && ids.Count > 0)
            {
                context.SafeRun("unpin games", () => context.Wheels.UnpinGames(wheel.Id, ids));
            }
        }

        /// <summary>Lets games the user removed from a dynamic wheel come back if they still match.</summary>
        public void RestoreRemovedGames()
        {
            var wheel = ActiveWheel;
            if (wheel != null)
            {
                context.SafeRun("restore removed games", () => context.Wheels.RestoreRemovedGames(wheel.Id));
            }
        }

        public void SetAllChecked(bool isChecked)
        {
            // Announce the change once, not once per game: a wheel can hold thousands.
            checkingAll = true;
            foreach (var item in ManageGamesView.Cast<ManageGameItem>())
            {
                item.IsChecked = isChecked;
            }

            checkingAll = false;
            OnPropertyChanged(nameof(CanRenameChecked));
        }

        private bool checkingAll;

        private void OnManageItemChanged(object sender, PropertyChangedEventArgs e)
        {
            if (!checkingAll && e.PropertyName == nameof(ManageGameItem.IsChecked))
            {
                OnPropertyChanged(nameof(CanRenameChecked));
            }
        }

        public int CheckedCount => manageGames.Count(g => g.IsChecked);

        private List<Guid> CheckedIds() => manageGames.Where(g => g.IsChecked).Select(g => g.Id).ToList();

        /// <summary>
        /// Re-evaluates the wheel's criteria now. Snapshot wheels gain newly matching games; dynamic
        /// wheels are fully reconciled. The outcome is reported once the refresh completes.
        /// </summary>
        public void RefreshFromCriteria()
        {
            var wheel = ActiveWheel;
            if (wheel?.Population != null)
            {
                context.SafeRun("refresh the wheel", () => context.RefreshWheelNow(wheel));
            }
        }

        private void ChangePolicy(MembershipPolicy policy)
        {
            var wheel = ActiveWheel;
            if (wheel == null || IsSpinning)
            {
                BounceBack(nameof(SelectedPolicy));
                return;
            }

            var previous = wheel.MembershipPolicy;
            if (policy == MembershipPolicy.StrictCriteria)
            {
                // The one destructive switch: hand-picked and pinned games that don't match will go.
                var answer = context.Api.Dialogs.ShowMessage(
                    $"Keep \"{wheel.Name}\" strictly in sync with its criteria?\n\nGames that don't match \"{wheel.Population?.Description}\" will be removed from this wheel. Custom entries are kept. Your Playnite library is not affected.",
                    "Membership policy", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes)
                {
                    BounceBack(nameof(SelectedPolicy));
                    return;
                }
            }

            context.SafeRun("change the membership policy", () =>
            {
                context.Wheels.SetMembershipPolicy(wheel.Id, policy);
                if (policy == MembershipPolicy.CriteriaPlusPinned && previous == MembershipPolicy.ManualSnapshot)
                {
                    // Games added by hand to the snapshot become pins instead of being dropped.
                    context.Refresh.InvalidateWheel(wheel.Id, RefreshReason.RulesChanged, pinUnmatched: true);
                }
            });
            BounceBack(nameof(SelectedPolicy));
        }

        /// <summary>Re-reads a bound selector after the current binding update has finished.</summary>
        private void BounceBack(string propertyName) =>
            context.Dispatcher.BeginInvoke(new Action(() => OnPropertyChanged(propertyName)));

        private void RefreshManage()
        {
            var checkedIds = new HashSet<Guid>(manageGames.Where(g => g.IsChecked).Select(g => g.Id));
            var wheel = ActiveWheel;
            var pinned = wheel != null && wheel.MembershipPolicy == MembershipPolicy.CriteriaPlusPinned
                ? new HashSet<Guid>(wheel.PinnedGameIds)
                : new HashSet<Guid>();
            manageGames.Clear();
            foreach (var game in entries.OrderBy(g => g.SortKey, StringComparer.CurrentCultureIgnoreCase))
            {
                var item = new ManageGameItem(game, pinned.Contains(game.Id)) { IsChecked = checkedIds.Contains(game.Id) };
                item.PropertyChanged += OnManageItemChanged;
                manageGames.Add(item);
            }

            OnPropertyChanged(nameof(CanRenameChecked));
            OnPropertyChanged(nameof(HasManageGames));
            OnPropertyChanged(nameof(ManageHeader));
        }
    }
}
