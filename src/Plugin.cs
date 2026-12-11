using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using VikingHomage.Configuration;
using VikingHomage.Core;
using VikingHomage.Patches;
using VikingHomage.Spells;
using VikingHomage.UI;
using VikingLib.UI.Hub;

namespace VikingHomage
{
    [BepInPlugin(ModGuid, ModName, ModVersion)]
    [BepInDependency("com.digitalvikings.vikinglib")]
    [BepInDependency(Jotunn.Main.ModGuid)]
    public sealed class VikingHomagePlugin : BaseUnityPlugin
    {
        public const string ModGuid = "com.digitalvikings.vikinghomage";
        public const string ModName = "VikingHomage";
        public const string ModVersion = "0.1.1";

        public static ManualLogSource Log { get; private set; } = null!;

        private Harmony? _harmony;
        private HomageHubTab? _homageHubTab;

        private void Awake()
        {
            Log = Logger;

            ModConfig.Init(Config);
            ModConfig.OnConfigChanged += HandleConfigChanged;

            string pluginDir = Path.GetDirectoryName(Info.Location) ?? Paths.PluginPath;
            OfferingDatabase.Initialize(pluginDir);
            SpellCatalog.Initialize(pluginDir);
            HomageCommands.Register();
            SpellEffectPatches.RegisterDamageHandlers();

            _homageHubTab = new HomageHubTab();
            SyncHubTabRegistration();

            _harmony = new Harmony(ModGuid);
            _harmony.PatchAll();

            Log.LogInfo($"[{ModName}] v{ModVersion} initialized ({OfferingDatabase.Count} whitelisted offerings loaded).");
        }

        private void Update()
        {
            if (OfferingModalUI.IsOpen)
            {
                if (!InventoryGui.IsVisible() || VikingHubRegistry.IsOpen)
                {
                    OfferingModalUI.Hide();
                }
                else
                {
                    OfferingModalUI.UpdateProximity();
                    OfferingModalUI.UpdateVisuals();
                }
            }

            RadialSpellPatch.HandleHotkeyUpdate();
            HomageStatusEffects.UpdateActiveEffects();
            SpellCaster.Update();
            SpellVfxManager.Update();
        }

        private void OnDestroy()
        {
            RadialSpellPatch.Cleanup();
            SpellCaster.Cleanup();
            SpellVfxManager.Cleanup();
            HomageStatusEffects.Cleanup();
            ModConfig.OnConfigChanged -= HandleConfigChanged;
            SpellCatalog.Shutdown();
            OfferingDatabase.Shutdown();
            OfferingModalUI.Destroy();

            VikingHubRegistry.UnregisterTab(HomageHubTab.TabId);
            _homageHubTab?.Dispose();
            _homageHubTab = null;

            _harmony?.UnpatchSelf();
            _harmony = null;
        }

        private void SyncHubTabRegistration()
        {
            if (_homageHubTab == null) return;

            if (ModConfig.Enabled.Value)
            {
                VikingHubRegistry.RegisterTab(_homageHubTab);
            }
            else
            {
                VikingHubRegistry.UnregisterTab(HomageHubTab.TabId);
            }
        }

        private void HandleConfigChanged()
        {
            SyncHubTabRegistration();

            if (VikingHubRegistry.IsOpen)
            {
                VikingHubRegistry.RefreshActiveTab();
            }
        }
    }
}
