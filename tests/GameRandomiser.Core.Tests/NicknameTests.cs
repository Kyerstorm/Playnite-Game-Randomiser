using System;
using System.Collections.Generic;
using System.Linq;
using GameRandomiser.Core.Models;
using GameRandomiser.Core.Persistence;
using GameRandomiser.Core.Population;
using GameRandomiser.Core.Services;
using Xunit;

namespace GameRandomiser.Core.Tests
{
    /// <summary>Renaming an entry on one wheel: nicknames for library games, new names for custom entries.</summary>
    public class NicknameTests
    {
        private readonly FakeCatalog catalog = new FakeCatalog();
        private readonly GameInfo witcher, hades;
        private readonly WheelService service;
        private readonly RandomiserWheel wheel;

        public NicknameTests()
        {
            witcher = catalog.Add("The Witcher 3", g =>
            {
                g.SortingName = "Witcher 03";
                g.IsInstalled = true;
                g.CoverPath = "cover.png";
            });
            hades = catalog.Add("Hades");
            service = Build.Service(catalog);
            wheel = service.CreateWheel("A", new[] { witcher.Id, hades.Id });
        }

        private string[] Shown(Guid wheelId) => service.ResolveEntries(wheelId).Select(g => g.Name).ToArray();

        [Fact]
        public void Nickname_ChangesTheNameAndPosition_ButNotTheGame()
        {
            Assert.Equal(new[] { "Hades", "The Witcher 3" }, Shown(wheel.Id));

            service.RenameEntry(wheel.Id, witcher.Id, "  Geralt\r\ntime ");

            Assert.Equal(new[] { "Geralt time", "Hades" }, Shown(wheel.Id));
            var shown = service.ResolveEntries(wheel.Id)[0];
            Assert.Equal(witcher.Id, shown.Id);
            Assert.Equal("The Witcher 3", shown.LibraryName);
            Assert.True(shown.IsInstalled);
            Assert.Equal("cover.png", shown.CoverPath);
            Assert.False(shown.IsCustom);
            Assert.Equal("The Witcher 3", witcher.Name); // the library's own copy is untouched
        }

        [Fact]
        public void Nickname_AppliesToOneWheelOnly()
        {
            var other = service.CreateWheel("B", new[] { witcher.Id });
            service.RenameEntry(wheel.Id, witcher.Id, "Geralt");
            Assert.Equal(new[] { "The Witcher 3" }, Shown(other.Id));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("The Witcher 3")]
        public void BlankOrLibraryName_RestoresTheLibraryName(string name)
        {
            service.RenameEntry(wheel.Id, witcher.Id, "Geralt");
            service.RenameEntry(wheel.Id, witcher.Id, name);
            Assert.Equal(new[] { "Hades", "The Witcher 3" }, Shown(wheel.Id));
            Assert.Empty(wheel.Nicknames);
            Assert.All(service.ResolveEntries(wheel.Id), g => Assert.Null(g.LibraryName));
        }

        [Fact]
        public void OverlongNickname_IsRefused()
        {
            var error = Assert.Throws<ArgumentException>(() => service.RenameEntry(wheel.Id, witcher.Id, new string('x', 101)));
            Assert.Equal("Names can be at most 100 characters.", error.Message);
            Assert.Empty(wheel.Nicknames);
        }

        [Fact]
        public void EntryNotOnTheWheel_CannotBeRenamed()
        {
            service.RemoveGames(wheel.Id, new[] { hades.Id });
            Assert.Throws<ArgumentException>(() => service.RenameEntry(wheel.Id, hades.Id, "Zagreus"));
        }

        [Fact]
        public void RandomOrder_IsNotDisturbedByRenaming()
        {
            service.SetSortMode(wheel.Id, SortMode.Random);
            var before = wheel.GameIds.ToArray();
            service.RenameEntry(wheel.Id, before[1], "AAA");
            Assert.Equal(before, wheel.GameIds);
        }

        [Fact]
        public void CustomEntry_CanBeRenamed_UnderTheSameRulesAsAdding()
        {
            var catan = service.AddCustomEntry(wheel.Id, "Catna");
            service.AddCustomEntry(wheel.Id, "Azul");

            service.RenameEntry(wheel.Id, catan.Id, " Catan ");
            service.RenameEntry(wheel.Id, catan.Id, "CATAN"); // only the case changes: not a duplicate of itself

            Assert.Equal(new[] { "Azul", "CATAN", "Hades", "The Witcher 3" }, Shown(wheel.Id));
            Assert.Empty(wheel.Nicknames);
            Assert.Throws<ArgumentException>(() => service.RenameEntry(wheel.Id, catan.Id, " "));
            Assert.Throws<ArgumentException>(() => service.RenameEntry(wheel.Id, catan.Id, "azul"));
            Assert.Throws<ArgumentException>(() => service.RenameEntry(wheel.Id, catan.Id, new string('x', 101)));
            Assert.Equal("CATAN", wheel.FindCustomEntry(catan.Id).Name);
        }

        [Fact]
        public void Nickname_IsRemembered_WhenTheGameLeavesAndReturns()
        {
            service.RenameEntry(wheel.Id, witcher.Id, "Geralt");
            service.RemoveGames(wheel.Id, new[] { witcher.Id });
            Assert.Equal("Geralt", service.ResolveEntry(wheel.Id, witcher.Id).Name); // e.g. in its history

            service.AddGames(wheel.Id, new[] { witcher.Id });
            Assert.Equal(new[] { "Geralt", "Hades" }, Shown(wheel.Id));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Nickname_IsForgotten_WhenTheGameIsDeletedFromTheLibrary(bool whileRunning)
        {
            service.RenameEntry(wheel.Id, witcher.Id, "Geralt");
            service.RemoveGames(wheel.Id, new[] { witcher.Id });
            catalog.Remove(witcher.Id);
            if (whileRunning)
            {
                service.ForgetGames(new[] { witcher.Id });
            }
            else
            {
                service.CleanupInvalidEntries();
            }

            Assert.Empty(wheel.Nicknames);
        }

        [Fact]
        public void HiddenGame_KeepsItsNickname()
        {
            service.RenameEntry(wheel.Id, witcher.Id, "Geralt");
            witcher.IsHidden = true;
            service.CleanupInvalidEntries();
            Assert.Equal("Geralt", wheel.Nicknames[witcher.Id]);
        }

        [Fact]
        public void Duplicate_CopiesNicknames_Independently()
        {
            service.RenameEntry(wheel.Id, witcher.Id, "Geralt");
            var copy = service.DuplicateWheel(wheel.Id);
            service.RenameEntry(wheel.Id, witcher.Id, null);
            Assert.Equal(new[] { "Geralt", "Hades" }, Shown(copy.Id));
        }

        [Fact]
        public void Nickname_SurvivesSaveAndReload_AndBadOnesAreRepaired()
        {
            using (var dir = new TempDirectory())
            {
                var store = Build.FileStore(dir.File("data.json"));
                var custom = Guid.NewGuid();
                store.Save(new RandomiserData { Wheels = {
                    new RandomiserWheel
                    {
                        Name = "A",
                        CustomEntries = { new CustomEntry { Id = custom, Name = "Catan" } },
                        Nicknames = { [witcher.Id] = " Geralt ", [hades.Id] = "  ", [Guid.Empty] = "Nothing", [custom] = "Not a game" }
                    },
                    new RandomiserWheel { Name = "B", Nicknames = null } } });

                var wheels = store.Load().Data.Wheels;
                Assert.Equal(new Dictionary<Guid, string> { [witcher.Id] = "Geralt" }, wheels[0].Nicknames);
                Assert.Empty(wheels[1].Nicknames);
            }
        }

        [Fact]
        public void History_RecordsTheNicknameShownAtTheTime()
        {
            service.RenameEntry(wheel.Id, witcher.Id, "Geralt");
            var recorded = new HistoryService(service).Record(wheel.Id, service.ResolveEntry(wheel.Id, witcher.Id));
            Assert.Equal("Geralt", recorded.GameName);
        }

        [Fact]
        public void Refresh_KeepsNicknames_AndOrdersByThem()
        {
            hades.IsInstalled = true;
            var bastion = catalog.Add("Bastion");
            var scheduler = new ManualScheduler();
            var engine = new PopulationEngine(catalog, clock: new FixedClock());
            var spec = new PopulationSpec { Source = PopulationSource.Installed };
            var strict = service.CreateWheel("Strict", engine.Evaluate(spec).Select(g => g.Id), population: spec, policy: MembershipPolicy.StrictCriteria);
            var coordinator = new RefreshCoordinator(service, engine, catalog, scheduler, new Abstractions.SeededRandomSource(7), new RecordingReporter());
            service.RenameEntry(strict.Id, witcher.Id, "Geralt");

            witcher.IsInstalled = false;
            coordinator.InvalidateLibrary(LibraryFields.Installed);
            scheduler.FireDebounce();
            Assert.Equal(new[] { "Hades" }, Shown(strict.Id));

            witcher.IsInstalled = bastion.IsInstalled = true;
            coordinator.InvalidateLibrary(LibraryFields.Installed);
            scheduler.FireDebounce();
            Assert.Equal(new[] { "Bastion", "Geralt", "Hades" }, Shown(strict.Id));
        }
    }
}
