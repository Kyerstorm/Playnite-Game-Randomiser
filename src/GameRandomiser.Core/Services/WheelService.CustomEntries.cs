using System;
using System.Linq;
using GameRandomiser.Core.Abstractions;
using GameRandomiser.Core.Models;

namespace GameRandomiser.Core.Services
{
    /// <summary>
    /// Names that belong to one wheel: custom entries, which have no library game behind them, and
    /// nicknames for library games.
    /// </summary>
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

        /// <summary>
        /// Changes the name one wheel shows an entry under. The Playnite library is never touched: a blank
        /// name (or the library's own) puts a game's name back. A custom entry must always have a name.
        /// Throws ArgumentException with a user-facing message if the name can't be used.
        /// </summary>
        public void RenameEntry(Guid wheelId, Guid entryId, string name)
        {
            var wheel = RequireWheel(wheelId);
            var custom = wheel.FindCustomEntry(entryId);
            var game = custom == null ? catalog.TryGet(entryId) : null;
            if (!wheel.GameIds.Contains(entryId) || (custom == null && game == null))
            {
                throw new ArgumentException("This entry is no longer on the wheel.");
            }

            if (custom != null)
            {
                custom.Name = ValidateCustomEntryName(wheel, name, custom);
            }
            else
            {
                SetNickname(wheel, game, CustomEntry.CleanName(name));
            }

            ApplyOrdering(wheel);
            Touch(wheel);
            Commit(WheelChangeKind.EntriesChanged, wheelId);
        }

        /// <summary>
        /// A custom entry or library game as this wheel names it, whether or not it is on the wheel at the
        /// moment. Null if it is neither, or the wheel no longer exists.
        /// </summary>
        public GameInfo ResolveEntry(Guid wheelId, Guid entryId)
        {
            var wheel = GetWheel(wheelId);
            return wheel == null ? null : ResolveMember(wheel, entryId);
        }

        private static void SetNickname(RandomiserWheel wheel, GameInfo game, string nickname)
        {
            if (nickname.Length > CustomEntry.MaxNameLength)
            {
                throw new ArgumentException($"Names can be at most {CustomEntry.MaxNameLength} characters.");
            }

            if (nickname.Length == 0 || nickname == game.Name)
            {
                wheel.Nicknames.Remove(game.Id);
            }
            else
            {
                wheel.Nicknames[game.Id] = nickname;
            }
        }

        private static int ForgetNicknames(RandomiserWheel wheel, Func<Guid, bool> isGone) =>
            wheel.Nicknames.Keys.Where(isGone).ToList().Count(wheel.Nicknames.Remove);

        private CustomEntry AddCustomEntry(RandomiserWheel wheel, CustomEntry entry)
        {
            entry.Name = ValidateCustomEntryName(wheel, entry.Name, entry);
            wheel.CustomEntries.Add(entry);
            Place(wheel, new[] { entry.Id });
            Touch(wheel);
            Commit(WheelChangeKind.EntriesChanged, wheel.Id);
            return entry;
        }

        private static string ValidateCustomEntryName(RandomiserWheel wheel, string name, CustomEntry owner)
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

            if (wheel.CustomEntries.Any(e => e != owner && string.Equals(e.Name, clean, StringComparison.CurrentCultureIgnoreCase)))
            {
                throw new ArgumentException($"This wheel already has a custom entry named \"{clean}\".");
            }

            return clean;
        }

        /// <summary>What an id means to this wheel: its own custom entry, a library game, or null if neither.</summary>
        private GameInfo ResolveMember(RandomiserWheel wheel, Guid id) =>
            wheel.FindCustomEntry(id)?.ToGameInfo() ?? catalog.TryGet(id, wheel.Nicknames);
    }
}
