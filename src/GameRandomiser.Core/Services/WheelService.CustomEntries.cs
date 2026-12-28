using System;
using System.Linq;
using GameRandomiser.Core.Models;

namespace GameRandomiser.Core.Services
{
    /// <summary>Custom entries: names on a wheel that have no library game behind them.</summary>
    public sealed partial class WheelService
    {
        /// <summary>
        /// Adds a bare name to a wheel of any kind. Throws ArgumentException with a user-facing message
        /// if the name can't be used.
        /// </summary>
        public CustomEntry AddCustomEntry(Guid wheelId, string name) =>
            AddCustomEntry(RequireWheel(wheelId), new CustomEntry { Name = name });

        /// <summary>Undoes the removal of a custom entry, keeping its id so history still refers to it.</summary>
        public void RestoreCustomEntry(Guid wheelId, Guid entryId, string name)
        {
            var wheel = RequireWheel(wheelId);
            if (!wheel.GameIds.Contains(entryId))
            {
                AddCustomEntry(wheel, new CustomEntry { Id = entryId, Name = name });
            }
        }

        private CustomEntry AddCustomEntry(RandomiserWheel wheel, CustomEntry entry)
        {
            entry.Name = ValidateCustomEntryName(wheel, entry.Name);
            wheel.CustomEntries.Add(entry);
            Place(wheel, new[] { entry.Id });
            Touch(wheel);
            Commit(WheelChangeKind.EntriesChanged, wheel.Id);
            return entry;
        }

        private static string ValidateCustomEntryName(RandomiserWheel wheel, string name)
        {
            var clean = CustomEntry.CleanName(name);
            if (clean.Length == 0)
            {
                throw new ArgumentException("Please enter a name for the custom entry.");
            }

            if (clean.Length > CustomEntry.MaxNameLength)
            {
                throw new ArgumentException($"Custom entry names can be at most {CustomEntry.MaxNameLength} characters.");
            }

            if (wheel.CustomEntries.Any(e => string.Equals(e.Name, clean, StringComparison.CurrentCultureIgnoreCase)))
            {
                throw new ArgumentException($"This wheel already has a custom entry named \"{clean}\".");
            }

            return clean;
        }

        /// <summary>What a member of this wheel is: its own custom entry, a library game, or null if neither.</summary>
        private GameInfo ResolveMember(RandomiserWheel wheel, Guid id) =>
            wheel.FindCustomEntry(id)?.ToGameInfo() ?? catalog.TryGet(id);
    }
}
