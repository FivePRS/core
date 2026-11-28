using Newtonsoft.Json;

namespace FivePRS.Core.Config
{
    public sealed class DepartmentInfo
    {
        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("icon")]
        public string Icon { get; set; } = string.Empty;
    }
}
