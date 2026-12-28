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
}
