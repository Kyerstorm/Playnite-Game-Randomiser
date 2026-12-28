using System;
using System.Text.RegularExpressions;

namespace GameRandomiser.Core.Models
{
    /// <summary>
    /// A bare name the user added to one wheel, with no game behind it. Its id also sits in
    /// <see cref="RandomiserWheel.GameIds"/>, so it is ordered, spun and recorded like any game.
    /// </summary>
    public class CustomEntry
    {
        public const int MaxNameLength = 100;

        public Guid Id { get; set; } = Guid.NewGuid();

        public string Name { get; set; } = string.Empty;

        /// <summary>Trims the name and turns line breaks, tabs and repeated spaces into single spaces.</summary>
        public static string CleanName(string name) => Regex.Replace(name ?? string.Empty, @"\s+", " ").Trim();

        public CustomEntry Clone() => new CustomEntry { Id = Id, Name = Name };

        /// <summary>The entry as the wheel shows it: never installed or hidden, and last in library order.</summary>
        public GameInfo ToGameInfo() => new GameInfo
        {
            Id = Id,
            Name = Name,
            IsCustom = true,
            LibraryIndex = int.MaxValue
        };
    }
}
