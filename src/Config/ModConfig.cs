using System;
using BepInEx.Configuration;
using UnityEngine;

namespace VikingHomage.Config
{
    /// <summary>
    /// Server-authoritative BepInEx configuration for VikingHomage.
    /// Follows sequential two-digit section numbering and deterministic ConfigurationManager ordering.
    /// </summary>
    public static class ModConfig
    {
        private const string SectionGeneral = "01 - General";
        private const string SectionFavorEconomy = "02 - Favor Economy";

        // --- 01 - General ---
        public static ConfigEntry<bool> Enabled { get; private set; } = null!;
        public static ConfigEntry<KeyCode> SpellRadialHotkey { get; private set; } = null!;
        public static ConfigEntry<bool> EnableDebugLogging { get; private set; } = null!;
        public static ConfigEntry<bool> EnableDebugHubButtons { get; private set; } = null!;
        public static ConfigEntry<bool> ShowAllSpellsInSpellbook { get; private set; } = null!;

        // --- 02 - Favor Economy ---
        public static ConfigEntry<float> DiminishingExponent { get; private set; } = null!;
        public static ConfigEntry<float> DailyDecayRate { get; private set; } = null!;
        public static ConfigEntry<bool> EnableDormancy { get; private set; } = null!;
        public static ConfigEntry<bool> ShowDisfavorIndicator { get; private set; } = null!;
        public static ConfigEntry<bool> EnableDisfavorPenalties { get; private set; } = null!;
        public static ConfigEntry<float> BaseFavorCap { get; private set; } = null!;
        public static ConfigEntry<float> MinFavorToCast { get; private set; } = null!;
        public static ConfigEntry<bool> EnableBlessingCap { get; private set; } = null!;

        /// <summary>
        /// Fired whenever any configuration entry changes at runtime.
        /// </summary>
        public static event Action? OnConfigChanged;

        public static void Init(ConfigFile config)
        {
            // [01 - General]
            Enabled = Bind(
                config,
                SectionGeneral,
                "Enabled",
                true,
                "Master switch to enable or disable all VikingHomage systems.",
                order: 100,
                isAdminOnly: true);

            SpellRadialHotkey = Bind(
                config,
                SectionGeneral,
                "SpellRadialHotkey",
                KeyCode.Q,
                "Client-side hotkey to open the Spell Radial, or the Blót Wheel Offering Modal when looking at a fire (suppressed while building in placement mode).",
                order: 88,
                isAdminOnly: false);

            EnableDebugLogging = Bind(
                config,
                SectionGeneral,
                "EnableDebugLogging",
                false,
                "If true, logs offering calculations, decay ticks, and RPC sync diagnostics to the BepInEx console.",
                order: 60,
                isAdminOnly: false);

            EnableDebugHubButtons = Bind(
                config,
                SectionGeneral,
                "EnableDebugHubButtons",
                false,
                "If true, displays -10, +10, and Reset favor testing buttons on each deity card inside VikingHub.",
                order: 55,
                isAdminOnly: false);

            ShowAllSpellsInSpellbook = Bind(
                config,
                SectionGeneral,
                "ShowAllSpellsInSpellbook",
                false,
                "If true, displays all spells (including locked ones) in the VikingHub Spellbook instead of only unlocked spells.",
                order: 52,
                isAdminOnly: false);

            // [02 - Favor Economy]
            DiminishingExponent = Bind(
                config,
                SectionFavorEconomy,
                "DiminishingExponent",
                0.0f,
                "Diminishing-returns exponent p in (1 - F / F_cap)^p. Set to 0 for no diminishing returns (default).",
                order: 100,
                acceptableValues: new AcceptableValueRange<float>(0.0f, 4.0f),
                isAdminOnly: true);

            DailyDecayRate = Bind(
                config,
                SectionFavorEconomy,
                "DailyDecayRate",
                0.03f,
                "Exponential daily favor decay rate (1/day). Set to 0 to disable favor decay completely.",
                order: 90,
                acceptableValues: new AcceptableValueRange<float>(0.0f, 0.5f),
                isAdminOnly: true);

            EnableDormancy = Bind(
                config,
                SectionFavorEconomy,
                "EnableDormancy",
                true,
                "If true, deities start Dormant at 0 favor until awakened by their first offering (decay and disfavor are paused while Dormant).",
                order: 80,
                isAdminOnly: true);

            ShowDisfavorIndicator = Bind(
                config,
                SectionFavorEconomy,
                "ShowDisfavorIndicator",
                true,
                "If true, displays visual Disfavored badges and pips in VikingHub when an awakened deity drops below the disfavor threshold.",
                order: 70,
                isAdminOnly: true);

            EnableDisfavorPenalties = Bind(
                config,
                SectionFavorEconomy,
                "EnableDisfavorPenalties",
                true,
                "If true, awakened deities below the Disfavor threshold apply their respective Disfavor status effect penalties.",
                order: 69,
                isAdminOnly: true);

            BaseFavorCap = Bind(
                config,
                SectionFavorEconomy,
                "BaseFavorCap",
                25f,
                "Baseline maximum favor per deity before defeating any Forsaken (+25 per Forsaken slain).",
                order: 68,
                acceptableValues: new AcceptableValueRange<float>(10f, 300f),
                isAdminOnly: true);

            MinFavorToCast = Bind(
                config,
                SectionFavorEconomy,
                "MinFavorToCast",
                30f,
                "Minimum favor required with a deity to open their Tier-2 spell wheel and cast spells (favor points).",
                order: 65,
                acceptableValues: new AcceptableValueRange<float>(0f, 100f),
                isAdminOnly: true);

            EnableBlessingCap = Bind(
                config,
                SectionFavorEconomy,
                "EnableBlessingCap",
                true,
                "Limits simultaneous active deity blessings by boss progression (1 base, 2 after The Elder, 3 after Yagluth). Casting a new blessing replaces the oldest.",
                order: 62,
                isAdminOnly: true);

            config.SettingChanged += (_, _) => OnConfigChanged?.Invoke();
        }

        private static ConfigEntry<T> Bind<T>(
            ConfigFile config,
            string section,
            string key,
            T defaultValue,
            string description,
            int order,
            AcceptableValueBase? acceptableValues = null,
            bool isAdminOnly = false)
        {
            var tags = new VikingLib.Configuration.ConfigurationManagerAttributes
            {
                Order = order,
                Category = section,
                IsAdminOnly = isAdminOnly
            };
            var desc = new ConfigDescription(description, acceptableValues, tags);
            return config.Bind(section, key, defaultValue, desc);
        }
    }
}
