using System;
using System.Collections.Generic;
using System.Linq;
using FivePRS.Core.Jurisdiction;
using FivePRS.Core.Logging;
using FivePRS.Core.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace FivePRS.Core.Config
{
    public static class ConfigManager
    {
        private static readonly Logger Log = Logger.For("Config");

        public static ResourceSettings     Settings       { get; private set; } = new();
        public static JurisdictionConfig   Jurisdictions  { get; private set; } = new();
        public static LicensesConfig       Licenses       { get; private set; } = new();
        public static StationsConfig       Stations       { get; private set; } = new();
        public static CitationsConfig      Citations      { get; private set; } = new();
        public static FrameworkConfig      Framework      { get; private set; } = new();
        public static TerritoryMap         Territories    { get; private set; } = new(new JurisdictionConfig());

        public static readonly Department[] Departments = { Department.Police, Department.Fire, Department.EMS };

        private static readonly Dictionary<Department, DepartmentLoadoutsConfig> DepartmentLoadouts = new();
        private static readonly Dictionary<Department, DepartmentVehiclesConfig> DepartmentVehicles = new();
        private static readonly Dictionary<Department, RankLadder> DepartmentRanks = new();
        private static readonly Dictionary<Department, DepartmentInfo> DepartmentInfos = new();

        public static string ConfigName(Department department) => department.ToString().ToLowerInvariant();

        public static string DefaultName(Department department) => department.ToString();

        public static string DisplayName(Department department) =>
            DepartmentInfos.TryGetValue(department, out var info) && !string.IsNullOrWhiteSpace(info.Name)
                ? info.Name.Trim()
                : DefaultName(department);

        public static DepartmentInfo DefaultInfo(Department department) => new() { Name = DefaultName(department) };

        public static string IconFor(Department department)
        {
            if (DepartmentInfos.TryGetValue(department, out var info) && !string.IsNullOrWhiteSpace(info.Icon))
                return info.Icon.Trim();

            var branding = Settings.Branding.Departments;
            return department switch
            {
                Department.Police => branding.Police,
                Department.EMS    => branding.Ems,
                Department.Fire   => branding.Fire,
                _                 => branding.Civilian,
            };
        }

        public static string AgencyIconKey(string agencyId) => "agency:" + agencyId.ToLowerInvariant();

        public static Dictionary<string, string> Icons()
        {
            var icons = new Dictionary<string, string>
            {
                ["civilian"] = Settings.Branding.Departments.Civilian,
            };

            foreach (var department in Departments)
                icons[ConfigName(department)] = IconFor(department);

            foreach (var agency in Jurisdictions.Agencies)
            {
                if (!string.IsNullOrWhiteSpace(agency.Icon) && !string.IsNullOrWhiteSpace(agency.Id))
                    icons[AgencyIconKey(agency.Id)] = agency.Icon.Trim();
            }

            return icons;
        }

        public static bool TryParseDepartment(string? text, out Department department)
        {
            department = Department.None;
            if (text is null || string.IsNullOrWhiteSpace(text)) return false;

            var value = text.Trim();
            foreach (var candidate in Departments)
            {
                if (string.Equals(ConfigName(candidate), value, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(DisplayName(candidate), value, StringComparison.OrdinalIgnoreCase))
                {
                    department = candidate;
                    return true;
                }
            }

            return false;
        }

        public static DepartmentLoadoutsConfig LoadoutsFor(Department department) =>
            DepartmentLoadouts.TryGetValue(department, out var config) ? config : DefaultLoadouts(department);

        public static DepartmentVehiclesConfig VehiclesFor(Department department) =>
            DepartmentVehicles.TryGetValue(department, out var config) ? config : DefaultVehicles(department);

        public static RankLadder RanksFor(Department department)
        {
            if (department == Department.None) department = Department.Police;
            if (DepartmentRanks.TryGetValue(department, out var ladder)) return ladder;

            ladder = new RankLadder(DefaultRanks(department));
            DepartmentRanks[department] = ladder;
            return ladder;
        }

        public static void LoadAll(Func<string, string?> readFile)
        {
            string? Read(string path)
            {
                var json = readFile(path);
                if (!string.IsNullOrWhiteSpace(json)) return json;

                var legacy = ConfigFiles.LegacyPathFor(path);
                return legacy is null ? json : readFile(legacy);
            }

            LoadSettings(Read(ConfigFiles.Settings));
            foreach (var department in Departments)
            {
                LoadDepartmentInfo(department, Read(ConfigFiles.Department(department, ConfigFiles.Info)));
                LoadDepartment(department,
                    Read(ConfigFiles.Department(department, ConfigFiles.Ranks)),
                    Read(ConfigFiles.Department(department, ConfigFiles.Loadouts)),
                    Read(ConfigFiles.Department(department, ConfigFiles.Vehicles)));
            }

            LoadJurisdictions(Read(ConfigFiles.Jurisdictions));
            LoadLicenses(Read(ConfigFiles.Licenses));
            LoadStations(Read(ConfigFiles.Stations));
            LoadCitations(Read(ConfigFiles.Citations));
            LoadFramework(Read(ConfigFiles.Framework));
        }

        public static void LoadDepartment(Department department, string? ranksJson, string? loadoutsJson, string? vehiclesJson)
        {
            var name = ConfigName(department);
            DepartmentLoadouts[department] = Populate(loadoutsJson, $"{name}/loadouts.json", () => DefaultLoadouts(department));
            DepartmentVehicles[department] = Populate(vehiclesJson, $"{name}/vehicles.json", () => DefaultVehicles(department));

            var ranks = Populate(ranksJson, $"{name}/ranks.json", () => DefaultRanks(department));
            if (!RankLadder.Valid(ranks).Any())
            {
                Log.Warn($"{name}/ranks.json has no valid ranks, using defaults.");
                ranks = DefaultRanks(department);
            }

            DepartmentRanks[department] = new RankLadder(ranks);
        }

        public static void LoadDepartmentInfo(Department department, string? json)
        {
            var info = DefaultInfo(department);
            if (json is not null && !string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    JsonConvert.PopulateObject(json, info);
                }
                catch (Exception ex)
                {
                    Log.Error($"{ConfigName(department)}/department.json has an error, using the default name and icon", ex);
                    info = DefaultInfo(department);
                }
            }

            DepartmentInfos[department] = info;
        }

        public static DepartmentRanksConfig DefaultRanks(Department department) => department switch
        {
            Department.Fire => DepartmentRanksConfig.Fire(),
            Department.EMS  => DepartmentRanksConfig.Ems(),
            _               => DepartmentRanksConfig.Police(),
        };

        private static DepartmentLoadoutsConfig DefaultLoadouts(Department department) => department switch
        {
            Department.Fire => DepartmentLoadoutsConfig.Fire(),
            Department.EMS  => DepartmentLoadoutsConfig.Ems(),
            _               => new DepartmentLoadoutsConfig(),
        };

        private static DepartmentVehiclesConfig DefaultVehicles(Department department) => department switch
        {
            Department.Fire => DepartmentVehiclesConfig.Fire(),
            Department.EMS  => DepartmentVehiclesConfig.Ems(),
            _               => new DepartmentVehiclesConfig(),
        };

        private static T Populate<T>(string? json, string fileName, Func<T> defaults) where T : class
        {
            if (json is null || string.IsNullOrWhiteSpace(json))
            {
                Log.Warn($"{fileName} is missing or empty, using defaults.");
                return defaults();
            }

            try
            {
                var config = defaults();
                JsonConvert.PopulateObject(json, config);
                Log.Debug($"{fileName} loaded.");
                return config;
            }
            catch (Exception ex)
            {
                Log.Error($"{fileName} has an error, using defaults", ex);
                return defaults();
            }
        }

        public static void LoadSettings(string? json)       => Settings       = Load(json, "settings.json",        Settings);
        public static void LoadLicenses(string? json)       => Licenses       = Load(json, "licenses.json",        Licenses);
        public static void LoadStations(string? json)       => Stations       = Load(json, "stations.json",        Stations);
        public static void LoadCitations(string? json)      => Citations      = Load(json, "citations.json",       Citations);

        public static void LoadFramework(string? json)
        {
            if (json is null || string.IsNullOrWhiteSpace(json))
            {
                Framework = new FrameworkConfig();
                return;
            }

            try
            {
                Framework = JsonConvert.DeserializeObject<FrameworkConfig>(json, new JsonSerializerSettings
                {
                    ObjectCreationHandling = ObjectCreationHandling.Replace,
                }) ?? new FrameworkConfig();
            }
            catch (Exception ex)
            {
                Log.Error("framework.json has an error, using defaults", ex);
                Framework = new FrameworkConfig();
            }
        }

        public static void LoadJurisdictions(string? json)
        {
            Jurisdictions = ParseJurisdictions(json);
            Territories   = new TerritoryMap(Jurisdictions);
        }

        public static JurisdictionConfig ParseJurisdictions(string? json)
        {
            const string File = "jurisdictions.json";
            var config = new JurisdictionConfig();

            if (json is null || string.IsNullOrWhiteSpace(json))
            {
                Log.Warn($"{File} is missing or empty, using defaults.");
                return config;
            }

            JObject root;
            try
            {
                root = JObject.Parse(json);
            }
            catch (Exception ex)
            {
                Log.Error($"{File} is not valid JSON, using defaults", ex);
                return config;
            }

            if (root["territories"] is JArray territories)
            {
                config.Territories = new List<TerritoryDef>();
                var index = 0;
                foreach (var item in territories)
                {
                    index++;
                    var label = EntryLabel(item, "territory", index);
                    try
                    {
                        var territory = item.ToObject<TerritoryDef>();
                        if (territory is null || string.IsNullOrWhiteSpace(territory.Id))
                            Log.Warn($"{File}: skipped {label} because it has no id.");
                        else if (territory.Polygon.Count(point => point.Length >= 2) < 3)
                            Log.Warn($"{File}: skipped {label} because its polygon needs at least 3 points.");
                        else if (config.Territories.Any(t => SameId(t.Id, territory.Id)))
                            Log.Warn($"{File}: skipped {label} because another territory already uses that id.");
                        else
                            config.Territories.Add(territory);
                    }
                    catch (Exception ex)
                    {
                        Log.Warn($"{File}: skipped {label}. {ex.Message}");
                    }
                }
            }

            if (root["agencies"] is JArray agencies)
            {
                config.Agencies = new List<AgencyDef>();
                var index = 0;
                foreach (var item in agencies)
                {
                    index++;
                    var label = EntryLabel(item, "agency", index);
                    try
                    {
                        var agency = item.ToObject<AgencyDef>();
                        if (agency is null || string.IsNullOrWhiteSpace(agency.Id))
                            Log.Warn($"{File}: skipped {label} because it has no id.");
                        else if (agency.Department == Department.None)
                            Log.Warn($"{File}: skipped {label} because it has no department. Use police, ems or fire.");
                        else if (config.Agencies.Any(a => SameId(a.Id, agency.Id)))
                            Log.Warn($"{File}: skipped {label} because another agency already uses that id.");
                        else
                            config.Agencies.Add(agency);
                    }
                    catch (Exception ex)
                    {
                        Log.Warn($"{File}: skipped {label}. {ex.Message}");
                    }
                }
            }

            foreach (var agency in config.Agencies)
            {
                if (string.IsNullOrWhiteSpace(agency.Name)) agency.Name = agency.Id;

                foreach (var territory in agency.Territories)
                {
                    if (!config.Territories.Any(t => SameId(t.Id, territory)))
                        Log.Warn($"{File}: agency \"{agency.Id}\" lists territory \"{territory}\", which is not defined in territories.");
                }
            }

            foreach (var department in Departments)
            {
                if (!config.Agencies.Any(a => a.Department == department))
                    Log.Warn($"{File}: no agency uses the {ConfigName(department)} department, so {DisplayName(department)} units have no agency to pick.");
            }

            Log.Debug($"{File} loaded: {config.Territories.Count} territories, {config.Agencies.Count} agencies.");
            return config;
        }

        private static string EntryLabel(JToken item, string kind, int index)
        {
            var id = (item as JObject)?["id"]?.ToString();
            return string.IsNullOrWhiteSpace(id) ? $"{kind} #{index}" : $"{kind} \"{id}\"";
        }

        private static bool SameId(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static T Load<T>(string? json, string fileName, T fallback) where T : class
        {
            if (json is null || string.IsNullOrWhiteSpace(json))
            {
                Log.Warn($"{fileName} is missing or empty, using defaults.");
                return fallback;
            }

            try
            {
                var result = JsonConvert.DeserializeObject<T>(json) ?? fallback;
                Log.Debug($"{fileName} loaded.");
                return result;
            }
            catch (Exception ex)
            {
                Log.Error($"{fileName} has an error, using defaults", ex);
                return fallback;
            }
        }
    }
}
