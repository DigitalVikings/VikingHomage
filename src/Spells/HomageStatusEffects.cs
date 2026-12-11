using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using VikingHomage.Configuration;
using VikingHomage.Core;
using VikingHomage.UI;
using VikingLib.Stats;

namespace VikingHomage.Spells
{
    /// <summary>
    /// Registers and updates VikingHomage's 17 duration-based spell status effects and Disfavor,
    /// Heimdall's Vigil through-wall aura renderer, VikingLib stat modifiers, and Water-walk collider.
    /// </summary>
    public static class HomageStatusEffects
    {
        public static readonly int VigilHash = "SE_HomageVigil".GetStableHashCode();
        public static readonly int ShroudHash = "SE_HomageShroud".GetStableHashCode();
        public static readonly int RavensWingsHash = "SE_HomageRavensWings".GetStableHashCode();
        public static readonly int FortuneHash = "SE_HomageFortune".GetStableHashCode();
        public static readonly int ForgefireHash = "SE_HomageForgefire".GetStableHashCode();
        public static readonly int StormcallerHash = "SE_HomageStormcaller".GetStableHashCode();
        public static readonly int ChainLightningHash = "SE_HomageChainLightning".GetStableHashCode();
        public static readonly int ShockwaveHash = "SE_HomageShockwave".GetStableHashCode();
        public static readonly int DreadHash = "SE_HomageDread".GetStableHashCode();
        public static readonly int SteelSkinHash = "SE_HomageSteelSkin".GetStableHashCode();
        public static readonly int BerserkHash = "SE_HomageBerserk".GetStableHashCode();
        public static readonly int FlamebladeHash = "SE_HomageFlameblade".GetStableHashCode();
        public static readonly int FeatherStepHash = "SE_HomageFeatherStep".GetStableHashCode();
        public static readonly int WaterWalkHash = "SE_HomageWaterWalk".GetStableHashCode();
        public static readonly int BifrostArrowHash = "SE_HomageBifrostArrow".GetStableHashCode();
        public static readonly int SanctuaryHash = "SE_HomageSanctuary".GetStableHashCode();
        public static readonly int GreenThumbHash = "SE_HomageGreenThumb".GetStableHashCode();
        public static readonly int RegrowthHash = "SE_HomageRegrowth".GetStableHashCode();
        public static readonly int RegrowthActiveHash = "SE_HomageRegrowthActive".GetStableHashCode();
        public static readonly int KinshipHash = "SE_HomageKinship".GetStableHashCode();
        public static readonly int GoldenHarvestHash = "SE_HomageGoldenHarvest".GetStableHashCode();
        public static readonly int LifesparkHash = "SE_HomageLifespark".GetStableHashCode();

        public static readonly int DisfavorHash = "SE_HomageDisfavor".GetStableHashCode();

        public static readonly int[] AllBlessingHashes =
        {
            VigilHash, ShroudHash, RavensWingsHash, FortuneHash,
            ForgefireHash, StormcallerHash, ChainLightningHash,
            ShockwaveHash, DreadHash, SteelSkinHash, BerserkHash, FlamebladeHash,
            FeatherStepHash, WaterWalkHash, BifrostArrowHash,
            SanctuaryHash, GreenThumbHash, RegrowthHash, KinshipHash, GoldenHarvestHash, LifesparkHash
        };

        private const string SteelSkinOwnerKey = "VikingHomage_SteelSkin";
        private const string FortuneOwnerKey = "VikingHomage_Fortune";
        private const string BerserkOwnerKey = "VikingHomage_Berserk";
        private const string DisfavorOdinOwnerKey = "VikingHomage_DisfavorOdin";
        private const string DisfavorThorOwnerKey = "VikingHomage_DisfavorThor";
        private const string DisfavorTyrOwnerKey = "VikingHomage_DisfavorTyr";
        private const string DisfavorFreyaOwnerKey = "VikingHomage_DisfavorFreya";
        private const string DisfavorHeimdallOwnerKey = "VikingHomage_DisfavorHeimdall";
        private const float DurationSeconds = 600f;
        private const float SightRange = 90f;

        private static GameObject? _waterPlatform;
        private static BoxCollider? _waterCollider;
        private static Material? _auraMaterial;
        private static bool _cameraHooked;
        private static bool _steelSkinStatApplied;
        private static bool _fortuneStatApplied;
        private static bool _berserkStatApplied;
        private static bool _disfavorOdinApplied;
        private static bool _disfavorThorApplied;
        private static bool _disfavorTyrApplied;
        private static bool _disfavorFreyaApplied;
        private static bool _disfavorHeimdallApplied;

        public static void RegisterAll(ObjectDB odb)
        {
            if (odb == null) return;
            Sprite? restedIcon = odb.GetStatusEffect("Rested".GetStableHashCode())?.m_icon;
            Sprite? fallbackIcon = restedIcon ?? WheelSpriteAtlas.Load("hub_homage.png");

            var vigilDef = SpellCatalog.GetById("heimdall_vigil");
            RegisterIfMissing(odb, "SE_HomageVigil", "Vigil", "Nearby creatures glow through terrain.",
                WheelSpriteAtlas.LoadSpellIcon("heimdall_vigil") ?? fallbackIcon,
                vigilDef != null ? vigilDef.DurationSeconds : DurationSeconds);

            var shroudDef = SpellCatalog.GetById("odin_shroud");
            RegisterIfMissing(odb, "SE_HomageShroud", "Shroud", "Undetectable by creatures until you harm one or take damage.",
                WheelSpriteAtlas.LoadSpellIcon("odin_shroud") ?? fallbackIcon,
                shroudDef != null ? shroudDef.DurationSeconds : DurationSeconds);

            var wingsDef = SpellCatalog.GetById("odin_ravens_wings");
            var wings = RegisterIfMissing(odb, "SE_HomageRavensWings", "Raven's Wings", "Glide gently and take no fall damage.",
                WheelSpriteAtlas.LoadSpellIcon("odin_ravens_wings") ?? fallbackIcon,
                wingsDef != null ? wingsDef.DurationSeconds : DurationSeconds);
            if (wings != null)
            {
                wings.m_fallDamageModifier = -1f;
                wings.m_maxMaxFallSpeed = 5f;
            }

            var fortuneDef = SpellCatalog.GetById("odin_fortune");
            float yieldPct = fortuneDef != null ? fortuneDef.YieldBonusPercent : 25f;
            RegisterIfMissing(odb, "SE_HomageFortune", "Fortune", $"+{yieldPct:0}% gathering, mining, woodcutting, and monster drops.",
                WheelSpriteAtlas.LoadSpellIcon("odin_fortune") ?? fallbackIcon,
                fortuneDef != null ? fortuneDef.DurationSeconds : DurationSeconds);

            var forgeDef = SpellCatalog.GetById("thor_forgefire");
            RegisterIfMissing(odb, "SE_HomageForgefire", "Forgefire", "Nearby smelters, kilns, and windmills run faster.",
                WheelSpriteAtlas.LoadSpellIcon("thor_forgefire") ?? fallbackIcon,
                forgeDef != null ? forgeDef.DurationSeconds : DurationSeconds);

            var stormDef = SpellCatalog.GetById("thor_stormcaller");
            RegisterIfMissing(odb, "SE_HomageStormcaller", "Stormcaller", "Favorable winds fill your sails.",
                WheelSpriteAtlas.LoadSpellIcon("thor_stormcaller") ?? fallbackIcon,
                stormDef != null ? stormDef.DurationSeconds : 300f);

            var chainDef = SpellCatalog.GetById("thor_chain_lightning");
            RegisterIfMissing(odb, "SE_HomageChainLightning", "Chain-lightning", "Your next weapon hit on an enemy unleashes Chain-lightning.",
                WheelSpriteAtlas.LoadSpellIcon("thor_chain_lightning") ?? fallbackIcon,
                chainDef != null && chainDef.DurationSeconds > 0f ? chainDef.DurationSeconds : DurationSeconds);

            var shockDef = SpellCatalog.GetById("tyr_shockwave");
            RegisterIfMissing(odb, "SE_HomageShockwave", "Shockwave", "Erupts with a staggering shockwave when enemy damage drops you below 50% health.",
                WheelSpriteAtlas.LoadSpellIcon("tyr_shockwave") ?? fallbackIcon,
                shockDef != null && shockDef.DurationSeconds > 0f ? shockDef.DurationSeconds : DurationSeconds);

            var dreadDef = SpellCatalog.GetById("tyr_dread");
            RegisterIfMissing(odb, "SE_HomageDread", "Dread", "Unleashes a terrifying roar that sends nearby foes fleeing when enemy damage drops you below 50% health.",
                WheelSpriteAtlas.LoadSpellIcon("tyr_dread") ?? fallbackIcon,
                DurationSeconds);

            var steelDef = SpellCatalog.GetById("tyr_steel_skin");
            float steelMult = steelDef != null ? steelDef.PhysicalDamageMultiplier : 0.75f;
            RegisterIfMissing(odb, "SE_HomageSteelSkin", "Steel-skin", $"{(1f - steelMult) * 100f:0}% less physical damage taken.",
                WheelSpriteAtlas.LoadSpellIcon("tyr_steel_skin") ?? fallbackIcon,
                steelDef != null ? steelDef.DurationSeconds : DurationSeconds);

            var berserkDef = SpellCatalog.GetById("tyr_berserk");
            float atkSpdPct = berserkDef != null ? berserkDef.AttackSpeedBonusPercent : 25f;
            float meleePct = berserkDef != null ? berserkDef.MeleeDamageBonusPercent : 25f;
            RegisterIfMissing(odb, "SE_HomageBerserk", "Berserk", $"+{atkSpdPct:0}% attack speed and +{meleePct:0}% melee damage. Refreshes on kill.",
                WheelSpriteAtlas.LoadSpellIcon("tyr_berserk") ?? fallbackIcon,
                berserkDef != null ? berserkDef.DurationSeconds : 60f);

            var flameDef = SpellCatalog.GetById("tyr_flameblade");
            float fireDmg = flameDef != null ? flameDef.FireDamage : 25f;
            RegisterIfMissing(odb, "SE_HomageFlameblade", "Flameblade", $"Melee attacks deal +{fireDmg:0} bonus fire damage.",
                WheelSpriteAtlas.LoadSpellIcon("tyr_flameblade") ?? fallbackIcon,
                flameDef != null ? flameDef.DurationSeconds : DurationSeconds);

            var featherDef = SpellCatalog.GetById("heimdall_feather_step");
            float speedPct = featherDef != null ? featherDef.SpeedBonusPercent : 25f;
            var feather = RegisterIfMissing(odb, "SE_HomageFeatherStep", "Feather-step", $"+{speedPct:0}% movement speed. Removed on taking damage.",
                WheelSpriteAtlas.LoadSpellIcon("heimdall_feather_step") ?? fallbackIcon,
                featherDef != null ? featherDef.DurationSeconds : DurationSeconds);
            if (feather != null)
            {
                feather.m_speedModifier = speedPct / 100f;
            }

            var waterDef = SpellCatalog.GetById("heimdall_water_walk");
            RegisterIfMissing(odb, "SE_HomageWaterWalk", "Water-walk", "Walk across water.",
                WheelSpriteAtlas.LoadSpellIcon("heimdall_water_walk") ?? fallbackIcon,
                waterDef != null ? waterDef.DurationSeconds : DurationSeconds);

            var bifrostDef = SpellCatalog.GetById("heimdall_bifrost_arrow");
            RegisterIfMissing(odb, "SE_HomageBifrostArrow", "Bifrost Arrow", "Your next arrow teleports you where it lands.",
                WheelSpriteAtlas.LoadSpellIcon("heimdall_bifrost_arrow") ?? fallbackIcon,
                bifrostDef != null ? bifrostDef.DurationSeconds : 60f);

            var sanctuaryDef = SpellCatalog.GetById("freya_sanctuary");
            var sanctuary = RegisterIfMissing(odb, "SE_HomageSanctuary", "Sanctuary", "Shielded from rain and cold with gentle restoration outdoors.",
                WheelSpriteAtlas.LoadSpellIcon("freya_sanctuary") ?? fallbackIcon,
                sanctuaryDef != null ? sanctuaryDef.DurationSeconds : DurationSeconds);
            if (sanctuary != null)
            {
                sanctuary.m_healthRegenMultiplier = 1.2f;
                sanctuary.m_staminaRegenMultiplier = 1.2f;
            }

            var greenThumbDef = SpellCatalog.GetById("freya_green_thumb");
            float greenPct = greenThumbDef != null ? greenThumbDef.RemainingTimeReductionPercent : 60f;
            RegisterIfMissing(odb, "SE_HomageGreenThumb", "Green thumb", $"Crops and saplings you plant mature {greenPct:0}% faster.",
                WheelSpriteAtlas.LoadSpellIcon("freya_green_thumb") ?? fallbackIcon,
                greenThumbDef != null && greenThumbDef.DurationSeconds > 0f ? greenThumbDef.DurationSeconds : DurationSeconds);

            var regrowthDef = SpellCatalog.GetById("freya_regrowth");
            float regrowthPct = regrowthDef != null ? regrowthDef.HealPercent : 40f;
            RegisterIfMissing(odb, "SE_HomageRegrowth", "Regrowth", $"Restores {regrowthPct:0}% max health over 15s when enemy damage drops you below 50% health.",
                WheelSpriteAtlas.LoadSpellIcon("freya_regrowth") ?? fallbackIcon,
                regrowthDef != null ? regrowthDef.DurationSeconds : DurationSeconds);

            RegisterIfMissing(odb, "SE_HomageRegrowthActive", "Regrowth (Healing)", $"Restoring {regrowthPct:0}% max health over 15 seconds.",
                WheelSpriteAtlas.LoadSpellIcon("freya_regrowth") ?? fallbackIcon,
                15f);

            var kinshipDef = SpellCatalog.GetById("freya_kinship");
            RegisterIfMissing(odb, "SE_HomageKinship", "Kinship", "Wild tameable beasts are calm and can be hand-fed.",
                WheelSpriteAtlas.LoadSpellIcon("freya_kinship") ?? fallbackIcon,
                kinshipDef != null ? kinshipDef.DurationSeconds : 120f);

            var harvestDef = SpellCatalog.GetById("freya_golden_harvest");
            RegisterIfMissing(odb, "SE_HomageGoldenHarvest", "Golden Harvest", "Automatically gathers ripe crops and pickables nearby.",
                WheelSpriteAtlas.LoadSpellIcon("freya_golden_harvest") ?? fallbackIcon,
                harvestDef != null ? harvestDef.DurationSeconds : 60f);

            var lifesparkDef = SpellCatalog.GetById("freya_lifespark");
            float healPct = lifesparkDef != null ? lifesparkDef.HealPercent : 50f;
            RegisterIfMissing(odb, "SE_HomageLifespark", "Lifespark", $"Prevents fatal damage once, restoring {healPct:0}% health.",
                WheelSpriteAtlas.LoadSpellIcon("freya_lifespark") ?? fallbackIcon,
                lifesparkDef != null ? lifesparkDef.DurationSeconds : DurationSeconds);

            RegisterIfMissing(odb, "SE_HomageDisfavor", "Disfavor",
                "One or more gods disfavor you. Offer homage at a fire to appease them.",
                WheelSpriteAtlas.LoadSpellIcon("divine_disfavor") ?? fallbackIcon, 0f);
        }

        private static SE_Stats? RegisterIfMissing(ObjectDB odb, string name, string displayName, string tooltip, Sprite? icon, float durationSeconds)
        {
            int hash = name.GetStableHashCode();
            StatusEffect? existing = odb.GetStatusEffect(hash);
            if (existing is SE_Stats existingStats)
            {
                if (icon != null) existingStats.m_icon = icon;
                existingStats.m_name = displayName;
                existingStats.m_tooltip = tooltip;
                existingStats.m_ttl = durationSeconds;
                return existingStats;
            }

            var se = ScriptableObject.CreateInstance<SE_Stats>();
            se.name = name;
            se.m_name = displayName;
            se.m_tooltip = tooltip;
            se.m_icon = icon;
            se.m_ttl = durationSeconds;
            odb.m_StatusEffects.Add(se);
            return se;
        }

        public static void UpdateActiveEffects()
        {
            Player? player = Player.m_localPlayer;
            if (player == null)
            {
                SetWaterWalkActive(false, Vector3.zero, 0f);
                SpellVfxManager.UpdateShroudMist(null, false);
                SpellVfxManager.UpdateRavensWingsGliding(null, false);
                SpellVfxManager.UpdateFeatherStepTrail(null, false);
                SpellVfxManager.UpdateWaterWalkRipples(null, false, 0f);
                SpellVfxManager.UpdateFlamebladeVfx(null, false);
                SpellVfxManager.UpdateBifrostBowVfx(null, false);
                SpellVfxManager.UpdateSanctuaryVfx(null, false);
                _steelSkinStatApplied = false;
                _fortuneStatApplied = false;
                _berserkStatApplied = false;
                _disfavorOdinApplied = false;
                _disfavorThorApplied = false;
                _disfavorTyrApplied = false;
                _disfavorFreyaApplied = false;
                _disfavorHeimdallApplied = false;
                return;
            }

            SEMan seman = player.GetSEMan();
            if (seman.HaveStatusEffect(VigilHash) && !_cameraHooked)
            {
                Camera.onPostRender += OnCameraPostRender;
                _cameraHooked = true;
            }

            bool hasSteelSkin = seman.HaveStatusEffect(SteelSkinHash);
            if (hasSteelSkin && !_steelSkinStatApplied)
            {
                float mult = SpellCatalog.GetById("tyr_steel_skin")?.PhysicalDamageMultiplier ?? 0.75f;
                CharacterStatManager.AddModifier(
                    player,
                    StatModifier.Multiplier(CharacterStats.ResistancePhysical, mult, "Steel-skin", null, SteelSkinOwnerKey));
                _steelSkinStatApplied = true;
            }
            else if (!hasSteelSkin && _steelSkinStatApplied)
            {
                CharacterStatManager.RemoveModifiersByOwner(player, SteelSkinOwnerKey);
                _steelSkinStatApplied = false;
            }

            bool hasFortune = seman.HaveStatusEffect(FortuneHash);
            if (hasFortune && !_fortuneStatApplied)
            {
                float mult = 1f + (SpellCatalog.GetById("odin_fortune")?.YieldBonusPercent ?? 25f) / 100f;
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.MonsterDropYield, mult, "Fortune", null, FortuneOwnerKey));
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.ForagingYield, mult, "Fortune", null, FortuneOwnerKey));
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.MiningYield, mult, "Fortune", null, FortuneOwnerKey));
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.WoodcuttingYield, mult, "Fortune", null, FortuneOwnerKey));
                _fortuneStatApplied = true;
            }
            else if (!hasFortune && _fortuneStatApplied)
            {
                CharacterStatManager.RemoveModifiersByOwner(player, FortuneOwnerKey);
                _fortuneStatApplied = false;
            }

            bool hasBerserk = seman.HaveStatusEffect(BerserkHash);
            if (hasBerserk && !_berserkStatApplied)
            {
                var bDef = SpellCatalog.GetById("tyr_berserk");
                float atkMult = 1f + (bDef?.AttackSpeedBonusPercent ?? 25f) / 100f;
                float dmgMult = 1f + (bDef?.MeleeDamageBonusPercent ?? 25f) / 100f;
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.AttackSpeed, atkMult, "Berserk", null, BerserkOwnerKey));
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.DamageMelee, dmgMult, "Berserk", null, BerserkOwnerKey));
                _berserkStatApplied = true;
            }
            else if (!hasBerserk && _berserkStatApplied)
            {
                CharacterStatManager.RemoveModifiersByOwner(player, BerserkOwnerKey);
                _berserkStatApplied = false;
            }

            float waterLevel = ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f;
            bool waterWalkActive = false;
            if (seman.HaveStatusEffect(WaterWalkHash))
            {
                waterWalkActive = player.transform.position.y >= waterLevel - 0.6f && !player.IsCrouching();
                SetWaterWalkActive(waterWalkActive, player.transform.position, waterLevel - 0.1f);
            }
            else
            {
                SetWaterWalkActive(false, Vector3.zero, 0f);
            }

            SpellVfxManager.UpdateShroudMist(player, seman.HaveStatusEffect(ShroudHash));
            SpellVfxManager.UpdateRavensWingsGliding(player, seman.HaveStatusEffect(RavensWingsHash));
            SpellVfxManager.UpdateFeatherStepTrail(player, seman.HaveStatusEffect(FeatherStepHash));
            SpellVfxManager.UpdateWaterWalkRipples(player, waterWalkActive, waterLevel);
            SpellVfxManager.UpdateFlamebladeVfx(player, seman.HaveStatusEffect(FlamebladeHash));
            SpellVfxManager.UpdateBifrostBowVfx(player, seman.HaveStatusEffect(BifrostArrowHash));
            SpellVfxManager.UpdateSanctuaryVfx(player, seman.HaveStatusEffect(SanctuaryHash));

            UpdateDisfavorEffects(player, seman);
        }

        private static void UpdateDisfavorEffects(Player player, SEMan seman)
        {
            bool penaltiesEnabled = ModConfig.Enabled.Value && ModConfig.EnableDisfavorPenalties.Value;

            bool odinDisfavored = penaltiesEnabled && FavorEngine.IsDisfavored(player, DeityId.Odin);
            if (odinDisfavored && !_disfavorOdinApplied)
            {
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.DamagePhysical, 0.90f, "Disfavor", null, DisfavorOdinOwnerKey));
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.DamageElemental, 0.90f, "Disfavor", null, DisfavorOdinOwnerKey));
                _disfavorOdinApplied = true;
            }
            else if (!odinDisfavored && _disfavorOdinApplied)
            {
                CharacterStatManager.RemoveModifiersByOwner(player, DisfavorOdinOwnerKey);
                _disfavorOdinApplied = false;
            }

            bool thorDisfavored = penaltiesEnabled && FavorEngine.IsDisfavored(player, DeityId.Thor);
            if (thorDisfavored && !_disfavorThorApplied)
            {
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.ShipSailSpeed, 0.75f, "Disfavor", null, DisfavorThorOwnerKey));
                _disfavorThorApplied = true;
            }
            else if (!thorDisfavored && _disfavorThorApplied)
            {
                CharacterStatManager.RemoveModifiersByOwner(player, DisfavorThorOwnerKey);
                _disfavorThorApplied = false;
            }

            bool tyrDisfavored = penaltiesEnabled && FavorEngine.IsDisfavored(player, DeityId.Tyr);
            if (tyrDisfavored && !_disfavorTyrApplied)
            {
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.ResistancePhysical, 1.10f, "Disfavor", null, DisfavorTyrOwnerKey));
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.ResistanceElemental, 1.10f, "Disfavor", null, DisfavorTyrOwnerKey));
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.ResistancePoison, 1.10f, "Disfavor", null, DisfavorTyrOwnerKey));
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.ResistanceSpirit, 1.10f, "Disfavor", null, DisfavorTyrOwnerKey));
                _disfavorTyrApplied = true;
            }
            else if (!tyrDisfavored && _disfavorTyrApplied)
            {
                CharacterStatManager.RemoveModifiersByOwner(player, DisfavorTyrOwnerKey);
                _disfavorTyrApplied = false;
            }

            bool freyaDisfavored = penaltiesEnabled && FavorEngine.IsDisfavored(player, DeityId.Freya);
            if (freyaDisfavored && !_disfavorFreyaApplied)
            {
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.HealthRegen, 0.80f, "Disfavor", null, DisfavorFreyaOwnerKey));
                _disfavorFreyaApplied = true;
            }
            else if (!freyaDisfavored && _disfavorFreyaApplied)
            {
                CharacterStatManager.RemoveModifiersByOwner(player, DisfavorFreyaOwnerKey);
                _disfavorFreyaApplied = false;
            }

            bool heimdallDisfavored = penaltiesEnabled && FavorEngine.IsDisfavored(player, DeityId.Heimdall);
            if (heimdallDisfavored && !_disfavorHeimdallApplied)
            {
                CharacterStatManager.AddModifier(player, StatModifier.Multiplier(CharacterStats.StaminaRegen, 0.80f, "Disfavor", null, DisfavorHeimdallOwnerKey));
                _disfavorHeimdallApplied = true;
            }
            else if (!heimdallDisfavored && _disfavorHeimdallApplied)
            {
                CharacterStatManager.RemoveModifiersByOwner(player, DisfavorHeimdallOwnerKey);
                _disfavorHeimdallApplied = false;
            }

            bool anyDisfavored = odinDisfavored || thorDisfavored || tyrDisfavored || freyaDisfavored || heimdallDisfavored;
            SyncStatusEffect(seman, DisfavorHash, anyDisfavored);
            if (anyDisfavored)
            {
                StatusEffect? active = seman.GetStatusEffect(DisfavorHash);
                if (active != null)
                {
                    var names = new List<string>(5);
                    if (odinDisfavored) names.Add("Odin");
                    if (thorDisfavored) names.Add("Thor");
                    if (tyrDisfavored) names.Add("Tyr");
                    if (freyaDisfavored) names.Add("Freya");
                    if (heimdallDisfavored) names.Add("Heimdall");
                    active.m_tooltip = $"Disfavored by: {string.Join(", ", names)}. Offer homage at a fire to appease them.";
                }
            }
        }

        private static void SyncStatusEffect(SEMan seman, int hash, bool shouldHave)
        {
            bool has = seman.HaveStatusEffect(hash);
            if (shouldHave && !has)
            {
                seman.AddStatusEffect(hash);
            }
            else if (!shouldHave && has)
            {
                seman.RemoveStatusEffect(hash);
            }
        }

        public static void Cleanup()
        {
            if (_cameraHooked)
            {
                Camera.onPostRender -= OnCameraPostRender;
                _cameraHooked = false;
            }
            if (Player.m_localPlayer != null)
            {
                if (_steelSkinStatApplied)
                {
                    CharacterStatManager.RemoveModifiersByOwner(Player.m_localPlayer, SteelSkinOwnerKey);
                    _steelSkinStatApplied = false;
                }
                if (_fortuneStatApplied)
                {
                    CharacterStatManager.RemoveModifiersByOwner(Player.m_localPlayer, FortuneOwnerKey);
                    _fortuneStatApplied = false;
                }
                if (_berserkStatApplied)
                {
                    CharacterStatManager.RemoveModifiersByOwner(Player.m_localPlayer, BerserkOwnerKey);
                    _berserkStatApplied = false;
                }
                if (_disfavorOdinApplied)
                {
                    CharacterStatManager.RemoveModifiersByOwner(Player.m_localPlayer, DisfavorOdinOwnerKey);
                    _disfavorOdinApplied = false;
                }
                if (_disfavorThorApplied)
                {
                    CharacterStatManager.RemoveModifiersByOwner(Player.m_localPlayer, DisfavorThorOwnerKey);
                    _disfavorThorApplied = false;
                }
                if (_disfavorTyrApplied)
                {
                    CharacterStatManager.RemoveModifiersByOwner(Player.m_localPlayer, DisfavorTyrOwnerKey);
                    _disfavorTyrApplied = false;
                }
                if (_disfavorFreyaApplied)
                {
                    CharacterStatManager.RemoveModifiersByOwner(Player.m_localPlayer, DisfavorFreyaOwnerKey);
                    _disfavorFreyaApplied = false;
                }
                if (_disfavorHeimdallApplied)
                {
                    CharacterStatManager.RemoveModifiersByOwner(Player.m_localPlayer, DisfavorHeimdallOwnerKey);
                    _disfavorHeimdallApplied = false;
                }
            }
            if (_waterPlatform != null)
            {
                UnityEngine.Object.Destroy(_waterPlatform);
                _waterPlatform = null;
                _waterCollider = null;
            }
            if (_auraMaterial != null)
            {
                UnityEngine.Object.Destroy(_auraMaterial);
                _auraMaterial = null;
            }
        }

        private static void SetWaterWalkActive(bool active, Vector3 playerPos, float y)
        {
            if (!active)
            {
                if (_waterCollider != null) _waterCollider.enabled = false;
                return;
            }

            if (_waterPlatform == null)
            {
                _waterPlatform = new GameObject("VikingHomage_WaterWalkPlatform");
                _waterPlatform.layer = 0;
                _waterCollider = _waterPlatform.AddComponent<BoxCollider>();
                _waterCollider.size = new Vector3(4f, 0.2f, 4f);
            }

            _waterPlatform.transform.position = new Vector3(playerPos.x, y, playerPos.z);
            if (_waterCollider != null) _waterCollider.enabled = true;
        }

        private static void EnsureAuraResources()
        {
            if (_auraMaterial == null)
            {
                Shader shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null) return;
                _auraMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                _auraMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                _auraMaterial.SetInt("_DstBlend", (int)BlendMode.One);
                _auraMaterial.SetInt("_Cull", (int)CullMode.Off);
                _auraMaterial.SetInt("_ZWrite", 0);
                _auraMaterial.SetInt("_ZTest", (int)CompareFunction.Always);
            }
        }

        private static void OnCameraPostRender(Camera cam)
        {
            Player? player = Player.m_localPlayer;
            if (player == null || cam != Utils.GetMainCamera()) return;
            if (!player.GetSEMan().HaveStatusEffect(VigilHash)) return;

            EnsureAuraResources();
            if (_auraMaterial == null) return;

            Vector3 right = cam.transform.right;
            Vector3 up = cam.transform.up;
            Vector3 pPos = player.transform.position;

            _auraMaterial.SetPass(0);
            GL.PushMatrix();
            GL.Begin(GL.TRIANGLES);

            float sightRange = SpellCatalog.GetById("heimdall_vigil")?.Range ?? SightRange;
            List<Character> chars = Character.GetAllCharacters();
            for (int i = 0; i < chars.Count; i++)
            {
                Character c = chars[i];
                if (c == null || c == player || c.IsDead()) continue;
                if (Vector3.Distance(pPos, c.transform.position) > sightRange) continue;

                bool hostile = BaseAI.IsEnemy(player, c);
                Color baseCol = hostile ? new Color(1f, 0.20f, 0.18f, 0.38f) : new Color(0.25f, 0.65f, 1f, 0.36f);

                Collider? col = c.GetCollider();
                float size = col != null ? Mathf.Max(col.bounds.size.x, col.bounds.size.y) : 1.6f;
                float radius = Mathf.Clamp(size * 0.7f, 0.9f, 3.5f);
                DrawFuzzyAura(c.GetCenterPoint(), right, up, radius, baseCol);
            }

            GL.End();
            GL.PopMatrix();
        }

        private static void DrawFuzzyAura(Vector3 center, Vector3 right, Vector3 up, float radius, Color baseCol)
        {
            const int rings = 5;
            const int segs = 16;

            for (int rIdx = 0; rIdx < rings; rIdx++)
            {
                float t0 = (float)rIdx / rings;
                float t1 = (float)(rIdx + 1) / rings;
                float rad0 = radius * t0;
                float rad1 = radius * t1;
                float a0 = baseCol.a * Mathf.Exp(-t0 * t0 * 3.8f) * (1f - t0 * t0);
                float a1 = t1 >= 1f ? 0f : baseCol.a * Mathf.Exp(-t1 * t1 * 3.8f) * (1f - t1 * t1);

                Color c0 = new(baseCol.r, baseCol.g, baseCol.b, a0);
                Color c1 = new(baseCol.r, baseCol.g, baseCol.b, a1);

                for (int s = 0; s < segs; s++)
                {
                    float ang0 = s * (Mathf.PI * 2f / segs);
                    float ang1 = (s + 1) * (Mathf.PI * 2f / segs);
                    Vector3 d0 = right * Mathf.Cos(ang0) + up * Mathf.Sin(ang0);
                    Vector3 d1 = right * Mathf.Cos(ang1) + up * Mathf.Sin(ang1);

                    Vector3 p00 = center + d0 * rad0;
                    Vector3 p10 = center + d0 * rad1;
                    Vector3 p01 = center + d1 * rad0;
                    Vector3 p11 = center + d1 * rad1;

                    GL.Color(c0); GL.Vertex(p00);
                    GL.Color(c1); GL.Vertex(p10);
                    GL.Color(c1); GL.Vertex(p11);

                    GL.Color(c0); GL.Vertex(p00);
                    GL.Color(c1); GL.Vertex(p11);
                    GL.Color(c0); GL.Vertex(p01);
                }
            }
        }
    }
}
