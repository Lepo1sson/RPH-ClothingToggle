using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

namespace outfitToggler
{
    [XmlRoot("OutfitMappings")]
    public class OutfitMappingsDocument
    {
        [XmlArray("Components")]
        [XmlArrayItem("Component")]
        public List<OutfitComponentXml> Components { get; set; } = new();
    }

    public class OutfitComponentXml
    {
        [XmlAttribute("name")]
        public string Name { get; set; } = string.Empty;

        [XmlAttribute("defaultOff")]
        public int DefaultOff { get; set; } = -1;

        [XmlAttribute("maleDefaultOff")]
        public int MaleDefaultOff { get; set; } = -1;

        [XmlAttribute("femaleDefaultOff")]
        public int FemaleDefaultOff { get; set; } = -1;

        [XmlArray("Male")]
        [XmlArrayItem("Entry")]
        public List<OutfitMapEntryXml> Male { get; set; } = new();

        [XmlArray("Female")]
        [XmlArrayItem("Entry")]
        public List<OutfitMapEntryXml> Female { get; set; } = new();
    }

    public class OutfitMapEntryXml
    {
        [XmlAttribute("on")]
        public int On { get; set; }

        [XmlAttribute("off")]
        public int Off { get; set; }
    }

    public class OutfitComponentMappings
    {
        public int? DefaultOff { get; set; }
        public int? MaleDefaultOff { get; set; }
        public int? FemaleDefaultOff { get; set; }

        public Dictionary<int, int> Male { get; set; } = new();
        public Dictionary<int, int> Female { get; set; } = new();

        internal int? GetOffDrawable(bool isFemale, int drawable, int? fallback)
        {
            var map = isFemale ? Female : Male;
            if (map.TryGetValue(drawable, out int offDrawable))
                return offDrawable;

            return (isFemale ? FemaleDefaultOff : MaleDefaultOff) ?? DefaultOff ?? fallback;
        }
    }

    public class OutfitMappingsData
    {
        public OutfitComponentMappings Gloves { get; set; } = new();
        public OutfitComponentMappings Bags { get; set; } = new();
        public OutfitComponentMappings Jackets { get; set; } = new();
        public OutfitComponentMappings Glasses { get; set; } = new();
        public OutfitComponentMappings Visor { get; set; } = new();
        public OutfitComponentMappings Hair { get; set; } = new();
        public OutfitComponentMappings Face { get; set; } = new();
        public OutfitComponentMappings Arms { get; set; } = new();
        public OutfitComponentMappings Undershirt { get; set; } = new();
        public OutfitComponentMappings Decals { get; set; } = new();
        public OutfitComponentMappings Bag { get; set; } = new();
        public OutfitComponentMappings Ear { get; set; } = new();
        public OutfitComponentMappings Necklace { get; set; } = new();
        public OutfitComponentMappings Bracelet { get; set; } = new();
        public OutfitComponentMappings Watch { get; set; } = new();
        public OutfitComponentMappings Vest { get; set; } = new();
        public OutfitComponentMappings Mask { get; set; } = new();
        public OutfitComponentMappings Shoes { get; set; } = new();
        public OutfitComponentMappings Hat { get; set; } = new();
        public OutfitComponentMappings Pants { get; set; } = new();
        public OutfitComponentMappings Shirt { get; set; } = new();
    }

    internal static class OutfitMappingsLoader
    {
        private static readonly string[] RequiredComponents =
        {
            "Gloves",
            "Bags",
            "Jackets",
            "Visor",
            "Hair"
        };

        public static OutfitMappingsData Load(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException($"Mapping XML not found: {path}");

            var serializer = new XmlSerializer(typeof(OutfitMappingsDocument));
            using var stream = File.OpenRead(path);

            if (serializer.Deserialize(stream) is not OutfitMappingsDocument document)
                throw new InvalidDataException("Could not deserialize outfit mapping XML.");

            var componentMap = document.Components
                .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (string required in RequiredComponents)
            {
                if (!componentMap.ContainsKey(required))
                    throw new InvalidDataException($"Missing required component mapping: {required}");
            }

            return new OutfitMappingsData
            {
                Gloves = ToRuntime(componentMap["Gloves"]),
                Bags = ToRuntime(componentMap["Bags"]),
                Jackets = ToRuntime(componentMap["Jackets"]),
                Glasses = LoadOptional("Glasses"),
                Visor = ToRuntime(componentMap["Visor"]),
                Hair = ToRuntime(componentMap["Hair"]),
                Face = LoadOptional("Face"),
                Arms = LoadOptional("Arms"),
                Undershirt = LoadOptional("Undershirt"),
                Decals = LoadOptional("Decals"),
                Bag = LoadOptional("Bag"),
                Ear = LoadOptional("Ear"),
                Necklace = LoadOptional("Necklace"),
                Bracelet = LoadOptional("Bracelet"),
                Watch = LoadOptional("Watch"),
                Vest = LoadOptional("Vest"),
                Mask = LoadOptional("Mask"),
                Shoes = LoadOptional("Shoes"),
                Hat = LoadOptional("Hat"),
                Pants = LoadOptional("Pants"),
                Shirt = LoadOptional("Shirt")
            };

            OutfitComponentMappings LoadOptional(string name) =>
                componentMap.TryGetValue(name, out var component)
                    ? ToRuntime(component)
                    : new OutfitComponentMappings();
        }

        private static OutfitComponentMappings ToRuntime(OutfitComponentXml source)
        {
            var result = new OutfitComponentMappings
            {
                DefaultOff = ToDrawable(source.DefaultOff),
                MaleDefaultOff = ToDrawable(source.MaleDefaultOff),
                FemaleDefaultOff = ToDrawable(source.FemaleDefaultOff)
            };

            foreach (var entry in source.Male)
                result.Male[entry.On - 1] = entry.Off - 1;

            foreach (var entry in source.Female)
                result.Female[entry.On - 1] = entry.Off - 1;

            return result;
        }

        private static int? ToDrawable(int value) => value >= 0 ? value - 1 : (int?)null;
    }
}
