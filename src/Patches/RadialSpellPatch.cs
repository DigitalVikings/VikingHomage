using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Valheim.UI;
using VikingHomage.Configuration;
using VikingHomage.Core;
using VikingHomage.Spells;
using VikingHomage.UI;
using VikingLib.UI.Hub;

namespace VikingHomage.Patches
{
    /// <summary>
    /// Dedicated 2-tier Spell Radial opened via SpellRadialHotkey (default Q),
    /// suppressed while building in placement mode (Hammer/Hoe/Cultivator).
    /// Tier 1: 5 Deities -> Tier 2: Selected Deity's Known Spells.
    /// </summary>
    [HarmonyPatch]
    public static class RadialSpellPatch
    {
        private static readonly DeityId[] DeityOrder = { DeityId.Odin, DeityId.Thor, DeityId.Tyr, DeityId.Heimdall, DeityId.Freya };
        private static readonly string[] DeityKeys = { "odin", "thor", "tyr", "heimdall", "freya" };
        private static readonly PropertyInfo? MaxElementsProp = AccessTools.Property(typeof(RadialBase), "MaxElementsPerLayer");
        private static readonly PropertyInfo? SubTitleProp = AccessTools.Property(typeof(RadialMenuElement), nameof(RadialMenuElement.SubTitle));
        private static readonly MethodInfo? UpdateSegmentInfoMethod = AccessTools.Method(typeof(RadialBase), "UpdateSegmentInfo");
        private static readonly FieldInfo? ElementContainerField = AccessTools.Field(typeof(RadialBase), "m_elementContainer");
        private static readonly FieldInfo? ElementInfoField = AccessTools.Field(typeof(RadialBase), "m_elementInfo");
        private static bool _pendingHomageOpen;
        private static readonly List<Graphic> _hiddenInfoGraphics = new();
        private static GameObject? _tier1ArtOverlay;
        private static readonly Image?[] _tier1SectorDim = new Image?[5];
        private static readonly Image?[] _tier1SectorLit = new Image?[5];
        private static readonly Image?[] _tier1SectorPetrified = new Image?[5];
        private static readonly Image?[] _tier1SectorGlow = new Image?[5];
        private static readonly GroupElement?[] _tier1Elements = new GroupElement?[5];
        private static readonly float[] _tier1ShakeStart = { -10f, -10f, -10f, -10f, -10f };

        [HarmonyPatch(typeof(RadialBase), "SetElementsPerLayer")]
        [HarmonyPrefix]
        private static bool SetElementsPerLayer_Prefix(RadialBase __instance, int count, bool __runOriginal)
        {
            if (!__runOriginal || !ModConfig.Enabled.Value) return true;
            if (__instance.CurrentConfig is HomageDeitiesRadialConfig && count == 5)
            {
                MaxElementsProp?.SetValue(__instance, 5);
                UpdateSegmentInfoMethod?.Invoke(__instance, null);
                __instance.StartOffset = 0;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(RadialBase), nameof(RadialBase.Open))]
        [HarmonyPrefix]
        private static void Open_Prefix(ref IRadialConfig config, ref IRadialConfig? backConfig)
        {
            if (_pendingHomageOpen && config != null && config.GetType().Name != "OpenRadialConfig")
            {
                _pendingHomageOpen = false;
                config = HomageDeitiesRadialConfig.Instance;
                backConfig = null;
            }
        }

        public static void HandleHotkeyUpdate()
        {
            UpdateTier1ArtOverlay();

            if (ModConfig.Enabled == null || !ModConfig.Enabled.Value) return;
            if (ModConfig.SpellRadialHotkey == null) return;
            if (SpellCaster.IsRavenEyeActive || GameCamera.InFreeFly()) return;

            KeyCode hotkey = ModConfig.SpellRadialHotkey.Value;
            if (hotkey == KeyCode.None || !Input.GetKeyDown(hotkey)) return;

            Player? player = Player.m_localPlayer;
            if (player == null || player.IsDead() || player.InCutscene() || player.IsTeleporting() || player.InPlaceMode()) return;
            if (!FavorEngine.HasDefeatedBoss(player, "defeated_eikthyr") && !SpellCatalog.HasAnyUnlocked(player) && !ModConfig.EnableDebugHubButtons.Value) return;

            if (Chat.instance != null && Chat.instance.HasFocus()) return;
            if (Console.IsVisible() || TextInput.IsVisible()) return;
            if (Menu.IsVisible() || Minimap.IsOpen()) return;
            if (InventoryGui.IsVisible() || VikingHubRegistry.IsOpen || OfferingModalUI.IsOpen || StoreGui.IsVisible()) return;

            RadialBase? radial = Hud.instance != null ? Hud.instance.m_radialMenu : null;
            if (radial == null) return;

            if (!radial.Active && AltarInteractionPatch.GetHoveredAltar(player) is Fireplace fp)
            {
                OfferingModalUI.Show(fp);
                return;
            }

            if (radial.Active)
            {
                if (radial.CurrentConfig is HomageDeitiesRadialConfig || radial.CurrentConfig is DeitySpellsRadialConfig)
                {
                    radial.QueuedClose();
                }
            }
            else if (!Hud.IsPieceSelectionVisible() && Hud.instance != null && Hud.instance.m_config != null)
            {
                radial.CanOpen = true;
                _pendingHomageOpen = true;
                radial.Open(Hud.instance.m_config);
                _pendingHomageOpen = false;
            }
        }

        private sealed class HomageDeitiesRadialConfig : IRadialConfig
        {
            public static readonly HomageDeitiesRadialConfig Instance = new();

            public string LocalizedName => "Homage";
            public Sprite? Sprite => WheelSpriteAtlas.Load("hub_homage.png");

            public void InitRadialConfig(RadialBase radial)
            {
                Player? player = Player.m_localPlayer;
                float cap = FavorEngine.GetFavorCap(player);
                float minFavor = FavorEngine.GetMinFavorToCast();
                var list = new List<RadialMenuElement>(DeityOrder.Length);
                for (int i = 0; i < DeityOrder.Length; i++)
                {
                    DeityId deity = DeityOrder[i];
                    GroupElement elem = Object.Instantiate(RadialData.SO.GroupElement);
                    elem.Init(new DeitySpellsRadialConfig(deity), this, radial);
                    if (elem.Icon != null) elem.Icon.enabled = false;
                    if (elem.Background != null) elem.Background.enabled = false;

                    bool awakened = FavorEngine.IsAwakened(player, deity);
                    float favor = FavorEngine.GetFavor(player, deity);
                    string subtitle = !awakened ? "Dormant" : $"{favor:F0} / {cap:F0}";
                    SubTitleProp?.SetValue(elem, subtitle);

                    if (!awakened || favor < minFavor)
                    {
                        int deityIdx = i;
                        elem.CloseOnInteract = () => false;
                        elem.Interact = () =>
                        {
                            _tier1ShakeStart[deityIdx] = Time.unscaledTime;
                            VikingHubTheme.PlaySfx("sfx_unarmed_hit");
                            Player.m_localPlayer?.Message(
                                MessageHud.MessageType.TopLeft,
                                $"Need at least {minFavor:F0} {DeityDefinition.Get(deity).DisplayName} favor to invoke their blessings ({favor:F1}/{minFavor:F0}).");
                            return true;
                        };
                    }

                    _tier1Elements[i] = elem;
                    list.Add(elem);
                }
                radial.ConstructRadial(list);
                EnsureTier1ArtOverlay(radial);
            }
        }

        private static void EnsureTier1ArtOverlay(RadialBase radial)
        {
            Transform? container = ElementContainerField?.GetValue(radial) as Transform;
            Transform parent = container != null && container.parent != null ? container.parent : radial.transform;
            if (_tier1ArtOverlay == null)
            {
                _tier1ArtOverlay = new GameObject("VikingHomage_Tier1ArtOverlay", typeof(RectTransform));
                _tier1ArtOverlay.transform.SetParent(parent, false);
                var rt = _tier1ArtOverlay.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);

                for (int i = 0; i < 5; i++)
                {
                    string key = DeityKeys[i];
                    _tier1SectorDim[i] = CreateOverlaySector($"Tier1_{key}_Dim", _tier1ArtOverlay.transform, $"sector_{key}_dim.png");
                    _tier1SectorLit[i] = CreateOverlaySector($"Tier1_{key}_Lit", _tier1ArtOverlay.transform, $"sector_{key}_lit.png");
                    _tier1SectorPetrified[i] = CreateOverlaySector($"Tier1_{key}_Petrified", _tier1ArtOverlay.transform, $"sector_{key}_petrified.png");
                    _tier1SectorGlow[i] = CreateOverlaySector($"Tier1_{key}_Glow", _tier1ArtOverlay.transform, $"sector_{key}_glow.png");
                }
            }
            else if (_tier1ArtOverlay.transform.parent != parent)
            {
                _tier1ArtOverlay.transform.SetParent(parent, false);
            }

            var overlayRt = _tier1ArtOverlay.GetComponent<RectTransform>();
            if (container is RectTransform crt)
            {
                overlayRt.anchoredPosition = crt.anchoredPosition;
                overlayRt.localScale = crt.localScale;
            }
            else
            {
                overlayRt.anchoredPosition = Vector2.zero;
                overlayRt.localScale = Vector3.one;
            }

            float ringSize = RadialData.SO != null ? RadialData.SO.ElementsDistance * 3.15f : 520f;
            overlayRt.sizeDelta = new Vector2(ringSize, ringSize);

            if (container != null && container.parent == parent)
            {
                _tier1ArtOverlay.transform.SetSiblingIndex(container.GetSiblingIndex() + 1);
            }
            else
            {
                _tier1ArtOverlay.transform.SetAsLastSibling();
            }
            _tier1ArtOverlay.SetActive(true);
        }

        private static Image CreateOverlaySector(string name, Transform parent, string spriteFile)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.sprite = WheelSpriteAtlas.Load(spriteFile);
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.color = Color.clear;
            return img;
        }

        private static void UpdateTier1ArtOverlay()
        {
            RadialBase? radial = Hud.instance != null ? Hud.instance.m_radialMenu : null;
            bool showOverlay = radial != null && radial.Active && radial.CurrentConfig is HomageDeitiesRadialConfig;
            SetElementInfoVisible(radial, !showOverlay);

            if (_tier1ArtOverlay == null) return;
            if (!showOverlay)
            {
                if (_tier1ArtOverlay.activeSelf) _tier1ArtOverlay.SetActive(false);
                return;
            }

            if (!_tier1ArtOverlay.activeSelf) _tier1ArtOverlay.SetActive(true);

            Player? player = Player.m_localPlayer;
            float cap = FavorEngine.GetFavorCap(player);
            float threshold = FavorEngine.GetDisfavorThreshold(player);

            for (int i = 0; i < 5; i++)
            {
                DeityId deity = DeityOrder[i];
                bool awakened = FavorEngine.IsAwakened(player, deity);
                float favor = FavorEngine.GetFavor(player, deity);
                OfferingModalUI.ComputeDeityVisuals(awakened, favor, cap, threshold, out float litAlpha, out float petrifiedAlpha, out Color glowCol);

                bool hovered = _tier1Elements[i] != null && _tier1Elements[i]!.Selected;
                float elemAlpha = _tier1Elements[i] != null ? _tier1Elements[i]!.Alpha : 1f;
                float hoverTint = hovered ? 1.0f : 0.78f;
                Vector3 scale = Vector3.one * (hovered ? 1.04f : 1.0f);

                float shakeElapsed = Time.unscaledTime - _tier1ShakeStart[i];
                Vector2 shakeOffset = Vector2.zero;
                if (shakeElapsed >= 0f && shakeElapsed < 0.38f)
                {
                    float decay = Mathf.Exp(-shakeElapsed * 12f);
                    shakeOffset = new Vector2(
                        Mathf.Sin(shakeElapsed * 55f) * 12f * decay,
                        Mathf.Sin(shakeElapsed * 42f + 0.7f) * 3f * decay);
                }

                Image? dim = _tier1SectorDim[i];
                if (dim != null)
                {
                    dim.color = new Color(hoverTint, hoverTint, hoverTint, elemAlpha);
                    dim.rectTransform.localScale = scale;
                    dim.rectTransform.anchoredPosition = shakeOffset;
                }

                Image? lit = _tier1SectorLit[i];
                if (lit != null)
                {
                    lit.color = new Color(hoverTint, hoverTint, hoverTint, litAlpha * elemAlpha);
                    lit.rectTransform.localScale = scale;
                    lit.rectTransform.anchoredPosition = shakeOffset;
                }

                Image? petrified = _tier1SectorPetrified[i];
                if (petrified != null)
                {
                    petrified.color = new Color(hoverTint, hoverTint, hoverTint, petrifiedAlpha * elemAlpha);
                    petrified.rectTransform.localScale = scale;
                    petrified.rectTransform.anchoredPosition = shakeOffset;
                }

                Image? glow = _tier1SectorGlow[i];
                if (glow != null)
                {
                    float glowAlpha = (hovered ? 1.0f : 0.22f) * glowCol.a * elemAlpha;
                    glow.color = new Color(glowCol.r, glowCol.g, glowCol.b, glowAlpha);
                    glow.rectTransform.localScale = scale;
                    glow.rectTransform.anchoredPosition = shakeOffset;
                }
            }
        }

        private static void SetElementInfoVisible(RadialBase? radial, bool visible)
        {
            if (visible)
            {
                for (int i = 0; i < _hiddenInfoGraphics.Count; i++)
                {
                    if (_hiddenInfoGraphics[i] != null) _hiddenInfoGraphics[i].enabled = true;
                }
                _hiddenInfoGraphics.Clear();
                return;
            }

            if (_hiddenInfoGraphics.Count > 0) return;
            if (radial == null || ElementInfoField?.GetValue(radial) is not MonoBehaviour info) return;

            Transform? container = ElementContainerField?.GetValue(radial) as Transform;
            Graphic[] graphics = info.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                Graphic g = graphics[i];
                if (g == null || !g.enabled) continue;
                if (_tier1ArtOverlay != null && g.transform.IsChildOf(_tier1ArtOverlay.transform)) continue;
                if (container != null && g.transform.IsChildOf(container)) continue;
                g.enabled = false;
                _hiddenInfoGraphics.Add(g);
            }
        }

        public static void Cleanup()
        {
            SetElementInfoVisible(null, true);
            if (_tier1ArtOverlay != null)
            {
                Object.Destroy(_tier1ArtOverlay);
                _tier1ArtOverlay = null;
            }
            for (int i = 0; i < 5; i++)
            {
                _tier1SectorDim[i] = null;
                _tier1SectorLit[i] = null;
                _tier1SectorPetrified[i] = null;
                _tier1SectorGlow[i] = null;
                _tier1Elements[i] = null;
            }
        }

        private sealed class DeitySpellsRadialConfig : IRadialConfig
        {
            private readonly DeityId _deity;

            public DeitySpellsRadialConfig(DeityId deity)
            {
                _deity = deity;
            }

            public string LocalizedName => DeityDefinition.Get(_deity).DisplayName;
            public Sprite? Sprite => WheelSpriteAtlas.Load("hub_homage.png");

            public void InitRadialConfig(RadialBase radial)
            {
                var list = new List<RadialMenuElement>();
                var spells = SpellCatalog.GetKnownByDeity(Player.m_localPlayer, _deity);
                if (spells.Count == 0)
                {
                    Player.m_localPlayer?.Message(
                        MessageHud.MessageType.TopLeft,
                        $"Awaken {DeityDefinition.Get(_deity).DisplayName} at a campfire to learn their blessings.");
                }

                float currentFavor = FavorEngine.GetFavor(Player.m_localPlayer, _deity);
                for (int i = 0; i < spells.Count; i++)
                {
                    SpellDefinition spell = spells[i];
                    GroupElement elem = Object.Instantiate(RadialData.SO.GroupElement);
                    elem.Init(new SpellLeafConfig(spell), null!, radial);
                    SubTitleProp?.SetValue(elem, $"{spell.FavorCost:F0} / {currentFavor:F0}");
                    elem.CloseOnInteract = () => true;
                    elem.Interact = () =>
                    {
                        return SpellCaster.TryCast(Player.m_localPlayer, spell);
                    };
                    list.Add(elem);
                }

                radial.ConstructRadial(list);
            }
        }

        private sealed class SpellLeafConfig : IRadialConfig
        {
            private readonly SpellDefinition _spell;

            public SpellLeafConfig(SpellDefinition spell)
            {
                _spell = spell;
            }

            public string LocalizedName => _spell.DisplayName;
            public Sprite? Sprite => WheelSpriteAtlas.LoadSpellIcon(_spell.Id) ?? WheelSpriteAtlas.Load("hub_homage.png");
            public void InitRadialConfig(RadialBase radial) { }
        }
    }
}
