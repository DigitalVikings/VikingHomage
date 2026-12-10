using System;
using System.Reflection;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VikingHomage.Core;
using VikingHomage.Patches;
using VikingLib.UI.Hub;

namespace VikingHomage.UI
{
    /// <summary>
    /// Circular Ceremonial Blót Wheel opened alongside InventoryGui.
    /// Players click 72-degree deity wedges and drag items from inventory directly into
    /// the central Combustion Bowl to sacrifice them immediately with an ember flare.
    /// </summary>
    public static class OfferingModalUI
    {
        private static readonly FieldInfo? DragItemField = AccessTools.Field(typeof(InventoryGui), "m_dragItem");
        private static readonly FieldInfo? DragInventoryField = AccessTools.Field(typeof(InventoryGui), "m_dragInventory");
        private static readonly FieldInfo? DragAmountField = AccessTools.Field(typeof(InventoryGui), "m_dragAmount");
        private static readonly MethodInfo? SetupDragItemMethod = AccessTools.Method(typeof(InventoryGui), "SetupDragItem");

        private static readonly string[] DeityKeys = { "odin", "thor", "tyr", "heimdall", "freya" };
        private static readonly DeityId[] DeityOrder = { DeityId.Odin, DeityId.Thor, DeityId.Tyr, DeityId.Heimdall, DeityId.Freya };

        private const float WheelSize = 640f;
        private const float BowlSize = 175f;
        private const float MaxAltarDistance = 4.5f;
        private const float FlareDuration = 1.1f;

        private static GameObject? _root;
        private static RectTransform? _wheelRt;
        private static Fireplace? _activeAltar;
        private static float _shakeStartTime = -10f;
        private static bool _holdingBowl;
        private static float _nextHoldSacrificeTime;
        private static DeityId _selectedDeity = DeityId.Odin;
        private static bool _hidCraftingPanel;
        private static bool _hidInfoPanel;
        private static string? _rejectionMessage;

        private static readonly Image[] _sectorDim = new Image[5];
        private static readonly Image[] _sectorLit = new Image[5];
        private static readonly Image[] _sectorGlow = new Image[5];
        private static readonly Image[] _sectorPetrified = new Image[5];
        private static readonly Image[] _affinityGlow = new Image[5];
        private static readonly Image[] _selectGlow = new Image[5];

        private static Image? _bowlEmbersGlow;
        private static float _flareEndTime;
        private static RectTransform? _favorBarFill;
        private static Image? _favorBarFillImg;
        private static Text? _favorBarText;
        private static Text? _rejectionText;

        public static bool IsOpen => _root != null && _root.activeSelf;

        public static void Show(Fireplace altar)
        {
            if (InventoryGui.instance == null) return;

            if (!InventoryGui.IsVisible())
            {
                InventoryGui.instance.Show(null);
            }

            if (InventoryGui.instance.m_crafting != null && InventoryGui.instance.m_crafting.gameObject.activeSelf)
            {
                InventoryGui.instance.m_crafting.gameObject.SetActive(false);
                _hidCraftingPanel = true;
            }

            if (InventoryGui.instance.m_info != null && InventoryGui.instance.m_info.gameObject.activeSelf)
            {
                InventoryGui.instance.m_info.gameObject.SetActive(false);
                _hidInfoPanel = true;
            }

            _activeAltar = altar;
            EnsureBuilt();
            if (_root == null) return;

            _root.transform.SetAsLastSibling();
            _rejectionMessage = null;
            RefreshContents();
            _root.SetActive(true);
        }

        public static void RefreshIfOpen()
        {
            if (IsOpen)
            {
                RefreshContents();
            }
        }

        public static void Hide()
        {
            if (_root != null)
            {
                _root.SetActive(false);
            }
            if (_wheelRt != null)
            {
                _wheelRt.anchoredPosition = new Vector2(0f, -WheelSize * 0.5f);
            }
            _shakeStartTime = -10f;
            RestoreHiddenInventoryPanels();
            _activeAltar = null;
            _rejectionMessage = null;
            _holdingBowl = false;
        }

        public static void UpdateProximity()
        {
            if (!IsOpen) return;

            Player? player = Player.m_localPlayer;
            if (player == null || _activeAltar == null || !_activeAltar.gameObject.activeInHierarchy)
            {
                Hide();
                return;
            }

            if (Vector3.Distance(player.transform.position, _activeAltar.transform.position) > MaxAltarDistance)
            {
                Hide();
            }
        }

        public static void UpdateVisuals()
        {
            if (!IsOpen) return;

            string? draggedPrefab = null;
            if (InventoryGui.instance != null && DragItemField?.GetValue(InventoryGui.instance) is ItemDrop.ItemData dragItem && dragItem.m_dropPrefab != null)
            {
                string candidate = Utils.GetPrefabName(dragItem.m_dropPrefab);
                if (OfferingDatabase.IsWhitelisted(candidate))
                {
                    draggedPrefab = candidate;
                }
            }

            for (int i = 0; i < 5; i++)
            {
                if (_affinityGlow[i] == null) continue;
                float affAlpha = 0f;
                if (!string.IsNullOrEmpty(draggedPrefab) &&
                    OfferingDatabase.TryEvaluateOffering(draggedPrefab, DeityOrder[i], out _, out float mult) &&
                    mult > 1.0f)
                {
                    affAlpha = Mathf.Clamp01((mult - 1.0f) / 0.6f) * 0.75f;
                }
                _affinityGlow[i].color = new Color(1f, 1f, 1f, affAlpha);
            }

            if (_bowlEmbersGlow == null) return;

            float t = Time.unscaledTime;
            float flicker = 0.5f + 0.3f * Mathf.Sin(t * 2.3f) + 0.2f * Mathf.Sin(t * 5.7f + 1.1f);
            float baseMin = draggedPrefab != null ? 0.45f : 0.22f;
            float baseMax = draggedPrefab != null ? 0.75f : 0.48f;
            float alpha = Mathf.Lerp(baseMin, baseMax, Mathf.Clamp01(flicker));

            _bowlEmbersGlow.color = t < _flareEndTime
                ? Color.Lerp(new Color(1f, 0.72f, 0.25f, alpha), new Color(1f, 0.96f, 0.80f, 1f), Mathf.Clamp01((_flareEndTime - t) / FlareDuration) * Mathf.Clamp01((_flareEndTime - t) / FlareDuration))
                : new Color(1f, 0.82f, 0.45f, alpha);

            if (_wheelRt != null)
            {
                float elapsed = t - _shakeStartTime;
                if (elapsed >= 0f && elapsed < 0.45f)
                {
                    float decay = Mathf.Exp(-elapsed * 10f);
                    float ox = Mathf.Sin(elapsed * 55f) * 18f * decay;
                    float oy = Mathf.Sin(elapsed * 42f + 0.7f) * 4f * decay;
                    _wheelRt.anchoredPosition = new Vector2(ox, -WheelSize * 0.5f + oy);
                }
                else
                {
                    _wheelRt.anchoredPosition = new Vector2(0f, -WheelSize * 0.5f);
                }
            }

            if (_holdingBowl)
            {
                if (!Input.GetMouseButton(0))
                {
                    _holdingBowl = false;
                }
                else if (t >= _nextHoldSacrificeTime)
                {
                    _nextHoldSacrificeTime = t + 0.09f;
                    TrySacrificeOneFromCursor();
                }
            }
        }

        public static void Destroy()
        {
            RestoreHiddenInventoryPanels();
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
                _root = null;
            }
            _wheelRt = null;
            _bowlEmbersGlow = null;
            _favorBarFill = null;
            _favorBarFillImg = null;
            _favorBarText = null;
            _rejectionText = null;
            _rejectionMessage = null;
        }

        private static void RestoreHiddenInventoryPanels()
        {
            if (InventoryGui.instance == null) return;

            if (_hidCraftingPanel && InventoryGui.instance.m_crafting != null)
            {
                InventoryGui.instance.m_crafting.gameObject.SetActive(true);
                _hidCraftingPanel = false;
            }

            if (_hidInfoPanel && InventoryGui.instance.m_info != null)
            {
                InventoryGui.instance.m_info.gameObject.SetActive(true);
                _hidInfoPanel = false;
            }
        }

        private static void EnsureBuilt()
        {
            if (_root != null) return;
            if (GUIManager.Instance == null || InventoryGui.instance == null) return;

            Transform parent = InventoryGui.instance.m_player != null && InventoryGui.instance.m_player.parent != null
                ? InventoryGui.instance.m_player.parent
                : InventoryGui.instance.transform;

            _root = new GameObject("VikingHomage_BlotWheelRoot", typeof(RectTransform));
            _root.transform.SetParent(parent, false);
            var rootRt = _root.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0.68f, 0.50f);
            rootRt.anchorMax = new Vector2(0.68f, 0.50f);
            rootRt.sizeDelta = new Vector2(WheelSize, WheelSize + 66f);
            rootRt.anchoredPosition = Vector2.zero;
            _root.SetActive(false);

            // Wheel container (420x420) at top of root with transparent raycast-catching Image
            var wheelObj = new GameObject("BlotWheel", typeof(RectTransform), typeof(Image), typeof(WheelClickTarget));
            wheelObj.transform.SetParent(_root.transform, false);
            var wheelClickImg = wheelObj.GetComponent<Image>();
            wheelClickImg.color = Color.clear;
            wheelClickImg.raycastTarget = true;
            var wheelRt = wheelObj.GetComponent<RectTransform>();
            _wheelRt = wheelRt;
            wheelRt.anchorMin = new Vector2(0.5f, 1f);
            wheelRt.anchorMax = new Vector2(0.5f, 1f);
            wheelRt.sizeDelta = new Vector2(WheelSize, WheelSize);
            wheelRt.anchoredPosition = new Vector2(0f, -WheelSize * 0.5f);

            // 1. 5 Deity sector stacks (dim, lit, glow, petrified)
            for (int i = 0; i < 5; i++)
            {
                string key = DeityKeys[i];
                _sectorDim[i] = CreateFullWheelLayer($"Sector_{key}_Dim", wheelObj.transform, $"sector_{key}_dim.png");
                _sectorLit[i] = CreateFullWheelLayer($"Sector_{key}_Lit", wheelObj.transform, $"sector_{key}_lit.png");
                _sectorGlow[i] = CreateFullWheelLayer($"Sector_{key}_Glow", wheelObj.transform, $"sector_{key}_glow.png");
                _sectorPetrified[i] = CreateFullWheelLayer($"Sector_{key}_Petrified", wheelObj.transform, $"sector_{key}_petrified.png");
            }

            // 2. Directional inner-border affinity glows (behind wooden frame)
            for (int i = 0; i < 5; i++)
            {
                _affinityGlow[i] = CreateFullWheelLayer($"Affinity_{DeityKeys[i]}", wheelObj.transform, $"affinity_{DeityKeys[i]}.png");
            }

            // 3. Active wedge selection perimeter glows (behind wooden frame)
            for (int i = 0; i < 5; i++)
            {
                _selectGlow[i] = CreateFullWheelLayer($"Select_{DeityKeys[i]}", wheelObj.transform, $"select_{DeityKeys[i]}.png");
            }

            // 4. Wheel frame (outer ring + spokes on top of window glows)
            CreateFullWheelLayer("WheelFrame", wheelObj.transform, "wheel_frame.png");

            // 5. Stationary top-layer Combustion Bowl (drop target for instant sacrifice)
            var bowlObj = new GameObject("CombustionBowl", typeof(RectTransform), typeof(Image), typeof(CombustionSlotDropTarget));
            bowlObj.transform.SetParent(wheelObj.transform, false);
            var bowlRt = bowlObj.GetComponent<RectTransform>();
            bowlRt.anchorMin = new Vector2(0.5f, 0.5f);
            bowlRt.anchorMax = new Vector2(0.5f, 0.5f);
            bowlRt.sizeDelta = new Vector2(BowlSize, BowlSize);
            bowlRt.anchoredPosition = Vector2.zero;
            var bowlImg = bowlObj.GetComponent<Image>();
            bowlImg.sprite = WheelSpriteAtlas.Load("combustion_bowl.png");
            bowlImg.preserveAspect = true;

            // Animated glowing ember coals inside bowl
            var embersObj = new GameObject("BowlEmbersGlow", typeof(RectTransform), typeof(Image));
            embersObj.transform.SetParent(bowlObj.transform, false);
            var embersRt = embersObj.GetComponent<RectTransform>();
            embersRt.anchorMin = Vector2.zero;
            embersRt.anchorMax = Vector2.one;
            embersRt.offsetMin = Vector2.zero;
            embersRt.offsetMax = Vector2.zero;
            _bowlEmbersGlow = embersObj.GetComponent<Image>();
            _bowlEmbersGlow.sprite = WheelSpriteAtlas.Load("bowl_embers_glow.png");
            _bowlEmbersGlow.preserveAspect = true;
            _bowlEmbersGlow.raycastTarget = false;

            // Selected deity favor progress bar underneath wheel
            var barObj = new GameObject("FavorProgressBar", typeof(RectTransform), typeof(Image), typeof(Outline));
            barObj.transform.SetParent(_root.transform, false);
            var barRt = barObj.GetComponent<RectTransform>();
            barRt.anchorMin = new Vector2(0.5f, 0f);
            barRt.anchorMax = new Vector2(0.5f, 0f);
            barRt.sizeDelta = new Vector2(380f, 24f);
            barRt.anchoredPosition = new Vector2(0f, 38f);
            barObj.GetComponent<Image>().color = new Color(0.08f, 0.06f, 0.05f, 0.90f);
            var barOutline = barObj.GetComponent<Outline>();
            barOutline.effectColor = new Color(0.55f, 0.42f, 0.24f, 0.85f);
            barOutline.effectDistance = new Vector2(1.5f, -1.5f);

            var fillObj = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillObj.transform.SetParent(barObj.transform, false);
            _favorBarFill = fillObj.GetComponent<RectTransform>();
            _favorBarFill.anchorMin = Vector2.zero;
            _favorBarFill.anchorMax = new Vector2(0f, 1f);
            _favorBarFill.offsetMin = new Vector2(2f, 2f);
            _favorBarFill.offsetMax = new Vector2(-2f, -2f);
            _favorBarFillImg = fillObj.GetComponent<Image>();
            _favorBarFillImg.raycastTarget = false;

            var barTextObj = GUIManager.Instance.CreateText(
                text: string.Empty,
                parent: barObj.transform,
                anchorMin: Vector2.zero,
                anchorMax: Vector2.one,
                position: Vector2.zero,
                font: GUIManager.Instance.AveriaSerif,
                fontSize: 14,
                color: Color.white,
                outline: true,
                outlineColor: Color.black,
                width: 376f,
                height: 22f,
                addContentSizeFitter: false);
            _favorBarText = barTextObj.GetComponent<Text>();
            _favorBarText.alignment = TextAnchor.MiddleCenter;
            _favorBarText.raycastTarget = false;

            // Subtle rejection note (only shown on invalid drop)
            var rejObj = GUIManager.Instance.CreateText(
                text: string.Empty,
                parent: _root.transform,
                anchorMin: new Vector2(0.5f, 0f),
                anchorMax: new Vector2(0.5f, 0f),
                position: new Vector2(0f, 12f),
                font: GUIManager.Instance.AveriaSerif,
                fontSize: 14,
                color: new Color(0.95f, 0.55f, 0.45f, 1f),
                outline: true,
                outlineColor: Color.black,
                width: 360f,
                height: 22f,
                addContentSizeFitter: false);
            _rejectionText = rejObj.GetComponent<Text>();
            _rejectionText.alignment = TextAnchor.MiddleCenter;
        }

        private static Image CreateFullWheelLayer(string name, Transform parent, string spriteFile)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            obj.transform.SetParent(parent, false);
            var rt = obj.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var img = obj.GetComponent<Image>();
            img.sprite = WheelSpriteAtlas.Load(spriteFile);
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        private static void OnWheelPointerDown(PointerEventData eventData, RectTransform wheelRt)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(wheelRt, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                return;
            }

            float r = local.magnitude;
            float rMin = WheelSize * (64f / 512f);
            float rMax = WheelSize * (225f / 512f);
            if (r < rMin || r > rMax) return;

            float thetaCw = (Mathf.Atan2(local.x, local.y) * Mathf.Rad2Deg + 360f) % 360f;
            int idx = Mathf.FloorToInt(((thetaCw + 36f) % 360f) / 72f) % 5;
            _selectedDeity = DeityOrder[idx];
            RefreshContents();
        }

        private static void OnSlotPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || InventoryGui.instance == null) return;

            if (TrySacrificeOneFromCursor())
            {
                _holdingBowl = true;
                _nextHoldSacrificeTime = Time.unscaledTime + 0.20f;
            }
        }

        private static bool TrySacrificeOneFromCursor()
        {
            if (InventoryGui.instance == null) return false;

            var dragItem = DragItemField?.GetValue(InventoryGui.instance) as ItemDrop.ItemData;
            var dragInventory = DragInventoryField?.GetValue(InventoryGui.instance) as Inventory;
            int dragAmount = DragAmountField != null && DragAmountField.GetValue(InventoryGui.instance) is int amt ? amt : 0;

            if (dragItem == null || dragInventory == null || dragAmount <= 0)
            {
                _holdingBowl = false;
                return false;
            }

            Player? player = Player.m_localPlayer;
            string prefabName = dragItem.m_dropPrefab != null ? Utils.GetPrefabName(dragItem.m_dropPrefab) : string.Empty;
            string displayName = Localization.instance != null
                ? Localization.instance.Localize(dragItem.m_shared.m_name)
                : prefabName;

            if (!OfferingDatabase.TryEvaluateOffering(prefabName, _selectedDeity, out float baseVal, out float mult))
            {
                SetupDragItemMethod?.Invoke(InventoryGui.instance, new object?[] { null, null, 1 });
                _holdingBowl = false;
                if (player != null && OfferingDatabase.IsRejectedByDeity(prefabName, _selectedDeity))
                {
                    FavorEngine.RecordDiscovery(player, _selectedDeity, prefabName);
                    _rejectionMessage = $"{_selectedDeity} rejects {displayName}!";
                }
                else
                {
                    _rejectionMessage = $"{displayName} is not accepted by the gods.";
                }

                _holdingBowl = false;
                _shakeStartTime = Time.unscaledTime;
                VikingHubTheme.PlaySfx("sfx_unarmed_hit");
                RefreshContents();
                return false;
            }

            if (player == null || !dragInventory.ContainsItem(dragItem))
            {
                SetupDragItemMethod?.Invoke(InventoryGui.instance, new object?[] { null, null, 1 });
                _holdingBowl = false;
                return false;
            }

            float cap = FavorEngine.GetFavorCap(player);
            if (FavorEngine.GetFavor(player, _selectedDeity) >= cap - 0.01f)
            {
                _rejectionMessage = $"{_selectedDeity} favor is already at maximum ({cap:F0}).";
                _holdingBowl = false;
                _shakeStartTime = Time.unscaledTime;
                VikingHubTheme.PlaySfx("sfx_unarmed_hit");
                RefreshContents();
                return false;
            }

            if (!dragInventory.RemoveItem(dragItem, 1))
            {
                _holdingBowl = false;
                return false;
            }

            int remaining = dragAmount - 1;
            if (remaining > 0 && dragInventory.ContainsItem(dragItem) && dragItem.m_stack > 0)
            {
                DragAmountField?.SetValue(InventoryGui.instance, Mathf.Min(remaining, dragItem.m_stack));
            }
            else
            {
                SetupDragItemMethod?.Invoke(InventoryGui.instance, new object?[] { null, null, 1 });
                _holdingBowl = false;
            }

            _rejectionMessage = null;
            FavorEngine.RecordDiscovery(player, _selectedDeity, prefabName);
            float altarMult = AltarInteractionPatch.GetAltarMultiplier(_activeAltar);
            var result = FavorEngine.ApplyOffering(player, _selectedDeity, baseVal, mult * altarMult, 1);
            if (result.NewFavor >= cap - 0.01f)
            {
                _holdingBowl = false;
            }

            Vector3 vfxPos = _activeAltar != null ? _activeAltar.transform.position + Vector3.up * 0.4f : player.transform.position;
            if (vfxPos != Vector3.zero && ZNetScene.instance != null)
            {
                GameObject? vfxPrefab = ZNetScene.instance.GetPrefab("vfx_Offering");
                if (vfxPrefab != null)
                {
                    GameObject vfx = UnityEngine.Object.Instantiate(vfxPrefab, vfxPos, Quaternion.identity);
                    if (vfx.GetComponent<TimedDestruction>() == null)
                    {
                        UnityEngine.Object.Destroy(vfx, 5f);
                    }
                }
            }

            _flareEndTime = Time.unscaledTime + FlareDuration;
            VikingHubTheme.PlaySfx("sfx_FireAddFuel");

            string reaction = mult >= 1.5f
                ? $"{_selectedDeity} is greatly pleased by {displayName}!"
                : (mult > 1.0f
                    ? $"{_selectedDeity} favors {displayName}."
                    : (mult >= 0.99f
                        ? $"{_selectedDeity} accepts {displayName}."
                        : $"{_selectedDeity} cares little for {displayName}..."));

            string altarTag = altarMult > 1.01f
                ? $" [{AltarInteractionPatch.GetAltarLabel(_activeAltar)} +{Mathf.RoundToInt((altarMult - 1f) * 100f)}%]"
                : string.Empty;
            player.Message(MessageHud.MessageType.TopLeft, $"{reaction} (+{result.Delta:F1} Favor){altarTag}");
            if (VikingHubRegistry.IsOpen)
            {
                VikingHubRegistry.RefreshActiveTab();
            }

            RefreshContents();
            return true;
        }

        private static void RefreshContents()
        {
            if (_root == null || _rejectionText == null)
            {
                return;
            }

            Player? player = Player.m_localPlayer;
            float cap = FavorEngine.GetFavorCap(player);
            float threshold = FavorEngine.GetDisfavorThreshold(player);

            for (int i = 0; i < 5; i++)
            {
                DeityId deity = DeityOrder[i];
                bool awakened = FavorEngine.IsAwakened(player, deity);
                float favor = FavorEngine.GetFavor(player, deity);
                ComputeDeityVisuals(awakened, favor, cap, threshold, out float litAlpha, out float petrifiedAlpha, out Color glowCol);

                _sectorDim[i].color = Color.white;
                _sectorGlow[i].color = new Color(1f, 1f, 1f, 0f);
                _sectorPetrified[i].color = new Color(1f, 1f, 1f, petrifiedAlpha);
                _sectorLit[i].color = new Color(1f, 1f, 1f, litAlpha);

                _selectGlow[i].color = deity == _selectedDeity
                    ? glowCol
                    : Color.clear;
            }

            if (_favorBarFill != null && _favorBarFillImg != null && _favorBarText != null)
            {
                float selFavor = FavorEngine.GetFavor(player, _selectedDeity);
                bool selAwakened = FavorEngine.IsAwakened(player, _selectedDeity);
                bool selDisfavored = selAwakened && FavorEngine.IsDisfavored(player, _selectedDeity);
                float selNorm = cap > 0f ? Mathf.Clamp01(selFavor / cap) : 0f;
                ComputeDeityVisuals(selAwakened, selFavor, cap, threshold, out _, out _, out Color barCol);

                _favorBarFill.anchorMax = new Vector2(selNorm, 1f);
                _favorBarFillImg.color = barCol;
                string stateTag = !selAwakened ? " (Dormant)" : (selDisfavored ? " (Disfavored)" : string.Empty);
                _favorBarText.text = $"{_selectedDeity}: {selFavor:F1} / {cap:F0}{stateTag}";
            }

            _rejectionText.text = _rejectionMessage ?? string.Empty;
        }

        internal static void ComputeDeityVisuals(
            bool awakened,
            float favor,
            float cap,
            float threshold,
            out float litAlpha,
            out float petrifiedAlpha,
            out Color glowColor)
        {
            Color red = new(0.85f, 0.16f, 0.14f, 0.90f);
            Color whiteYellow = new(1.00f, 0.94f, 0.70f, 0.92f);
            Color brightBlue = new(0.35f, 0.78f, 1.00f, 0.95f);

            if (!awakened)
            {
                litAlpha = 0f;
                petrifiedAlpha = 0f;
                glowColor = Color.Lerp(red, whiteYellow, 0.35f);
                return;
            }

            if (favor <= threshold)
            {
                petrifiedAlpha = 1f;
            }
            else
            {
                float u = Mathf.Clamp01((favor - threshold) / 10f);
                petrifiedAlpha = Mathf.Pow(1f - u, 2.5f);
            }

            float castNorm = cap > threshold ? Mathf.Clamp01((favor - threshold) / (cap - threshold)) : 0f;
            litAlpha = favor < threshold ? 0f : Mathf.Lerp(0.40f, 1.0f, castNorm) * (1f - petrifiedAlpha);

            if (favor < threshold)
            {
                glowColor = red;
            }
            else
            {
                Color mid = Color.Lerp(red, whiteYellow, 1f - petrifiedAlpha);
                glowColor = Color.Lerp(mid, brightBlue, Mathf.Clamp01((castNorm - 0.15f) / 0.85f));
            }
        }

        public static void BuildReadOnlyWheel(
            RectTransform container,
            float wheelSize,
            DeityId selectedDeity,
            Action<DeityId> onSelectDeity)
        {
            var wheelObj = new GameObject("BlotWheelReadOnly", typeof(RectTransform), typeof(Image), typeof(ReadOnlyWheelClickTarget));
            wheelObj.transform.SetParent(container, false);
            var clickImg = wheelObj.GetComponent<Image>();
            clickImg.color = Color.clear;
            clickImg.raycastTarget = true;

            var wheelRt = wheelObj.GetComponent<RectTransform>();
            wheelRt.anchorMin = new Vector2(0.5f, 0.5f);
            wheelRt.anchorMax = new Vector2(0.5f, 0.5f);
            wheelRt.sizeDelta = new Vector2(wheelSize, wheelSize);
            wheelRt.anchoredPosition = Vector2.zero;

            var target = wheelObj.GetComponent<ReadOnlyWheelClickTarget>();
            target.WheelSize = wheelSize;
            target.OnSelect = onSelectDeity;

            Player? player = Player.m_localPlayer;
            float cap = FavorEngine.GetFavorCap(player);
            float threshold = FavorEngine.GetDisfavorThreshold(player);

            for (int i = 0; i < 5; i++)
            {
                string key = DeityKeys[i];
                DeityId deity = DeityOrder[i];
                bool awakened = FavorEngine.IsAwakened(player, deity);
                float favor = FavorEngine.GetFavor(player, deity);
                ComputeDeityVisuals(awakened, favor, cap, threshold, out float litAlpha, out float petrifiedAlpha, out Color glowCol);

                CreateFullWheelLayer($"RO_Dim_{key}", wheelObj.transform, $"sector_{key}_dim.png").color = Color.white;
                var litImg = CreateFullWheelLayer($"RO_Lit_{key}", wheelObj.transform, $"sector_{key}_lit.png");
                litImg.color = new Color(1f, 1f, 1f, litAlpha);
                var petImg = CreateFullWheelLayer($"RO_Pet_{key}", wheelObj.transform, $"sector_{key}_petrified.png");
                petImg.color = new Color(1f, 1f, 1f, petrifiedAlpha);

                var selImg = CreateFullWheelLayer($"RO_Sel_{key}", wheelObj.transform, $"select_{key}.png");
                selImg.color = deity == selectedDeity
                    ? glowCol
                    : Color.clear;
            }

            CreateFullWheelLayer("RO_WheelFrame", wheelObj.transform, "wheel_frame.png");

            float bowlSize = wheelSize * (140f / 512f);
            var bowlObj = new GameObject("RO_CombustionBowl", typeof(RectTransform), typeof(Image));
            bowlObj.transform.SetParent(wheelObj.transform, false);
            var bowlRt = bowlObj.GetComponent<RectTransform>();
            bowlRt.anchorMin = new Vector2(0.5f, 0.5f);
            bowlRt.anchorMax = new Vector2(0.5f, 0.5f);
            bowlRt.sizeDelta = new Vector2(bowlSize, bowlSize);
            bowlRt.anchoredPosition = Vector2.zero;
            var bowlImg = bowlObj.GetComponent<Image>();
            bowlImg.sprite = WheelSpriteAtlas.Load("combustion_bowl.png");
            bowlImg.preserveAspect = true;
            bowlImg.raycastTarget = false;
        }

        private sealed class ReadOnlyWheelClickTarget : MonoBehaviour, IPointerDownHandler
        {
            public float WheelSize;
            public Action<DeityId>? OnSelect;

            public void OnPointerDown(PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left || transform is not RectTransform rt) return;
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out Vector2 local)) return;

                float r = local.magnitude;
                if (r < WheelSize * (64f / 512f) || r > WheelSize * (225f / 512f)) return;

                float thetaCw = (Mathf.Atan2(local.x, local.y) * Mathf.Rad2Deg + 360f) % 360f;
                int idx = Mathf.FloorToInt(((thetaCw + 36f) % 360f) / 72f) % 5;
                OnSelect?.Invoke(DeityOrder[idx]);
            }
        }

        private sealed class WheelClickTarget : MonoBehaviour, IPointerDownHandler
        {
            public void OnPointerDown(PointerEventData eventData)
            {
                if (transform is RectTransform rt)
                {
                    OnWheelPointerDown(eventData, rt);
                }
            }
        }

        private sealed class CombustionSlotDropTarget : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            public void OnPointerDown(PointerEventData eventData)
            {
                OnSlotPointerDown(eventData);
            }

            public void OnPointerUp(PointerEventData eventData)
            {
                _holdingBowl = false;
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                _holdingBowl = false;
            }
        }
    }
}
