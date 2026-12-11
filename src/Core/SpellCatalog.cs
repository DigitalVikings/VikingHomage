using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Jotunn.Entities;
using Jotunn.Managers;
using Jotunn.Utils;
using VikingHomage.Spells;

namespace VikingHomage.Core
{
    public sealed class SpellDefinition
    {
        public string Id { get; }
        public DeityId Deity { get; }
        public string DisplayName { get; }
        public string EmoteName { get; }
        public float FavorCost { get; set; }
        public string? RequiredBossKey { get; set; }
        public float DurationSeconds { get; set; }
        public float Range { get; set; }
        public float BounceRange { get; set; }
        public int Bounces { get; set; }
        public float Damage { get; set; }
        public float Radius { get; set; }
        public int Steps { get; set; }
        public float PhysicalDamageMultiplier { get; set; } = 1f;
        public float StaggerMultiplier { get; set; }
        public float PushForce { get; set; }
        public float SpeedBonusPercent { get; set; }
        public float HealthRegenBonusPercent { get; set; }
        public float RemainingTimeReductionPercent { get; set; }
        public float SpeedMultiplier { get; set; } = 3f;
        public float YieldBonusPercent { get; set; } = 25f;
        public float AttackSpeedBonusPercent { get; set; } = 25f;
        public float MeleeDamageBonusPercent { get; set; } = 25f;
        public float FireDamage { get; set; } = 25f;
        public bool AllowMetals { get; set; }
        public float HealPercent { get; set; } = 50f;
        public string Description { get; private set; } = string.Empty;

        public SpellDefinition(string id, DeityId deity, string displayName, float favorCost, string emoteName, string? requiredBossKey = null)
        {
            Id = id;
            Deity = deity;
            DisplayName = displayName;
            FavorCost = favorCost;
            EmoteName = emoteName;
            RequiredBossKey = requiredBossKey;
        }

        public void RefreshDescription()
        {
            string mins = DurationSeconds >= 60f ? $"{DurationSeconds / 60f:0.#} minutes" : $"{DurationSeconds:0} seconds";
            Description = Id switch
            {
                // Odin
                "odin_ravens_eye" => $"Send your sight soaring above the canopy for up to {mins} (within {Range:0}m) to scout terrain and foes.",
                "odin_shroud" => $"Wrap yourself in Odin's twilight veil for {mins}, moving unseen by beasts and monsters until you strike or suffer a blow.",
                "odin_ravens_wings" => $"Borrow the raven's lightness for {mins}, gliding gently off high peaks and taking no fall damage.",
                "odin_daybreak" => "Invoke the Allfather at dusk or night to banish the darkness and hasten the dawn.",
                "odin_fortune" => $"For {mins}, Odin's favor blesses your spoils, granting +{YieldBonusPercent:0}% gathering, mining, woodcutting, and monster drops.",

                // Thor
                "thor_erosion" => $"Summon a howling tempest that carves high ground within {Radius:0.#}m down to the level beneath your boots.",
                "thor_forgefire" => $"For {mins}, storm-sparks fan nearby smelters, kilns, and windmills within {Radius:0.#}m to {SpeedMultiplier:0.#}x speed.",
                "thor_earthshatter" => $"Strike the earth with thunderous force, dealing {Damage:0} pickaxe damage to rocks and ore veins within {Radius:0.#}m.",
                "thor_reforge" => "Channel Thor's smithing spark to mend your equipped weapon, shield, tools, and armor in the field.",
                "thor_stormcaller" => $"Call a favorable tempest for {mins}, locking the wind directly behind your sails.",
                "thor_chain_lightning" => $"Charge yourself with storm-fire for {mins}; your next weapon hit against an enemy unleashes a {Damage:0} lightning bolt that arcs {Bounces} times from the target.",

                // Tyr
                "tyr_shockwave" => $"Carry Tyr's war-ward for {mins}; when enemy damage drops you below 50% health, unleash a {Radius:0.#}m shockwave dealing {Damage:0} blunt damage and staggering nearby foes.",
                "tyr_dread" => $"Carry Tyr's dread ward for 10 minutes; when enemy damage drops you below 50% health, unleash a terrifying roar that sends lesser foes within {Radius:0.#}m fleeing for {mins}.",
                "tyr_steel_skin" => $"Harden your flesh like forged iron for {mins}, reducing all physical damage taken by {(1f - PhysicalDamageMultiplier) * 100f:0}%.",
                "tyr_berserk" => $"Enter a {mins} battle trance (+{AttackSpeedBonusPercent:0}% attack speed, +{MeleeDamageBonusPercent:0}% melee damage); each kill refreshes the fury.",
                "tyr_flameblade" => $"Wreathe your melee weapon in war-fire for {mins}, adding {FireDamage:0} fire damage to every strike.",

                // Heimdall
                "heimdall_feather_step" => $"Stride with the swiftness of the Bifrost for {mins}, gaining +{SpeedBonusPercent:0}% movement speed until you take damage.",
                "heimdall_water_walk" => $"Walk lightly across open water for {mins} as if upon solid frost.",
                "heimdall_vigil" => $"With the Watchman's gaze for {mins}, nearby creatures within {Range:0}m shimmer through stone and timber—blue for kin, crimson for foes.",
                "heimdall_bifrost_arrow" => $"For {mins}, your next arrow trails a rainbow arc and carries you along the Bifrost to wherever it lands.",
                "heimdall_recall" => "Step onto the Bifrost to return swiftly to your hearth-bed.",

                // Freya
                "freya_sanctuary" => $"Radiate Vanir warmth for {mins}, shielding you from rain and chill while granting gentle restoration outdoors.",
                "freya_green_thumb" => $"For {mins}, every crop and sapling you plant matures {RemainingTimeReductionPercent:0}% faster.",
                "freya_regrowth" => $"Carry Freya's renewal ward for {mins}; when enemy damage drops you below 50% health, restore {HealPercent:0}% of your max health over 15 seconds.",
                "freya_kinship" => $"Calm wild beasts for {mins}, keeping them peaceful unless harmed and letting you hand-feed them directly.",
                "freya_golden_harvest" => $"Walk the fields for {mins} as ripe crops, berries, mushrooms, and flowers within {Radius:0.#}m gather themselves to your hand.",
                "freya_lifespark" => $"Carry Freya's ward for {mins}: should you suffer a mortal blow, instead restore {HealPercent:0}% health and stagger nearby foes.",
                _ => Description
            };
        }
    }

    /// <summary>
    /// Catalog of the 27 deity spells, loaded and synced from DivineSpells.yml.
    /// </summary>
    public static class SpellCatalog
    {
        public static readonly SpellDefinition[] All =
        {
            // Odin (5)
            new("odin_ravens_eye", DeityId.Odin, "Raven's Eye", 5f, "kneel", "defeated_eikthyr") { DurationSeconds = 180f, Range = 300f },
            new("odin_shroud", DeityId.Odin, "Shroud", 20f, "cheer", "defeated_gdking") { DurationSeconds = 600f },
            new("odin_ravens_wings", DeityId.Odin, "Raven's Wings", 15f, "cheer", "defeated_bonemass") { DurationSeconds = 600f },
            new("odin_daybreak", DeityId.Odin, "Daybreak", 10f, "cheer", "defeated_dragon"),
            new("odin_fortune", DeityId.Odin, "Fortune", 16f, "cheer", "defeated_goblinking") { DurationSeconds = 600f, YieldBonusPercent = 25f },

            // Thor (6)
            new("thor_erosion", DeityId.Thor, "Erosion", 12f, "cheer", "defeated_eikthyr") { Radius = 8f, Steps = 6 },
            new("thor_forgefire", DeityId.Thor, "Forgefire", 10f, "cheer", "defeated_gdking") { DurationSeconds = 600f, Radius = 20f, SpeedMultiplier = 3f },
            new("thor_earthshatter", DeityId.Thor, "Earthshatter", 20f, "roar", "defeated_bonemass") { Radius = 10f, Damage = 120f },
            new("thor_reforge", DeityId.Thor, "Reforge", 16f, "cheer", "defeated_dragon"),
            new("thor_stormcaller", DeityId.Thor, "Stormcaller", 15f, "cheer", "defeated_goblinking") { DurationSeconds = 300f },
            new("thor_chain_lightning", DeityId.Thor, "Chain-lightning", 18f, "point", "defeated_queen") { DurationSeconds = 600f, Damage = 80f, Range = 24f, BounceRange = 10f, Bounces = 8 },

            // Tyr (5)
            new("tyr_shockwave", DeityId.Tyr, "Shockwave", 6f, "roar", "defeated_eikthyr") { DurationSeconds = 600f, Damage = 30f, Radius = 7.5f, StaggerMultiplier = 4f, PushForce = 12f },
            new("tyr_dread", DeityId.Tyr, "Dread", 8f, "roar", "defeated_gdking") { Radius = 14f, DurationSeconds = 14f },
            new("tyr_steel_skin", DeityId.Tyr, "Steel-skin", 14f, "roar", "defeated_bonemass") { DurationSeconds = 600f, PhysicalDamageMultiplier = 0.75f },
            new("tyr_berserk", DeityId.Tyr, "Berserk", 10f, "roar", "defeated_dragon") { DurationSeconds = 60f, AttackSpeedBonusPercent = 25f, MeleeDamageBonusPercent = 25f },
            new("tyr_flameblade", DeityId.Tyr, "Flameblade", 18f, "cheer", "defeated_goblinking") { DurationSeconds = 600f, FireDamage = 25f },

            // Heimdall (5)
            new("heimdall_feather_step", DeityId.Heimdall, "Feather-step", 8f, "bow", "defeated_eikthyr") { DurationSeconds = 600f, SpeedBonusPercent = 25f },
            new("heimdall_water_walk", DeityId.Heimdall, "Water-walk", 10f, "bow", "defeated_gdking") { DurationSeconds = 300f },
            new("heimdall_vigil", DeityId.Heimdall, "Vigil", 12f, "bow", "defeated_bonemass") { DurationSeconds = 600f, Range = 90f },
            new("heimdall_bifrost_arrow", DeityId.Heimdall, "Bifrost Arrow", 12f, "cheer", "defeated_dragon") { DurationSeconds = 60f },
            new("heimdall_recall", DeityId.Heimdall, "Recall", 28f, "cheer", "defeated_goblinking") { AllowMetals = false },

            // Freya (6)
            new("freya_sanctuary", DeityId.Freya, "Sanctuary", 15f, "flex", "defeated_eikthyr") { DurationSeconds = 600f },
            new("freya_green_thumb", DeityId.Freya, "Green thumb", 10f, "thumbsup", "defeated_gdking") { DurationSeconds = 600f, RemainingTimeReductionPercent = 60f },
            new("freya_regrowth", DeityId.Freya, "Regrowth", 14f, "flex", "defeated_bonemass") { DurationSeconds = 600f, HealPercent = 40f },
            new("freya_kinship", DeityId.Freya, "Kinship", 10f, "thumbsup", "defeated_dragon") { DurationSeconds = 120f },
            new("freya_golden_harvest", DeityId.Freya, "Golden Harvest", 12f, "thumbsup", "defeated_goblinking") { DurationSeconds = 60f, Radius = 6f },
            new("freya_lifespark", DeityId.Freya, "Lifespark", 20f, "flex", "defeated_queen") { DurationSeconds = 600f, HealPercent = 50f, Radius = 10f }
        };

        private static readonly Dictionary<string, SpellDefinition> ById = new(StringComparer.OrdinalIgnoreCase);
        private static string _rawYaml = string.Empty;
        private static CustomRPC? _syncRpc;

        static SpellCatalog()
        {
            for (int i = 0; i < All.Length; i++)
            {
                All[i].RefreshDescription();
                ById[All[i].Id] = All[i];
            }
        }

        public static SpellDefinition? GetById(string id)
        {
            return !string.IsNullOrEmpty(id) && ById.TryGetValue(id, out SpellDefinition? def) ? def : null;
        }

        public static void Initialize(string pluginDirectory)
        {
            string ymlPath = Path.Combine(pluginDirectory, "DivineSpells.yml");
            if (File.Exists(ymlPath))
            {
                _rawYaml = File.ReadAllText(ymlPath);
            }
            else
            {
                _rawYaml = LoadEmbeddedDefaultYaml() ?? string.Empty;
                if (!string.IsNullOrEmpty(_rawYaml))
                {
                    try
                    {
                        File.WriteAllText(ymlPath, _rawYaml);
                    }
                    catch (Exception ex)
                    {
                        VikingHomagePlugin.Log.LogWarning($"[SpellCatalog] Could not write default DivineSpells.yml: {ex.Message}");
                    }
                }
            }

            if (!string.IsNullOrEmpty(_rawYaml))
            {
                ParseYaml(_rawYaml);
            }

            _syncRpc ??= NetworkManager.Instance.AddRPC("VikingHomage_SyncSpells", OnServerReceiveSpells, OnClientReceiveSpells);
            SynchronizationManager.OnConfigurationSynchronized += OnConfigSynchronized;
        }

        public static void Shutdown()
        {
            SynchronizationManager.OnConfigurationSynchronized -= OnConfigSynchronized;
        }

        private static string? LoadEmbeddedDefaultYaml()
        {
            var asm = typeof(SpellCatalog).Assembly;
            foreach (string name in asm.GetManifestResourceNames())
            {
                if (name.EndsWith(".DivineSpells.yml", StringComparison.OrdinalIgnoreCase))
                {
                    using Stream? stream = asm.GetManifestResourceStream(name);
                    if (stream == null) return null;
                    using var reader = new StreamReader(stream);
                    return reader.ReadToEnd();
                }
            }
            return null;
        }

        private static void OnConfigSynchronized(object sender, ConfigurationSynchronizationEventArgs e)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || _syncRpc == null) return;
            var pkg = new ZPackage();
            pkg.Write(_rawYaml);
            _syncRpc.SendPackage(ZRoutedRpc.Everybody, pkg);
        }

        private static IEnumerator OnServerReceiveSpells(long sender, ZPackage package)
        {
            yield break;
        }

        private static IEnumerator OnClientReceiveSpells(long sender, ZPackage package)
        {
            if (ZNet.instance != null && ZNet.instance.IsServer()) yield break;

            string yaml = package.ReadString();
            if (!string.IsNullOrEmpty(yaml))
            {
                ParseYaml(yaml);
                if (ObjectDB.instance != null)
                {
                    HomageStatusEffects.RegisterAll(ObjectDB.instance);
                }
            }
        }

        private static void ParseYaml(string yaml)
        {
            SpellDefinition? current = null;
            using var reader = new StringReader(yaml);
            string? rawLine;
            while ((rawLine = reader.ReadLine()) != null)
            {
                int commentIdx = rawLine.IndexOf('#');
                string line = commentIdx >= 0 ? rawLine.Substring(0, commentIdx) : rawLine;
                if (string.IsNullOrWhiteSpace(line)) continue;

                int indent = 0;
                while (indent < line.Length && (line[indent] == ' ' || line[indent] == '\t')) indent++;
                string trimmed = line.Trim();

                int colonIdx = trimmed.IndexOf(':');
                if (colonIdx <= 0) continue;

                string key = trimmed.Substring(0, colonIdx).Trim();
                string val = trimmed.Substring(colonIdx + 1).Trim();

                if (indent == 0)
                {
                    current = GetById(key);
                    continue;
                }

                if (current == null) continue;

                switch (key.ToLowerInvariant())
                {
                    case "favor_cost":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float cost))
                            current.FavorCost = Math.Max(0f, cost);
                        break;
                    case "required_boss":
                        current.RequiredBossKey = (string.IsNullOrEmpty(val) || string.Equals(val, "none", StringComparison.OrdinalIgnoreCase)) ? null : val;
                        break;
                    case "duration_seconds":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float dur))
                            current.DurationSeconds = Math.Max(1f, dur);
                        break;
                    case "range":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float rng))
                            current.Range = Math.Max(1f, rng);
                        break;
                    case "bounce_range":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float brng))
                            current.BounceRange = Math.Max(1f, brng);
                        break;
                    case "bounces":
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bounces))
                            current.Bounces = Math.Max(0, bounces);
                        break;
                    case "damage":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float dmg))
                            current.Damage = Math.Max(0f, dmg);
                        break;
                    case "radius":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float rad))
                            current.Radius = Math.Max(0.5f, rad);
                        break;
                    case "steps":
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int steps))
                            current.Steps = Math.Max(1, steps);
                        break;
                    case "physical_damage_multiplier":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float physMult))
                            current.PhysicalDamageMultiplier = Math.Clamp(physMult, 0.05f, 2f);
                        break;
                    case "stagger_multiplier":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float stag))
                            current.StaggerMultiplier = Math.Max(0f, stag);
                        break;
                    case "push_force":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float push))
                            current.PushForce = Math.Max(0f, push);
                        break;
                    case "speed_bonus_percent":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float spd))
                            current.SpeedBonusPercent = Math.Max(0f, spd);
                        break;
                    case "health_regen_bonus_percent":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float regen))
                            current.HealthRegenBonusPercent = Math.Max(0f, regen);
                        break;
                    case "remaining_time_reduction_percent":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float red))
                            current.RemainingTimeReductionPercent = Math.Clamp(red, 0f, 100f);
                        break;
                    case "speed_multiplier":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float sm))
                            current.SpeedMultiplier = Math.Max(1f, sm);
                        break;
                    case "yield_bonus_percent":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float yb))
                            current.YieldBonusPercent = Math.Max(0f, yb);
                        break;
                    case "attack_speed_bonus_percent":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float aspd))
                            current.AttackSpeedBonusPercent = Math.Max(0f, aspd);
                        break;
                    case "melee_damage_bonus_percent":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float mdmg))
                            current.MeleeDamageBonusPercent = Math.Max(0f, mdmg);
                        break;
                    case "fire_damage":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float fdmg))
                            current.FireDamage = Math.Max(0f, fdmg);
                        break;
                    case "allow_metals":
                        if (bool.TryParse(val, out bool am))
                            current.AllowMetals = am;
                        break;
                    case "heal_percent":
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float hp))
                            current.HealPercent = Math.Clamp(hp, 1f, 100f);
                        break;
                }
            }

            for (int i = 0; i < All.Length; i++)
            {
                All[i].RefreshDescription();
            }
        }

        private static string DebugUnlockKey(string spellId) => $"VikingHomage_DebugSpell_{spellId}";

        public static void SetDebugUnlockOverride(Player? player, string spellId, bool forceUnlocked)
        {
            if (player == null || string.IsNullOrEmpty(spellId)) return;
            player.m_customData[DebugUnlockKey(spellId)] = forceUnlocked ? "1" : "0";
        }

        public static bool IsUnlocked(Player? player, SpellDefinition spell)
        {
            if (player != null && player.m_customData.TryGetValue(DebugUnlockKey(spell.Id), out string? ov))
            {
                if (ov == "1") return true;
                if (ov == "0") return false;
            }
            return FavorEngine.IsAwakened(player, spell.Deity) && FavorEngine.HasDefeatedBoss(player, spell.RequiredBossKey);
        }

        public static bool HasAnyUnlocked(Player? player)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (IsUnlocked(player, All[i])) return true;
            }
            return false;
        }

        public static List<SpellDefinition> GetKnownSpells(Player? player)
        {
            var list = new List<SpellDefinition>(All.Length);
            for (int i = 0; i < All.Length; i++)
            {
                if (IsUnlocked(player, All[i]))
                {
                    list.Add(All[i]);
                }
            }
            return list;
        }

        public static List<SpellDefinition> GetAllByDeity(DeityId deity)
        {
            var filtered = new List<SpellDefinition>();
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].Deity == deity)
                {
                    filtered.Add(All[i]);
                }
            }
            SortByUnlockDifficulty(filtered);
            return filtered;
        }

        public static List<SpellDefinition> GetKnownByDeity(Player? player, DeityId deity)
        {
            var known = GetKnownSpells(player);
            var filtered = new List<SpellDefinition>();
            for (int i = 0; i < known.Count; i++)
            {
                if (known[i].Deity == deity)
                {
                    filtered.Add(known[i]);
                }
            }
            SortByUnlockDifficulty(filtered);
            return filtered;
        }

        private static void SortByUnlockDifficulty(List<SpellDefinition> list)
        {
            list.Sort((a, b) =>
            {
                int rankCmp = FavorEngine.GetBossDifficultyRank(a.RequiredBossKey)
                    .CompareTo(FavorEngine.GetBossDifficultyRank(b.RequiredBossKey));
                if (rankCmp != 0) return rankCmp;
                int costCmp = a.FavorCost.CompareTo(b.FavorCost);
                if (costCmp != 0) return costCmp;
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });
        }
    }
}
