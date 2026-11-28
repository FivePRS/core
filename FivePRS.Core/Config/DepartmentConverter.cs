using System;
using System.Linq;
using FivePRS.Core.Models;
using Newtonsoft.Json;

namespace FivePRS.Core.Config
{
    public sealed class DepartmentConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == typeof(Department);

        public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Integer)
            {
                var number = Convert.ToInt32(reader.Value);
                if (Enum.IsDefined(typeof(Department), number)) return (Department)number;
                throw new JsonSerializationException($"{number} is not a department. Use police, ems or fire.");
            }

            if (reader.TokenType == JsonToken.Null) return Department.None;

            var text = Convert.ToString(reader.Value)?.Trim() ?? string.Empty;
            if (ConfigManager.TryParseDepartment(text, out var department)) return department;

            throw new JsonSerializationException(
                $"\"{text}\" is not a department. Use police, ems or fire. To show another name, set it in config/departments/<department>/department.json.");
        }

        public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer) =>
            writer.WriteValue(value is Department department ? ConfigManager.ConfigName(department) : null);
    }
}
