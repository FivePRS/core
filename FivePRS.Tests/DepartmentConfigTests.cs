using System;
using System.IO;
using System.Linq;
using FivePRS.Core.Config;
using FivePRS.Core.Models;
using FivePRS.Server;
using Newtonsoft.Json;
using Xunit;

namespace FivePRS.Tests
{
    [CollectionDefinition(Name)]
    public sealed class ConfigCollection
    {
        public const string Name = "Static config";
    }

    [Collection(ConfigCollection.Name)]
    public class DepartmentConfigTests : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), $"fiveprs-dept-{Guid.NewGuid():N}");

        private const string Territories = @"""territories"": [
            { ""id"": ""rione_liberta"", ""name"": ""Rione Liberta"", ""polygon"": [[0,0],[10,0],[10,10]] }
        ]";

        [Fact]
        public void BadAgency_IsSkippedAndTheRestLoads()
        {
            var config = ConfigManager.ParseJurisdictions(@"{ " + Territories + @",
                ""agencies"": [
                    { ""id"": ""cc"", ""name"": ""Comando provinciale Benevento"", ""department"": ""carabinieri"", ""callsignPrefix"": ""CC"", ""territories"": [""rione_liberta""] },
                    { ""id"": ""ems"", ""name"": ""118"", ""department"": ""ems"", ""territories"": [""rione_liberta""] }
                ] }");

            Assert.Single(config.Territories);
            Assert.Equal(new[] { "ems" }, config.Agencies.Select(a => a.Id));
        }

        [Theory]
        [InlineData("police")]
        [InlineData("Police")]
        [InlineData("POLICE")]
        [InlineData(" police ")]
        public void Department_IsCaseInsensitive(string value)
        {
            var config = ConfigManager.ParseJurisdictions(@"{ ""agencies"": [ { ""id"": ""cc"", ""department"": """ + value + @""" } ] }");

            Assert.Equal(Department.Police, config.Agencies.Single().Department);
        }

        [Fact]
        public void Department_AcceptsTheConfiguredDisplayName()
        {
            try
            {
                ConfigManager.LoadDepartmentInfo(Department.Police, @"{ ""name"": ""Carabinieri"", ""icon"": ""https://example.com/cc.png"" }");

                var config = ConfigManager.ParseJurisdictions(@"{ ""agencies"": [ { ""id"": ""cc"", ""name"": ""Comando provinciale Benevento"", ""department"": ""carabinieri"", ""icon"": ""https://example.com/benevento.png"" } ] }");

                Assert.Equal(Department.Police, config.Agencies.Single().Department);
                Assert.Equal("Carabinieri", ConfigManager.DisplayName(Department.Police));
                Assert.Equal("https://example.com/cc.png", ConfigManager.IconFor(Department.Police));
            }
            finally
            {
                ConfigManager.LoadDepartmentInfo(Department.Police, null);
            }
        }

        [Fact]
        public void DepartmentInfo_FallsBackToDefaults()
        {
            ConfigManager.LoadDepartmentInfo(Department.EMS, @"{ ""name"": """", ""icon"": """" }");

            Assert.Equal("EMS", ConfigManager.DisplayName(Department.EMS));
            Assert.Equal(ConfigManager.Settings.Branding.Departments.Ems, ConfigManager.IconFor(Department.EMS));
        }

        [Fact]
        public void DepartmentInfo_WithBrokenJsonKeepsDefaults()
        {
            ConfigManager.LoadDepartmentInfo(Department.Fire, "{ name: ");

            Assert.Equal("Fire", ConfigManager.DisplayName(Department.Fire));
        }

        [Fact]
        public void Agencies_WithoutIdOrDepartmentOrDuplicateIdAreSkipped()
        {
            var config = ConfigManager.ParseJurisdictions(@"{ ""agencies"": [
                { ""name"": ""No id"", ""department"": ""police"" },
                { ""id"": ""nodept"", ""name"": ""No department"" },
                { ""id"": ""lspd"", ""department"": ""police"" },
                { ""id"": ""LSPD"", ""department"": ""fire"" }
            ] }");

            var agency = Assert.Single(config.Agencies);
            Assert.Equal("lspd", agency.Id);
            Assert.Equal("lspd", agency.Name);
        }

        [Fact]
        public void Territories_WithTooFewPointsAreSkipped()
        {
            var config = ConfigManager.ParseJurisdictions(@"{ ""territories"": [
                { ""id"": ""line"", ""polygon"": [[0,0],[1,1]] },
                { ""id"": ""ok"", ""polygon"": [[0,0],[1,0],[1,1]] }
            ] }");

            Assert.Equal(new[] { "ok" }, config.Territories.Select(t => t.Id));
        }

        [Fact]
        public void MissingSections_KeepTheDefaults()
        {
            var config = ConfigManager.ParseJurisdictions(@"{ ""agencies"": [ { ""id"": ""cc"", ""department"": ""police"" } ] }");

            Assert.Equal(new JurisdictionConfig().Territories.Count, config.Territories.Count);
        }

        [Fact]
        public void InvalidJson_UsesDefaults()
        {
            var config = ConfigManager.ParseJurisdictions("{ \"agencies\": [ ");

            Assert.Equal(new JurisdictionConfig().Agencies.Select(a => a.Id), config.Agencies.Select(a => a.Id));
        }

        [Fact]
        public void Icons_IncludeAgencyIcons()
        {
            var original = ConfigManager.Jurisdictions;
            try
            {
                ConfigManager.LoadJurisdictions(@"{ ""agencies"": [ { ""id"": ""CC"", ""department"": ""police"", ""icon"": ""https://example.com/cc.png"" } ] }");

                var icons = ConfigManager.Icons();

                Assert.Equal("https://example.com/cc.png", icons["agency:cc"]);
                Assert.True(icons.ContainsKey("police"));
                Assert.True(icons.ContainsKey("civilian"));
            }
            finally
            {
                ConfigManager.LoadJurisdictions(JsonConvert.SerializeObject(original));
            }
        }

        [Fact]
        public void FrameworkJob_TakesTheDepartmentFromItsAgency()
        {
            var original = ConfigManager.Jurisdictions;
            try
            {
                ConfigManager.LoadJurisdictions(@"{ ""agencies"": [ { ""id"": ""cc"", ""department"": ""police"" } ] }");
                var framework = JsonConvert.DeserializeObject<FrameworkConfig>(@"{ ""jobs"": { ""carabinieri"": { ""agency"": ""cc"" }, ""nowhere"": { ""agency"": ""missing"" } } }")!;

                var match = framework.Resolve("carabinieri", 0, _ => 10);

                Assert.Equal(Department.Police, match!.Department);
                Assert.Equal("cc", match.Agency);
                Assert.Null(framework.Resolve("nowhere", 0, _ => 10));
            }
            finally
            {
                ConfigManager.LoadJurisdictions(JsonConvert.SerializeObject(original));
            }
        }

        [Fact]
        public void ConfigLayout_AddsDepartmentFilesOnce()
        {
            Assert.Equal(3, ConfigLayout.CreateMissingInfo(_directory));
            Assert.Equal(0, ConfigLayout.CreateMissingInfo(_directory));

            var json = File.ReadAllText(Path.Combine(_directory, "config", "departments", "ems", "department.json"));
            Assert.Equal("EMS", JsonConvert.DeserializeObject<DepartmentInfo>(json)!.Name);
        }

        [Fact]
        public void ShippedDepartmentFiles_UseTheDefaultNames()
        {
            foreach (var department in ConfigManager.Departments)
            {
                var path = Path.Combine(RepoRoot(), "config", "departments", ConfigManager.ConfigName(department), "department.json");
                var info = JsonConvert.DeserializeObject<DepartmentInfo>(File.ReadAllText(path))!;
                Assert.Equal(ConfigManager.DefaultName(department), info.Name);
            }
        }

        [Fact]
        public void ShippedJurisdictions_LoadEveryEntry()
        {
            var path = Path.Combine(RepoRoot(), "config", "world", "jurisdictions.json");
            var json = File.ReadAllText(path);

            var config = ConfigManager.ParseJurisdictions(json);

            var raw = Newtonsoft.Json.Linq.JObject.Parse(json);
            Assert.Equal(((Newtonsoft.Json.Linq.JArray)raw["agencies"]!).Count, config.Agencies.Count);
            Assert.Equal(((Newtonsoft.Json.Linq.JArray)raw["territories"]!).Count, config.Territories.Count);
        }

        public void Dispose()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        private static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FivePRS.sln")))
                dir = dir.Parent;
            return dir!.FullName;
        }
    }
}
