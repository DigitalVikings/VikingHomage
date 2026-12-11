using System;
using HarmonyLib;
using UnityEngine;
using VikingHomage.Configuration;
using VikingHomage.UI;
using VikingLib.UI.Hub;

namespace VikingHomage.Patches
{
    /// <summary>
    /// Hooks Campfires, Hearths, and Bonfires (Fireplace) to allow single-key homage offerings.
    /// </summary>
    [HarmonyPatch]
    public static class AltarInteractionPatch
    {
        public static float GetAltarMultiplier(Fireplace? fp)
        {
            if (fp == null) return 1.0f;
            string name = Utils.GetPrefabName(fp.gameObject);
            if (string.Equals(name, "bonfire", StringComparison.Ordinal)) return 1.30f;
            if (string.Equals(name, "hearth", StringComparison.Ordinal)) return 1.15f;
            return 1.0f;
        }

        public static string GetAltarLabel(Fireplace? fp)
        {
            if (fp == null) return "Campfire";
            string name = Utils.GetPrefabName(fp.gameObject);
            if (string.Equals(name, "bonfire", StringComparison.Ordinal)) return "Bonfire";
            if (string.Equals(name, "hearth", StringComparison.Ordinal)) return "Hearth";
            return "Campfire";
        }

        private static bool IsValidAltar(Fireplace? fp)
        {
            if (fp == null) return false;
            ZNetView nview = fp.GetComponent<ZNetView>();
            return nview != null && nview.IsValid();
        }

        public static Fireplace? GetHoveredAltar(Player? player)
        {
            if (player == null) return null;
            GameObject? hover = player.GetHoverObject();
            Fireplace? fp = hover != null ? hover.GetComponentInParent<Fireplace>() : null;
            return IsValidAltar(fp) ? fp : null;
        }

        [HarmonyPatch(typeof(Fireplace), nameof(Fireplace.GetHoverText))]
        [HarmonyPostfix]
        private static void GetHoverText_Postfix(Fireplace __instance, ref string __result)
        {
            if (!ModConfig.Enabled.Value || !IsValidAltar(__instance)) return;
            if (string.IsNullOrEmpty(__result)) return;
            Player? player = Player.m_localPlayer;
            if (player == null || (!Core.FavorEngine.HasDefeatedBoss(player, "defeated_eikthyr") && !ModConfig.EnableDebugHubButtons.Value)) return;

            string keyLabel = ModConfig.SpellRadialHotkey.Value.ToString();
            string localized = Localization.instance != null
                ? Localization.instance.Localize($"\n[<color=yellow><b>{keyLabel}</b></color>] Offer Homage")
                : $"\n[<color=yellow><b>{keyLabel}</b></color>] Offer Homage";

            __result += localized;
        }

        [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Hide))]
        [HarmonyPostfix]
        private static void InventoryGui_Hide_Postfix()
        {
            if (OfferingModalUI.IsOpen)
            {
                OfferingModalUI.Hide();
            }
        }
    }
}
