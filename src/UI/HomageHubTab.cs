#nullable enable
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VikingHomage.Configuration;
using VikingHomage.Core;
using VikingLib.UI.Hub;
using VikingLib.UI.Hub.Core;
using VikingLib.UI.Hub.Rendering;

namespace VikingHomage.UI
{
    /// <summary>
    /// Unified Homage tab hosted inside VikingLib's VikingHubDialog.
    /// Features Overview (Blót Wheel selector + deity card + spellbook button)
    /// and Offerings (discovered per-deity offerings ledger).
    /// </summary>
    public sealed class HomageHubTab : IStructuredHubTab, IDisposable
    {
        public const string TabId = "homage";

        public string Id => TabId;
        public string DisplayName => "Homage";
        public int SortOrder => 40;
        public Sprite? HubIcon => _hubIcon ??= VikingHubTheme.LoadEmbeddedSprite(typeof(HomageHubTab).Assembly, "hub_homage.png");

        private static Sprite? _hubIcon;

        private enum SubView
        {
            Overview = 0,
            Offerings = 1,
            Spellbook = 2
        }

        private SubView _activeSubView = SubView.Overview;
        private DeityId _selectedDeity = DeityId.Odin;

        public HubPortalSummary GetPortalSummary()
        {
            Player? player = Player.m_localPlayer;
            if (player == null)
            {
                return new HubPortalSummary(
                    statusLine: "No active character",
                    subtitle: "Deity favor, dormancy & campfire offerings.");
            }

            if (!FavorEngine.HasDefeatedBoss(player, "defeated_eikthyr") && !ModConfig.EnableDebugHubButtons.Value)
            {
                return new HubPortalSummary(
                    statusLine: "Defeat Eikthyr to unlock",
                    subtitle: "Homage becomes active once Eikthyr is defeated.");
            }

            int awakenedCount = 0;
            bool anyDisfavored = false;
            var pips = new List<HubPortalPip>(DeityDefinition.All.Length);

            for (int i = 0; i < DeityDefinition.All.Length; i++)
            {
                DeityDefinition def = DeityDefinition.All[i];
                bool awakened = FavorEngine.IsAwakened(player, def.Id);
                bool disfavored = awakened && ModConfig.ShowDisfavorIndicator.Value && FavorEngine.IsDisfavored(player, def.Id);

                if (awakened) awakenedCount++;
                if (disfavored) anyDisfavored = true;

                string? tone = !awakened ? null : (disfavored ? "negative" : "positive");
                pips.Add(new HubPortalPip(def.DisplayName, isFilled: awakened, toneKey: tone));
            }

            return new HubPortalSummary(
                statusLine: $"{awakenedCount}/5 Awakened",
                alertBadge: anyDisfavored ? "Disfavored" : null,
                subtitle: "Deity favor, dormancy & campfire offerings.",
                pips: pips);
        }

        public HubView BuildView(HubViewContext ctx)
        {
            var view = new HubView
            {
                ViewTitle = "Homage",
                ShowBackToHub = true
            };

            Player? player = Player.m_localPlayer;
            if (player != null && !FavorEngine.HasDefeatedBoss(player, "defeated_eikthyr") && !ModConfig.EnableDebugHubButtons.Value)
            {
                var lockedScroll = new ScrollColumnNode { Id = "HomageLockedScroll", ItemGap = 14f };
                var lockedCard = new CardNode
                {
                    Id = "HomageLockedCard",
                    Title = "The Gods Do Not Yet Watch",
                    Subtitle = "Defeat Eikthyr to awaken Divine Homage"
                };
                lockedCard.Children.Add(new TextNode
                {
                    Text = $"The Homage system, Blót Wheel offerings, and the Spell Radial ({ModConfig.SpellRadialHotkey.Value}) only become active once you have defeated Eikthyr.\n\nSlay the first Forsaken and Hugin will bring word when the gods turn their gaze toward you."
                });
                lockedScroll.Children.Add(lockedCard);
                view.Root = lockedScroll;
                return view;
            }

            float cap = FavorEngine.GetFavorCap(player);
            float threshold = FavorEngine.GetDisfavorThreshold(player);
            string nextMilestone = FavorEngine.GetNextMilestoneLabel(player);
            float decayPct = ModConfig.DailyDecayRate.Value * 100f;

            var subTabBar = new SubTabBarNode
            {
                Id = "HomageSubTabs",
                SummaryText = player == null ? "No active character" : $"{_selectedDeity} Selected  •  Cap {cap:F0}",
                OnTabSelected = tabId =>
                {
                    SubView next = tabId.ToLowerInvariant() switch
                    {
                        "offerings" => SubView.Offerings,
                        "spellbook" => SubView.Spellbook,
                        _ => SubView.Overview
                    };
                    if (_activeSubView != next)
                    {
                        _activeSubView = next;
                        ctx.RequestRebuild();
                    }
                }
            };
            subTabBar.Tabs.Add(new FilterChip("overview", "Overview", _activeSubView == SubView.Overview));
            subTabBar.Tabs.Add(new FilterChip("offerings", "Offerings", _activeSubView == SubView.Offerings));
            subTabBar.Tabs.Add(new FilterChip("spellbook", "Spellbook", _activeSubView == SubView.Spellbook));

            var wheelNode = new CustomViewNode
            {
                Id = "HomageWheelSelector",
                MinHeight = 460f,
                RenderInto = rt =>
                {
                    OfferingModalUI.BuildReadOnlyWheel(rt, 440f, _selectedDeity, deity =>
                    {
                        _selectedDeity = deity;
                        VikingHubTheme.PlaySfx("sfx_gui_select");
                        ctx.RequestRebuild();
                    });
                }
            };

            DeityDefinition def = DeityDefinition.Get(_selectedDeity);
            HubNode detailPane = _activeSubView switch
            {
                SubView.Offerings => BuildOfferingsDetail(player, def),
                SubView.Spellbook => BuildSpellbookDetail(ctx, player, def),
                _ => BuildOverviewDetail(ctx, player, def, cap, threshold, nextMilestone, decayPct)
            };

            var masterDetail = new MasterDetailNode
            {
                Id = "HomageMasterDetail",
                MasterRatio = 0.48f,
                Master = wheelNode,
                Detail = detailPane
            };

            view.Root = new SplitPaneNode
            {
                Id = "HomageRoot",
                Horizontal = false,
                SplitRatio = 0.001f,
                First = subTabBar,
                Second = masterDetail
            };

            return view;
        }

        private static HubNode BuildOverviewDetail(
            HubViewContext ctx,
            Player? player,
            DeityDefinition def,
            float cap,
            float threshold,
            string nextMilestone,
            float decayPct)
        {
            var scroll = new ScrollColumnNode { Id = "HomageDetailScroll", ItemGap = 14f };
            scroll.Children.Add(BuildDeityCard(ctx, player, def, cap, threshold, nextMilestone, decayPct));
            return scroll;
        }

        private static HubNode BuildSpellbookDetail(HubViewContext ctx, Player? player, DeityDefinition def)
        {
            var scroll = new ScrollColumnNode { Id = "HomageSpellbookScroll", ItemGap = 12f };
            var allSpells = SpellCatalog.GetAllByDeity(def.Id);
            int knownCount = 0;
            for (int i = 0; i < allSpells.Count; i++)
            {
                if (SpellCatalog.IsUnlocked(player, allSpells[i])) knownCount++;
            }

            var headerCard = new CardNode
            {
                Id = $"SpellbookCard_{def.Id}",
                Title = $"{def.DisplayName}'s Spellbook",
                Subtitle = $"Rituals and blessings granted by {def.DisplayName}.",
                HeaderBadge = $"{knownCount} / {allSpells.Count} Known"
            };
            scroll.Children.Add(headerCard);

            bool awakened = FavorEngine.IsAwakened(player, def.Id);
            bool showAll = ModConfig.ShowAllSpellsInSpellbook.Value;
            bool showDebug = ModConfig.EnableDebugHubButtons.Value;

            if (!showAll && knownCount == 0)
            {
                headerCard.Children.Add(new TextNode(
                    $"Awaken {def.DisplayName} at a campfire and prove your worth against the Forsaken to learn their blessings.",
                    TextStyle.Muted));
                return scroll;
            }

            for (int i = 0; i < allSpells.Count; i++)
            {
                SpellDefinition spell = allSpells[i];
                bool unlocked = SpellCatalog.IsUnlocked(player, spell);
                if (!showAll && !unlocked) continue;

                string bodyText;
                if (unlocked)
                {
                    bodyText = spell.Description;
                }
                else
                {
                    var reqs = new List<string>();
                    if (!awakened) reqs.Add($"Awaken {def.DisplayName} at a campfire");
                    if (!FavorEngine.HasDefeatedBoss(player, spell.RequiredBossKey))
                    {
                        reqs.Add($"Defeat {FavorEngine.GetBossDisplayName(spell.RequiredBossKey)}");
                    }
                    bodyText = $"Unlock: {string.Join(" and ", reqs)}.";
                }

                var spellCard = new CardNode
                {
                    Id = $"SpellCard_{spell.Id}",
                    Title = spell.DisplayName,
                    HeaderBadge = unlocked ? $"{spell.FavorCost:F0} Favor" : "Locked"
                };
                spellCard.Children.Add(new CustomViewNode
                {
                    Id = $"SpellRow_{spell.Id}",
                    MinHeight = 68f,
                    RenderInto = rt =>
                    {
                        var iconGo = new GameObject("SpellIcon", typeof(RectTransform), typeof(Image));
                        iconGo.transform.SetParent(rt, false);
                        var iconRt = iconGo.GetComponent<RectTransform>();
                        iconRt.anchorMin = new Vector2(0f, 0.5f);
                        iconRt.anchorMax = new Vector2(0f, 0.5f);
                        iconRt.pivot = new Vector2(0f, 0.5f);
                        iconRt.sizeDelta = new Vector2(56f, 56f);
                        iconRt.anchoredPosition = new Vector2(0f, 0f);
                        var img = iconGo.GetComponent<Image>();
                        img.sprite = WheelSpriteAtlas.LoadSpellIcon(spell.Id) ?? WheelSpriteAtlas.Load("hub_homage.png");
                        img.preserveAspect = true;
                        img.raycastTarget = false;
                        img.color = unlocked ? Color.white : new Color(0.45f, 0.45f, 0.45f, 0.65f);

                        var textGo = new GameObject("SpellDesc", typeof(RectTransform));
                        textGo.SetActive(false);
                        textGo.transform.SetParent(rt, false);
                        var textRt = textGo.GetComponent<RectTransform>();
                        textRt.anchorMin = new Vector2(0f, 0f);
                        textRt.anchorMax = new Vector2(1f, 1f);
                        textRt.offsetMin = new Vector2(68f, 4f);
                        textRt.offsetMax = new Vector2(-4f, -4f);
                        var tmp = textGo.AddComponent<TextMeshProUGUI>();
                        tmp.font = UnityWidgetRenderer.ResolveActiveFont();
                        tmp.text = bodyText;
                        tmp.fontSize = 14f;
                        tmp.color = unlocked ? new Color(0.88f, 0.85f, 0.78f, 1f) : new Color(0.65f, 0.62f, 0.58f, 0.9f);
                        tmp.textWrappingMode = TextWrappingModes.Normal;
                        tmp.alignment = TextAlignmentOptions.MidlineLeft;
                        textGo.SetActive(true);
                    }
                });

                if (showDebug && player != null)
                {
                    bool targetState = !unlocked;
                    spellCard.Children.Add(new ButtonNode(unlocked ? "Debug: Lock" : "Debug: Unlock")
                    {
                        OnClick = () =>
                        {
                            SpellCatalog.SetDebugUnlockOverride(player, spell.Id, targetState);
                            ctx.RequestRebuild();
                        }
                    });
                }

                scroll.Children.Add(spellCard);
            }

            return scroll;
        }

        private static HubNode BuildOfferingsDetail(Player? player, DeityDefinition def)
        {
            var scroll = new ScrollColumnNode { Id = "HomageOfferingsScroll", ItemGap = 12f };
            var discovered = FavorEngine.GetDiscoveredPrefabs(player, def.Id);

            var card = new CardNode
            {
                Id = $"OfferingsCard_{def.Id}",
                Title = $"{def.DisplayName}'s Known Offerings",
                Subtitle = "Sacrifice items at a Campfire or Bonfire to record how each god receives them.",
                HeaderBadge = $"{discovered.Count} / {OfferingDatabase.Count}"
            };

            if (discovered.Count == 0)
            {
                card.Children.Add(new TextNode($"No offerings discovered for {def.DisplayName} yet.", TextStyle.Muted));
            }
            else
            {
                var rows = new List<(string DisplayName, bool Rejected, float Mult, float BaseValue, float ExactFavor)>(discovered.Count);
                for (int i = 0; i < discovered.Count; i++)
                {
                    string prefab = discovered[i];
                    string displayName = ResolveItemDisplayName(prefab);

                    if (OfferingDatabase.IsRejectedByDeity(prefab, def.Id))
                    {
                        rows.Add((displayName, true, 0f, 0f, 0f));
                    }
                    else if (OfferingDatabase.TryEvaluateOffering(prefab, def.Id, out float baseVal, out float mult))
                    {
                        float exactFavor = baseVal * mult;
                        rows.Add((displayName, false, mult, baseVal, exactFavor));
                    }
                }

                rows.Sort((a, b) =>
                {
                    int rejCmp = a.Rejected.CompareTo(b.Rejected);
                    if (rejCmp != 0) return rejCmp;
                    int multCmp = b.Mult.CompareTo(a.Mult);
                    if (multCmp != 0) return multCmp;
                    int baseCmp = b.BaseValue.CompareTo(a.BaseValue);
                    if (baseCmp != 0) return baseCmp;
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                });

                for (int i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    if (row.Rejected)
                    {
                        card.Children.Add(new StatRowNode
                        {
                            Label = row.DisplayName,
                            Value = "Rejected",
                            ToneKey = "negative"
                        });
                    }
                    else
                    {
                        string tone = row.Mult > 1.0f ? "positive" : (row.Mult < 1.0f ? "muted" : "flat");
                        string tierLabel = row.Mult >= 1.5f ? "Greatly Favored" : (row.Mult > 1.0f ? "Favored" : "Accepted");
                        card.Children.Add(new StatRowNode
                        {
                            Label = row.DisplayName,
                            SingleSource = tierLabel,
                            Value = $"+{row.ExactFavor:F1} Favor",
                            ToneKey = tone
                        });
                    }
                }
            }

            scroll.Children.Add(card);
            return scroll;
        }

        private static string ResolveItemDisplayName(string prefabName)
        {
            if (ObjectDB.instance != null)
            {
                GameObject? prefab = ObjectDB.instance.GetItemPrefab(prefabName);
                if (prefab != null && prefab.TryGetComponent<ItemDrop>(out var drop) && drop.m_itemData?.m_shared != null)
                {
                    return Localization.instance != null
                        ? Localization.instance.Localize(drop.m_itemData.m_shared.m_name)
                        : drop.m_itemData.m_shared.m_name;
                }
            }
            return prefabName;
        }

        private static CardNode BuildDeityCard(
            HubViewContext ctx,
            Player? player,
            DeityDefinition def,
            float cap,
            float threshold,
            string nextMilestone,
            float decayPct)
        {
            bool awakened = FavorEngine.IsAwakened(player, def.Id);
            float favor = FavorEngine.GetFavor(player, def.Id);
            bool disfavored = awakened && ModConfig.ShowDisfavorIndicator.Value && favor < threshold;

            string statusText = !awakened ? "Dormant" : (disfavored ? "Disfavored" : "Favored");
            string statusTone = !awakened ? "muted" : (disfavored ? "negative" : "positive");

            var card = new CardNode
            {
                Id = $"DeityCard_{def.Id}",
                Title = def.DisplayName,
                Subtitle = def.Domain,
                HeaderBadge = statusText
            };

            card.Children.Add(new BadgeNode(statusText, statusTone));
            card.Children.Add(new ProgressBarNode
            {
                Label = "Favor",
                Value = favor,
                Max = cap,
                ValueText = $"{favor:F1} / {cap:F0}",
                ToneKey = statusTone
            });
            card.Children.Add(new StatRowNode
            {
                Label = "Disfavor Threshold",
                Value = $"{threshold:F0}",
                ToneKey = "flat"
            });
            card.Children.Add(new StatRowNode
            {
                Label = "Next Cap Milestone",
                Value = nextMilestone,
                ToneKey = "positive"
            });
            card.Children.Add(new StatRowNode
            {
                Label = "Daily Decay",
                Value = decayPct > 0f ? $"{decayPct:F1}% / day" : "Disabled",
                ToneKey = "flat"
            });

            if (ModConfig.EnableDebugHubButtons.Value && player != null)
            {
                var controls = new BentoGridNode { Id = $"DebugControls_{def.Id}", Columns = 3 };
                controls.Items.Add(new ButtonNode("-10 Favor")
                {
                    OnClick = () =>
                    {
                        FavorEngine.SpendFavor(player, def.Id, 10f);
                        ctx.RequestRebuild();
                        OfferingModalUI.RefreshIfOpen();
                    }
                });
                controls.Items.Add(new ButtonNode("+10 Favor")
                {
                    OnClick = () =>
                    {
                        FavorEngine.SetFavor(player, def.Id, FavorEngine.GetFavor(player, def.Id) + 10f);
                        ctx.RequestRebuild();
                        OfferingModalUI.RefreshIfOpen();
                    }
                });
                controls.Items.Add(new ButtonNode("Reset")
                {
                    OnClick = () =>
                    {
                        FavorEngine.ResetDeity(player, def.Id);
                        ctx.RequestRebuild();
                        OfferingModalUI.RefreshIfOpen();
                    }
                });
                card.Children.Add(controls);
            }

            return card;
        }

        // Legacy IVikingHubTab fallback (unused by VikingHubDialog for IStructuredHubTab)
        public void BuildContent(RectTransform container) { }
        public void OnShow() { }
        public void OnHide() { }
        public void OnRefresh() { }
        public bool HandleBack() => false;
        public void Dispose() { }
    }
}
