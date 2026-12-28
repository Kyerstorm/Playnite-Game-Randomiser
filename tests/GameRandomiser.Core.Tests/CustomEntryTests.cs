using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GameRandomiser.Core.Abstractions;
using GameRandomiser.Core.Models;
using GameRandomiser.Core.Persistence;
using GameRandomiser.Core.Population;
using GameRandomiser.Core.Services;
using Xunit;

namespace GameRandomiser.Core.Tests
{
    public class CustomEntryDataTests
    {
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
    }

    public class CustomEntryWheelTests
    {
        private readonly FakeCatalog catalog = new FakeCatalog();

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
    }
}
