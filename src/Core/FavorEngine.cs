using System;
using System.Globalization;
using UnityEngine;
using VikingHomage.Configuration;

namespace VikingHomage.Core
{
    /// <summary>
    /// Computes boss-milestone caps, diminishing-returns favor gains, exponential decay,
    /// visual Disfavor states, and Player.m_customData persistence.
    /// </summary>
    public static class FavorEngine
    {
        public readonly struct OfferingPreview
        {
            public OfferingPreview(float delta, float currentFavor, float newFavor, float cap, float multiplier, bool willAwaken, bool willClearDisfavor)
            {
                Delta = delta;
                CurrentFavor = currentFavor;
                NewFavor = newFavor;
                Cap = cap;
                Multiplier = multiplier;
                WillAwaken = willAwaken;
                WillClearDisfavor = willClearDisfavor;
            }

            public float Delta { get; }
            public float CurrentFavor { get; }
            public float NewFavor { get; }
            public float Cap { get; }
            public float Multiplier { get; }
            public bool WillAwaken { get; }
            public bool WillClearDisfavor { get; }
        }

        private static readonly (string DefeatedKey, string TrophyName, string BossName)[] BossMilestones =
        {
            ("defeated_eikthyr", "TrophyEikthyr", "Eikthyr"),
            ("defeated_gdking", "TrophyTheElder", "The Elder"),
            ("defeated_bonemass", "TrophyBonemass", "Bonemass"),
            ("defeated_dragon", "TrophyDragonQueen", "Moder"),
            ("defeated_goblinking", "TrophyGoblinKing", "Yagluth"),
            ("defeated_queen", "TrophySeekerQueen", "The Queen"),
            ("defeated_fader", "TrophyFader", "Fader"),
            ("defeated_frozenking", "TrophyFrozenKing", "Kall Fimbulbringer")
        };

        private static string AwakenedKey(DeityId deity) => $"VikingHomage_Awakened_{deity}";
        private static string FavorKey(DeityId deity) => $"VikingHomage_Favor_{deity}";
        private static string LastUpdateKey(DeityId deity) => $"VikingHomage_LastUpdate_{deity}";
        private static string DiscoveredKey(DeityId deity) => $"VikingHomage_Discovered_{deity}";

        public static void RecordDiscovery(Player player, DeityId deity, string prefabName)
        {
            if (player == null || string.IsNullOrWhiteSpace(prefabName)) return;

            string key = DiscoveredKey(deity);
            var list = GetDiscoveredPrefabs(player, deity);
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], prefabName, StringComparison.OrdinalIgnoreCase)) return;
            }

            list.Add(prefabName);
            player.m_customData[key] = string.Join(",", list);
        }

        public static System.Collections.Generic.List<string> GetDiscoveredPrefabs(Player? player, DeityId deity)
        {
            var result = new System.Collections.Generic.List<string>();
            if (player == null) return result;

            if (player.m_customData.TryGetValue(DiscoveredKey(deity), out string? raw) && !string.IsNullOrWhiteSpace(raw))
            {
                string[] parts = raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string p = parts[i].Trim();
                    if (!string.IsNullOrEmpty(p)) result.Add(p);
                }
            }
            return result;
        }

        public static int GetMilestoneTier(Player? player)
        {
            if (player == null) return 0;

            int tier = 0;
            var trophies = player.GetTrophies();
            for (int i = 0; i < BossMilestones.Length; i++)
            {
                var (key, trophy, _) = BossMilestones[i];
                if (player.HaveUniqueKey(key) || (trophies != null && trophies.Contains(trophy)))
                {
                    tier++;
                }
            }
            return Mathf.Clamp(tier, 0, BossMilestones.Length);
        }

        private static float GetBaseFavorCap() => ModConfig.BaseFavorCap != null ? ModConfig.BaseFavorCap.Value : 25f;

        public static float GetFavorCap(Player? player) => GetBaseFavorCap() + 25f * GetMilestoneTier(player);

        public static float GetDisfavorThreshold(Player? player) => GetMinFavorToCast();

        public static float GetMinFavorToCast() => ModConfig.MinFavorToCast != null ? ModConfig.MinFavorToCast.Value : 30f;

        public static string GetNextMilestoneLabel(Player? player)
        {
            int tier = GetMilestoneTier(player);
            float baseCap = GetBaseFavorCap();
            if (tier >= BossMilestones.Length) return $"Max Tier ({baseCap + 25f * BossMilestones.Length:F0})";
            float nextCap = baseCap + 25f * (tier + 1);
            return $"Defeat {BossMilestones[tier].BossName} ({nextCap:F0} cap)";
        }

        public static bool HasDefeatedBoss(Player? player, string? bossKey)
        {
            if (string.IsNullOrEmpty(bossKey)) return true;
            if (player == null) return false;

            var trophies = player.GetTrophies();
            for (int i = 0; i < BossMilestones.Length; i++)
            {
                var (key, trophy, _) = BossMilestones[i];
                if (string.Equals(key, bossKey, StringComparison.OrdinalIgnoreCase))
                {
                    return player.HaveUniqueKey(key) || (trophies != null && trophies.Contains(trophy));
                }
            }
            return player.HaveUniqueKey(bossKey);
        }

        public static string GetBossDisplayName(string? bossKey)
        {
            if (string.IsNullOrEmpty(bossKey)) return string.Empty;
            for (int i = 0; i < BossMilestones.Length; i++)
            {
                if (string.Equals(BossMilestones[i].DefeatedKey, bossKey, StringComparison.OrdinalIgnoreCase))
                {
                    return BossMilestones[i].BossName;
                }
            }
            return bossKey!;
        }

        public static int GetBossDifficultyRank(string? bossKey)
        {
            if (string.IsNullOrEmpty(bossKey)) return 0;
            for (int i = 0; i < BossMilestones.Length; i++)
            {
                if (string.Equals(BossMilestones[i].DefeatedKey, bossKey, StringComparison.OrdinalIgnoreCase))
                {
                    return i + 1;
                }
            }
            return 99;
        }

        public static bool IsAwakened(Player? player, DeityId deity)
        {
            if (player == null) return false;
            if (!ModConfig.EnableDormancy.Value) return true;

            return player.m_customData.TryGetValue(AwakenedKey(deity), out string? val) && val == "1";
        }

        public static float GetFavor(Player? player, DeityId deity)
        {
            if (player == null) return 0f;

            float cap = GetFavorCap(player);
            float stored = ReadFloat(player, FavorKey(deity), 0f);
            bool awakened = IsAwakened(player, deity);
            double now = GetWorldTimeSeconds();

            if (!awakened)
            {
                return Mathf.Clamp(stored, 0f, cap);
            }

            float decayRate = ModConfig.DailyDecayRate.Value;
            if (decayRate > 0f && stored > 0f)
            {
                double lastUpdate = ReadDouble(player, LastUpdateKey(deity), now);
                double elapsedSec = Math.Max(0.0, now - lastUpdate);
                if (elapsedSec > 1.0)
                {
                    double dayLen = EnvMan.instance != null && EnvMan.instance.m_dayLengthSec > 0 ? EnvMan.instance.m_dayLengthSec : 1800.0;
                    double elapsedDays = elapsedSec / dayLen;
                    stored *= Mathf.Exp((float)(-decayRate * elapsedDays));
                    if (stored < 0.01f) stored = 0f;
                    WriteState(player, deity, awakened: true, stored, now);
                }
            }

            return Mathf.Clamp(stored, 0f, cap);
        }

        public static bool IsDisfavored(Player? player, DeityId deity)
        {
            if (player == null || !IsAwakened(player, deity)) return false;
            float cap = GetFavorCap(player);
            float threshold = GetDisfavorThreshold(player);
            return cap >= threshold && GetFavor(player, deity) < threshold;
        }

        public static OfferingPreview PreviewOffering(Player player, DeityId deity, float baseValue, float multiplier, int count = 1)
        {
            float cap = GetFavorCap(player);
            float current = GetFavor(player, deity);
            float exponent = ModConfig.DiminishingExponent.Value;
            int iterations = Mathf.Max(1, count);

            float running = current;
            for (int i = 0; i < iterations; i++)
            {
                float ratio = cap > 0f ? Mathf.Clamp01(1f - running / cap) : 0f;
                float dimFactor = exponent <= 0.0001f ? 1f : Mathf.Pow(ratio, exponent);
                float stepDelta = baseValue * multiplier * dimFactor;
                running = Mathf.Clamp(running + stepDelta, 0f, cap);
            }

            float actualDelta = Mathf.Max(0f, running - current);

            bool wasAwakened = IsAwakened(player, deity);
            bool wasDisfavored = wasAwakened && current < GetDisfavorThreshold(player);
            bool willClearDisfavor = wasDisfavored && running >= GetDisfavorThreshold(player);

            return new OfferingPreview(actualDelta, current, running, cap, multiplier, !wasAwakened, willClearDisfavor);
        }

        public static OfferingPreview ApplyOffering(Player player, DeityId deity, float baseValue, float multiplier, int count = 1)
        {
            var preview = PreviewOffering(player, deity, baseValue, multiplier, count);
            WriteState(player, deity, awakened: true, preview.NewFavor, GetWorldTimeSeconds());
            return preview;
        }

        public static float SpendFavor(Player player, DeityId deity, float amount)
        {
            float current = GetFavor(player, deity);
            float next = Mathf.Max(0f, current - Math.Max(0f, amount));
            WriteState(player, deity, IsAwakened(player, deity), next, GetWorldTimeSeconds());
            return next;
        }

        public static float SetFavor(Player player, DeityId deity, float amount)
        {
            float cap = GetFavorCap(player);
            float next = Mathf.Clamp(amount, 0f, cap);
            WriteState(player, deity, awakened: true, next, GetWorldTimeSeconds());
            return next;
        }

        public static void ResetDeity(Player player, DeityId deity)
        {
            WriteState(player, deity, awakened: false, 0f, GetWorldTimeSeconds());
        }

        private static double GetWorldTimeSeconds()
        {
            return ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0.0;
        }

        private static float ReadFloat(Player player, string key, float fallback)
        {
            if (player.m_customData.TryGetValue(key, out string? raw) &&
                float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float val))
            {
                return val;
            }
            return fallback;
        }

        private static double ReadDouble(Player player, string key, double fallback)
        {
            if (player.m_customData.TryGetValue(key, out string? raw) &&
                double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                return val;
            }
            return fallback;
        }

        private static void WriteState(Player player, DeityId deity, bool awakened, float favor, double worldTimeSec)
        {
            player.m_customData[AwakenedKey(deity)] = awakened ? "1" : "0";
            player.m_customData[FavorKey(deity)] = favor.ToString("F3", CultureInfo.InvariantCulture);
            player.m_customData[LastUpdateKey(deity)] = worldTimeSec.ToString("F2", CultureInfo.InvariantCulture);
        }
    }
}
