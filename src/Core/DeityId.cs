using System;

namespace VikingHomage.Core
{
    /// <summary>
    /// The five Norse deities tracked by VikingHomage.
    /// </summary>
    public enum DeityId
    {
        Odin = 0,
        Thor = 1,
        Freya = 2,
        Heimdall = 3,
        Tyr = 4
    }

    /// <summary>
    /// Static display metadata for each deity.
    /// </summary>
    public sealed class DeityDefinition
    {
        public DeityId Id { get; }
        public string DisplayName { get; }
        public string Domain { get; }
        public string PreferredHint { get; }

        private DeityDefinition(DeityId id, string displayName, string domain, string preferredHint)
        {
            Id = id;
            DisplayName = displayName;
            Domain = domain;
            PreferredHint = preferredHint;
        }

        public static readonly DeityDefinition[] All =
        {
            new(DeityId.Odin, "Odin", "Wisdom & Sight", "Deer Trophies, Feathers, Silver"),
            new(DeityId.Thor, "Thor", "Storms & Might", "Troll Trophies, Copper, Black Metal"),
            new(DeityId.Freya, "Freya", "Harvest & Hearth", "Honey, Carrots, Barley, Cloudberries"),
            new(DeityId.Heimdall, "Heimdall", "Watch & Bastion", "Chains, Chitin, Tin, Iron"),
            new(DeityId.Tyr, "Tyr", "Honor & Steel", "Bronze Swords, Fuling Trophies, Iron")
        };

        public static DeityDefinition Get(DeityId id) => All[(int)id];

        public static bool TryParse(string? raw, out DeityId deity)
        {
            if (!string.IsNullOrWhiteSpace(raw) && Enum.TryParse(raw.Trim(), ignoreCase: true, out deity) && Enum.IsDefined(typeof(DeityId), deity))
            {
                return true;
            }

            deity = DeityId.Odin;
            return false;
        }
    }
}
