using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using VikingHomage.Config;
using VikingHomage.Core;
using VikingHomage.Spells;
using VikingLib.Combat;

namespace VikingHomage.Patches
{
    /// <summary>
    /// Hooks ObjectDB, BaseAI, MonsterAI, Smelter, EnvMan, Projectile, Tameable, Pickable,
    /// GameCamera, and VikingLib DamagePipeline for all 27 VikingHomage spells.
    /// </summary>
    [HarmonyPatch]
    public static class SpellEffectPatches
    {
        private static bool _damageHandlersRegistered;
        private static readonly FieldInfo? UnderRoofField = AccessTools.Field(typeof(Player), "m_underRoof");
        private static readonly FieldInfo? CharacterLastHitField = AccessTools.Field(typeof(Character), "m_lastHit");
        private static readonly FieldInfo? CharacterMaxAirAltitudeField = AccessTools.Field(typeof(Character), "m_maxAirAltitude");
        private static readonly FieldInfo? GameCameraListenerField = AccessTools.Field(typeof(GameCamera), "m_listner");
        private static readonly FieldInfo? ProjectileOwnerField = AccessTools.Field(typeof(Projectile), "m_owner");
        private static readonly FieldInfo? ProjectileDidHitField = AccessTools.Field(typeof(Projectile), "m_didHit");
        private static readonly FieldInfo? ProjectileTtlField = AccessTools.Field(typeof(Projectile), "m_ttl");
        private static readonly FieldInfo? TameableNviewField = AccessTools.Field(typeof(Tameable), "m_nview");
        private static readonly FieldInfo? TameableMonsterAiField = AccessTools.Field(typeof(Tameable), "m_monsterAI");
        private static readonly FieldInfo? TameableTamingTimeField = AccessTools.Field(typeof(Tameable), "m_tamingTime");
        private static readonly MethodInfo? TameableResetLevelUpMethod = AccessTools.Method(typeof(Tameable), "ResetLevelUp");
        private static readonly MethodInfo? MonsterAiFleeMethod = AccessTools.Method(typeof(MonsterAI), "Flee");
        private static readonly MethodInfo? BaseAiSetAlertedMethod = AccessTools.Method(typeof(BaseAI), "SetAlerted");
        private static readonly MethodInfo? BaseAiStopMovingMethod = AccessTools.Method(typeof(BaseAI), "StopMoving");
        private static readonly MethodInfo? BaseAiLookAtMethod = AccessTools.Method(typeof(BaseAI), "LookAt", new[] { typeof(Vector3) });
        private static readonly FieldInfo? MonsterAiTargetCreatureField = AccessTools.Field(typeof(MonsterAI), "m_targetCreature");
        private static readonly FieldInfo? MonsterAiConsumeItemsField = AccessTools.Field(typeof(MonsterAI), "m_consumeItems");
        private static readonly FieldInfo? StatusEffectStartEffectInstancesField = AccessTools.Field(typeof(StatusEffect), "m_startEffectInstances");

        public static void RegisterDamageHandlers()
        {
            if (_damageHandlersRegistered) return;
            _damageHandlersRegistered = true;

            DamagePipeline.RegisterAttackerModifier(40, ApplyFlamebladeDamage);
            DamagePipeline.RegisterPostHitProc(50, HandleSpellProcsAndBreaks);
        }

        private static void ApplyFlamebladeDamage(DamageContext ctx)
        {
            if (!ModConfig.Enabled.Value) return;
            if (ctx.Attacker is not Player attacker || ctx.Target == null || ctx.Target == attacker) return;
            if (ctx.Hit.m_ranged || ctx.Hit.m_hitType == HitData.HitType.Fall) return;
            if (ctx.Hit.m_skill == Skills.SkillType.None || ctx.Hit.m_skill == Skills.SkillType.Unarmed) return;
            if (!attacker.GetSEMan().HaveStatusEffect(HomageStatusEffects.FlamebladeHash)) return;

            ItemDrop.ItemData? weapon = attacker.GetCurrentWeapon();
            if (weapon?.m_shared == null) return;
            Skills.SkillType skill = weapon.m_shared.m_skillType;
            if (skill == Skills.SkillType.Unarmed ||
                skill == Skills.SkillType.Bows ||
                skill == Skills.SkillType.Crossbows ||
                skill == Skills.SkillType.ElementalMagic ||
                skill == Skills.SkillType.BloodMagic)
            {
                return;
            }

            SpellCaster.MarkFlamebladeTarget(ctx.Target);
            float fireDmg = SpellCatalog.GetById("tyr_flameblade")?.FireDamage ?? 25f;
            ctx.AddFlat(fireDmg, "Flameblade", DamageType.Fire);
        }

        private static void HandleSpellProcsAndBreaks(DamageContext ctx)
        {
            if (!ModConfig.Enabled.Value) return;

            if (ctx.Attacker is Player attacker && ctx.Target != null && ctx.Target != attacker && ctx.Hit.GetTotalDamage() > 0f)
            {
                SEMan seman = attacker.GetSEMan();
                if (seman.HaveStatusEffect(HomageStatusEffects.ShroudHash))
                {
                    seman.RemoveStatusEffect(HomageStatusEffects.ShroudHash);
                    SpellVfxManager.PlayShroudBreak(attacker);
                }
                if (seman.HaveStatusEffect(HomageStatusEffects.KinshipHash))
                {
                    SpellCaster.MarkHarmedByPlayer(ctx.Target);
                }
                if (seman.HaveStatusEffect(HomageStatusEffects.ChainLightningHash) &&
                    BaseAI.IsEnemy(attacker, ctx.Target) &&
                    ctx.Hit.m_hitType != HitData.HitType.Fall)
                {
                    seman.RemoveStatusEffect(HomageStatusEffects.ChainLightningHash);
                    SpellCaster.TriggerChainLightningOnTarget(attacker, ctx.Target);
                }
                if ((ctx.Target.IsDead() || ctx.Target.GetHealth() <= 0.1f) && seman.HaveStatusEffect(HomageStatusEffects.BerserkHash))
                {
                    seman.GetStatusEffect(HomageStatusEffects.BerserkHash)?.ResetTime();
                    SpellVfxManager.PlayBerserkRefresh(attacker);
                }
            }

            if (ctx.Target is Player victim && ctx.Hit.GetTotalDamage() > 0.1f)
            {
                SEMan seman = victim.GetSEMan();
                if (seman.HaveStatusEffect(HomageStatusEffects.FeatherStepHash))
                {
                    seman.RemoveStatusEffect(HomageStatusEffects.FeatherStepHash);
                }
                if (seman.HaveStatusEffect(HomageStatusEffects.ShroudHash))
                {
                    seman.RemoveStatusEffect(HomageStatusEffects.ShroudHash);
                    SpellVfxManager.PlayShroudBreak(victim);
                }
                if (SpellCaster.IsRavenEyeActive)
                {
                    SpellCaster.CancelRavenEye();
                }

                bool isEnemyHit = ctx.Attacker != null &&
                                  ctx.Attacker != victim &&
                                  BaseAI.IsEnemy(victim, ctx.Attacker) &&
                                  ctx.Hit.m_hitType != HitData.HitType.Fall &&
                                  ctx.Hit.m_hitType != HitData.HitType.Burning;
                if (isEnemyHit && !victim.IsDead() && victim.GetHealth() > 0f && victim.GetHealth() <= victim.GetMaxHealth() * 0.50f)
                {
                    if (seman.HaveStatusEffect(HomageStatusEffects.ShockwaveHash))
                    {
                        seman.RemoveStatusEffect(HomageStatusEffects.ShockwaveHash);
                        SpellCaster.TriggerShockwave(victim);
                    }
                    if (seman.HaveStatusEffect(HomageStatusEffects.DreadHash))
                    {
                        seman.RemoveStatusEffect(HomageStatusEffects.DreadHash);
                        SpellCaster.TriggerDread(victim);
                    }
                    if (seman.HaveStatusEffect(HomageStatusEffects.RegrowthHash))
                    {
                        seman.RemoveStatusEffect(HomageStatusEffects.RegrowthHash);
                        SpellCaster.TriggerRegrowth(victim);
                    }
                }
            }
        }

        [HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
        [HarmonyPrefix]
        private static bool Character_ApplyDamage_Prefix(Character __instance, HitData hit, bool __runOriginal)
        {
            if (!__runOriginal || !ModConfig.Enabled.Value) return true;
            if (__instance is not Player player || player.IsDead()) return true;
            if (SpellCaster.IsRidingBifrostArrow(player)) return false;
            if (hit.m_hitType == HitData.HitType.Fall && SpellCaster.IsBifrostFallImmune(player)) return false;

            SEMan seman = player.GetSEMan();
            if (!seman.HaveStatusEffect(HomageStatusEffects.LifesparkHash)) return true;

            float incoming = hit.GetTotalDamage();
            if (incoming < player.GetHealth() - 0.5f) return true;

            seman.RemoveStatusEffect(HomageStatusEffects.LifesparkHash);
            var def = SpellCatalog.GetById("freya_lifespark");
            float healPct = (def?.HealPercent ?? 50f) / 100f;
            float radius = def?.Radius ?? 10f;

            player.SetHealth(Mathf.Max(1f, player.GetMaxHealth() * healPct));

            Vector3 origin = player.transform.position;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c == player || c.IsDead() || !BaseAI.IsEnemy(player, c)) continue;
                if (Vector3.Distance(origin, c.transform.position) <= radius)
                {
                    Vector3 dir = (c.transform.position - origin).normalized;
                    c.Stagger(dir);
                }
            }

            SpellVfxManager.PlayLifespark(player, radius);
            player.Message(MessageHud.MessageType.Center, "Lifespark saves you from death!");
            return false;
        }

        [HarmonyPatch(typeof(Player), nameof(Player.CanMove))]
        [HarmonyPostfix]
        private static void Player_CanMove_Postfix(Player __instance, ref bool __result)
        {
            if (__result && SpellCaster.IsCasting(__instance))
            {
                __result = false;
            }
        }

        [HarmonyPatch(typeof(Player), "TakeInput")]
        [HarmonyPostfix]
        private static void Player_TakeInput_Postfix(Player __instance, ref bool __result)
        {
            if (__result && SpellCaster.IsCasting(__instance))
            {
                __result = false;
            }
        }

        [HarmonyPatch(typeof(Player), "StopEmote")]
        [HarmonyPrefix]
        private static bool Player_StopEmote_Prefix(Player __instance, bool __runOriginal)
        {
            if (!__runOriginal) return false;
            if (SpellCaster.IsCasting(__instance))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        [HarmonyPrefix]
        private static void Player_SetControls_Prefix(
            Player __instance,
            ref Vector3 movedir,
            ref bool attack,
            ref bool attackHold,
            ref bool secondaryAttack,
            ref bool secondaryAttackHold,
            ref bool block,
            ref bool blockHold,
            ref bool jump,
            ref bool crouch,
            ref bool run,
            ref bool autoRun,
            ref bool dodge)
        {
            if (!SpellCaster.IsCasting(__instance)) return;

            movedir = Vector3.zero;
            attack = false;
            attackHold = false;
            secondaryAttack = false;
            secondaryAttackHold = false;
            block = false;
            blockHold = false;
            jump = false;
            crouch = false;
            run = false;
            autoRun = false;
            dodge = false;
        }

        [HarmonyPatch(typeof(Character), "OnDeath")]
        [HarmonyPostfix]
        private static void Character_OnDeath_Postfix(Character __instance)
        {
            if (!ModConfig.Enabled.Value || __instance == null || __instance == Player.m_localPlayer) return;
            if (CharacterLastHitField?.GetValue(__instance) is HitData lastHit &&
                lastHit.GetAttacker() is Player killer &&
                killer == Player.m_localPlayer)
            {
                StatusEffect? berserk = killer.GetSEMan().GetStatusEffect(HomageStatusEffects.BerserkHash);
                if (berserk != null)
                {
                    berserk.ResetTime();
                    SpellVfxManager.PlayBerserkRefresh(killer);
                }
            }
        }

        [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static void GameCamera_UpdateCamera_Prefix()
        {
            SpellCaster.InRavenCameraScope = SpellCaster.IsRavenEyeActive;
        }

        [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Low)]
        private static void GameCamera_UpdateCamera_Postfix(GameCamera __instance, float dt)
        {
            if (SpellCaster.IsRavenEyeActive)
            {
                SpellCaster.UpdateRavenEyeCamera(__instance, dt);
            }
        }

        [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
        [HarmonyFinalizer]
        private static void GameCamera_UpdateCamera_Finalizer()
        {
            SpellCaster.InRavenCameraScope = false;
        }

        [HarmonyPatch(typeof(Player), nameof(Player.InCutscene))]
        [HarmonyPostfix]
        private static void Player_InCutscene_Postfix(ref bool __result)
        {
            if (!__result && SpellCaster.InRavenCameraScope)
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(GameCamera), nameof(GameCamera.InFreeFly))]
        [HarmonyPostfix]
        private static void GameCamera_InFreeFly_Postfix(ref bool __result)
        {
            if (!__result && SpellCaster.IsRavenCameraAway)
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(GameCamera), "UpdateListner")]
        [HarmonyPostfix]
        private static void GameCamera_UpdateListner_Postfix(GameCamera __instance)
        {
            if (SpellCaster.IsRavenCameraAway && GameCameraListenerField?.GetValue(__instance) is Transform listener && listener != null)
            {
                listener.localPosition = Vector3.zero;
            }
        }

        [HarmonyPatch(typeof(ZNet), nameof(ZNet.SetReferencePosition))]
        [HarmonyPrefix]
        private static void ZNet_SetReferencePosition_Prefix(ref Vector3 pos)
        {
            if (ModConfig.Enabled.Value && SpellCaster.IsRavenCameraAway)
            {
                pos = SpellCaster.RavenEyePosition;
            }
        }

        [HarmonyPatch(typeof(ZNetScene), "RemoveObjects")]
        [HarmonyPrefix]
        private static void ZNetScene_RemoveObjects_Prefix(List<ZDO> currentNearObjects)
        {
            if (!ModConfig.Enabled.Value || !SpellCaster.IsRavenEyeActive) return;
            Player? local = Player.m_localPlayer;
            if (local != null && local.GetComponent<ZNetView>() is ZNetView nview && nview.IsValid())
            {
                currentNearObjects.Add(nview.GetZDO());
            }
        }

        [HarmonyPatch(typeof(Player), "FindHoverObject")]
        [HarmonyPrefix]
        private static bool Player_FindHoverObject_Prefix(Player __instance, out GameObject? hover, out Character? hoverCreature, bool __runOriginal)
        {
            hover = null;
            hoverCreature = null;
            if (!__runOriginal) return false;
            if (__instance == Player.m_localPlayer && SpellCaster.IsRavenCameraAway)
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Smelter), "GetDeltaTime")]
        [HarmonyPostfix]
        private static void Smelter_GetDeltaTime_Postfix(Smelter __instance, ref double __result)
        {
            if (!ModConfig.Enabled.Value || __result <= 0.0) return;
            Player? player = Player.m_localPlayer;
            if (player == null || !player.GetSEMan().HaveStatusEffect(HomageStatusEffects.ForgefireHash)) return;

            var def = SpellCatalog.GetById("thor_forgefire");
            float radius = def?.Radius ?? 20f;
            float speedMult = def?.SpeedMultiplier ?? 3f;
            if (Vector3.Distance(player.transform.position, __instance.transform.position) <= radius)
            {
                __result *= speedMult;
                SpellVfxManager.PlayForgefireSmelterSpark(__instance.transform.position + Vector3.up * 1.2f);
            }
        }

        [HarmonyPatch(typeof(EnvMan), nameof(EnvMan.GetWindDir))]
        [HarmonyPostfix]
        private static void EnvMan_GetWindDir_Postfix(ref Vector3 __result)
        {
            if (!ModConfig.Enabled.Value) return;
            Player? player = Player.m_localPlayer;
            if (player == null || !player.GetSEMan().HaveStatusEffect(HomageStatusEffects.StormcallerHash)) return;

            Ship? ship = player.GetControlledShip();
            if (ship != null)
            {
                Vector3 fwd = ship.transform.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.001f)
                {
                    __result = fwd.normalized;
                }
            }
        }

        [HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI))]
        [HarmonyPrefix]
        private static bool MonsterAI_UpdateAI_Prefix(MonsterAI __instance, float dt, bool __runOriginal, ref bool __result)
        {
            if (!__runOriginal || !ModConfig.Enabled.Value) return true;
            Character? c = __instance.GetComponent<Character>();
            if (c != null && SpellCaster.IsFeared(c))
            {
                Player? player = Player.m_localPlayer;
                Vector3 from = player != null ? player.transform.position : c.transform.position - c.transform.forward;
                MonsterAiFleeMethod?.Invoke(__instance, new object[] { dt, from });
                __result = true;
                return false;
            }
            if (c != null && !SpellCaster.WasHarmedByPlayer(c) &&
                Player.m_localPlayer != null && !Player.m_localPlayer.IsDead() &&
                Player.m_localPlayer.GetSEMan().HaveStatusEffect(HomageStatusEffects.KinshipHash) &&
                __instance.GetComponent<Tameable>() is Tameable tame && !tame.IsTamed())
            {
                BaseAiSetAlertedMethod?.Invoke(__instance, new object[] { false });
                MonsterAiTargetCreatureField?.SetValue(__instance, null);
                if (Vector3.Distance(Player.m_localPlayer.transform.position, c.transform.position) <= 12f)
                {
                    BaseAiStopMovingMethod?.Invoke(__instance, null);
                    BaseAiLookAtMethod?.Invoke(__instance, new object[] { Player.m_localPlayer.transform.position });
                    __result = true;
                    return false;
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(Projectile), nameof(Projectile.Setup))]
        [HarmonyPostfix]
        private static void Projectile_Setup_Postfix(Projectile __instance, Character owner)
        {
            if (!ModConfig.Enabled.Value) return;
            if (owner is not Player player || player != Player.m_localPlayer) return;

            SEMan seman = player.GetSEMan();
            if (!seman.HaveStatusEffect(HomageStatusEffects.BifrostArrowHash)) return;

            seman.RemoveStatusEffect(HomageStatusEffects.BifrostArrowHash);
            ProjectileTtlField?.SetValue(__instance, 15f);
            GameObject? trailGo = SpellVfxManager.AttachRainbowTrail(__instance.gameObject);
            SpellCaster.StartBifrostArrowRide(__instance, player, trailGo);
        }

        [HarmonyPatch(typeof(Projectile), nameof(Projectile.OnHit))]
        [HarmonyPostfix]
        private static void Projectile_OnHit_Postfix(Projectile __instance, Vector3 hitPoint, Vector3 normal)
        {
            if (ProjectileDidHitField?.GetValue(__instance) is bool didHit && didHit)
            {
                SpellCaster.CompleteBifrostArrow(__instance, hitPoint, normal);
            }
        }

        [HarmonyPatch(typeof(SE_Burning), nameof(SE_Burning.Setup))]
        [HarmonyPostfix]
        private static void SE_Burning_Setup_Postfix(SE_Burning __instance, Character character)
        {
            if (!ModConfig.Enabled.Value || character == null || !SpellCaster.WasRecentlyFlamebladeHit(character)) return;
            if (StatusEffectStartEffectInstancesField?.GetValue(__instance) is not GameObject[] instances) return;

            for (int i = 0; i < instances.Length; i++)
            {
                GameObject? go = instances[i];
                if (go == null) continue;
                go.transform.localScale *= 0.55f;
                foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = ps.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    main.startSizeMultiplier *= 0.72f;
                    var em = ps.emission;
                    em.rateOverTimeMultiplier *= 0.55f;
                }
                foreach (Light light in go.GetComponentsInChildren<Light>(true))
                {
                    light.intensity *= 0.5f;
                }
            }
        }

        [HarmonyPatch(typeof(Tameable), nameof(Tameable.GetHoverText))]
        [HarmonyPostfix]
        private static void Tameable_GetHoverText_Postfix(Tameable __instance, ref string __result)
        {
            if (!ModConfig.Enabled.Value || __instance.IsTamed()) return;
            Player? player = Player.m_localPlayer;
            if (player == null || !player.GetSEMan().HaveStatusEffect(HomageStatusEffects.KinshipHash)) return;
            if (SpellCaster.WasHarmedByPlayer(__instance.GetComponent<Character>())) return;

            string prompt = Localization.instance != null
                ? Localization.instance.Localize("\n[<color=yellow><b>$KEY_Use</b></color>] Hand-feed")
                : "\n[<color=yellow><b>E</b></color>] Hand-feed";
            __result += prompt;
        }

        [HarmonyPatch(typeof(Player), "UpdateEnvStatusEffects")]
        [HarmonyPrefix]
        private static void Player_UpdateEnvStatusEffects_Prefix(Player __instance, out bool __state)
        {
            __state = UnderRoofField?.GetValue(__instance) is bool b && b;
            if (ModConfig.Enabled.Value && __instance.GetSEMan().HaveStatusEffect(HomageStatusEffects.SanctuaryHash))
            {
                UnderRoofField?.SetValue(__instance, true);
            }
        }

        [HarmonyPatch(typeof(Player), "UpdateEnvStatusEffects")]
        [HarmonyPostfix]
        private static void Player_UpdateEnvStatusEffects_Postfix(Player __instance)
        {
            if (ModConfig.Enabled.Value && __instance.GetSEMan().HaveStatusEffect(HomageStatusEffects.SanctuaryHash))
            {
                SEMan seman = __instance.GetSEMan();
                seman.RemoveStatusEffect(SEMan.s_statusEffectCold, quiet: true);
                seman.RemoveStatusEffect(SEMan.s_statusEffectFreezing, quiet: true);
            }
        }

        [HarmonyPatch(typeof(Player), "UpdateEnvStatusEffects")]
        [HarmonyFinalizer]
        private static void Player_UpdateEnvStatusEffects_Finalizer(Player __instance, bool __state)
        {
            UnderRoofField?.SetValue(__instance, __state);
        }

        [HarmonyPatch(typeof(Tameable), nameof(Tameable.Interact))]
        [HarmonyPrefix]
        private static bool Tameable_Interact_Prefix(Tameable __instance, Humanoid user, bool hold, bool alt, bool __runOriginal, ref bool __result)
        {
            if (!__runOriginal || !ModConfig.Enabled.Value || hold || alt) return true;
            if (__instance.IsTamed() || user is not Player player) return true;
            if (!player.GetSEMan().HaveStatusEffect(HomageStatusEffects.KinshipHash)) return true;

            Character? ch = __instance.GetComponent<Character>();
            if (ch != null && SpellCaster.WasHarmedByPlayer(ch)) return true;

            if (TameableMonsterAiField?.GetValue(__instance) is not MonsterAI ai) return true;
            if (MonsterAiConsumeItemsField?.GetValue(ai) is not List<ItemDrop> consumeItems || consumeItems.Count == 0) return true;

            Inventory inv = player.GetInventory();
            ItemDrop.ItemData? matchedItem = null;
            for (int i = 0; i < consumeItems.Count; i++)
            {
                ItemDrop? drop = consumeItems[i];
                if (drop?.m_itemData?.m_shared == null) continue;
                matchedItem = inv.GetItem(drop.m_itemData.m_shared.m_name);
                if (matchedItem != null) break;
            }

            if (matchedItem == null)
            {
                player.Message(MessageHud.MessageType.Center, "You have no food this creature likes.");
                __result = false;
                return false;
            }

            if (!inv.RemoveItem(matchedItem, 1)) return true;

            if (TameableNviewField?.GetValue(__instance) is ZNetView nview && nview.IsValid())
            {
                nview.ClaimOwnership();
                float tameTime = TameableTamingTimeField?.GetValue(__instance) is float tt && tt > 0f ? tt : 1800f;
                float rem = nview.GetZDO().GetFloat(ZDOVars.s_tameTimeLeft, tameTime);
                float nextRem = Mathf.Max(0f, rem - tameTime * 0.25f);
                nview.GetZDO().Set(ZDOVars.s_tameTimeLeft, nextRem);
                if (nextRem <= 0.01f)
                {
                    ch?.SetTamed(true);
                    TameableResetLevelUpMethod?.Invoke(__instance, null);
                }
            }

            SpellVfxManager.PlayKinshipFeed(__instance.transform.position + Vector3.up * 0.8f);
            __result = true;
            return false;
        }

        [HarmonyPatch(typeof(ObjectDB), "Awake")]
        [HarmonyPostfix]
        private static void ObjectDB_Awake_Postfix(ObjectDB __instance)
        {
            HomageStatusEffects.RegisterAll(__instance);
        }

        [HarmonyPatch(typeof(ObjectDB), nameof(ObjectDB.CopyOtherDB))]
        [HarmonyPostfix]
        private static void ObjectDB_CopyOtherDB_Postfix(ObjectDB __instance)
        {
            HomageStatusEffects.RegisterAll(__instance);
        }

        [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.CanSeeTarget), typeof(Transform), typeof(Vector3), typeof(float), typeof(float), typeof(bool), typeof(bool), typeof(Character))]
        [HarmonyPrefix]
        private static bool CanSeeTarget_Prefix(Transform me, Character target, ref bool __result)
        {
            if (target is Player p)
            {
                if (SpellCaster.IsRidingBifrostArrow(p))
                {
                    __result = false;
                    return false;
                }
                SEMan seman = p.GetSEMan();
                if (seman.HaveStatusEffect(HomageStatusEffects.ShroudHash))
                {
                    __result = false;
                    return false;
                }
                if (me != null && seman.HaveStatusEffect(HomageStatusEffects.KinshipHash))
                {
                    Tameable? tame = me.GetComponent<Tameable>();
                    Character? selfChar = me.GetComponent<Character>();
                    if (tame != null && !tame.IsTamed() && !SpellCaster.WasHarmedByPlayer(selfChar))
                    {
                        __result = false;
                        return false;
                    }
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.CanHearTarget), typeof(Transform), typeof(float), typeof(Character))]
        [HarmonyPrefix]
        private static bool CanHearTarget_Prefix(Transform me, Character target, ref bool __result)
        {
            if (target is Player p)
            {
                if (SpellCaster.IsRidingBifrostArrow(p))
                {
                    __result = false;
                    return false;
                }
                SEMan seman = p.GetSEMan();
                if (seman.HaveStatusEffect(HomageStatusEffects.ShroudHash))
                {
                    __result = false;
                    return false;
                }
                if (me != null && seman.HaveStatusEffect(HomageStatusEffects.KinshipHash))
                {
                    Tameable? tame = me.GetComponent<Tameable>();
                    Character? selfChar = me.GetComponent<Character>();
                    if (tame != null && !tame.IsTamed() && !SpellCaster.WasHarmedByPlayer(selfChar))
                    {
                        __result = false;
                        return false;
                    }
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(Plant), "Awake")]
        [HarmonyPostfix]
        private static void Plant_Awake_Postfix(Plant __instance)
        {
            SpellCaster.TrackedPlants.Add(__instance);
            SpellCaster.TryBoostNewlyPlanted(__instance);
        }

        [HarmonyPatch(typeof(SlowUpdate), nameof(SlowUpdate.OnDestroy))]
        [HarmonyPostfix]
        private static void Plant_OnDestroy_Postfix(SlowUpdate __instance)
        {
            if (__instance is Plant plant)
            {
                SpellCaster.TrackedPlants.Remove(plant);
            }
        }

        [HarmonyPatch(typeof(Pickable), "Awake")]
        [HarmonyPostfix]
        private static void Pickable_Awake_Postfix(Pickable __instance)
        {
            SpellCaster.TrackedPickables.Add(__instance);
        }

        [HarmonyPatch(typeof(ItemDrop), "Awake")]
        [HarmonyPostfix]
        private static void ItemDrop_Awake_Postfix(ItemDrop __instance)
        {
            SpellCaster.TrackedItemDrops.Add(__instance);
        }

        [HarmonyPatch(typeof(ItemDrop), "OnDestroy")]
        [HarmonyPostfix]
        private static void ItemDrop_OnDestroy_Postfix(ItemDrop __instance)
        {
            SpellCaster.TrackedItemDrops.Remove(__instance);
        }

        private static void BreakShroudIfPlayerAttacker(HitData? hit)
        {
            if (!ModConfig.Enabled.Value || hit == null || hit.GetTotalDamage() <= 0f) return;
            if (hit.GetAttacker() is Player attacker && attacker == Player.m_localPlayer)
            {
                SEMan seman = attacker.GetSEMan();
                if (seman.HaveStatusEffect(HomageStatusEffects.ShroudHash))
                {
                    seman.RemoveStatusEffect(HomageStatusEffects.ShroudHash);
                    SpellVfxManager.PlayShroudBreak(attacker);
                }
            }
        }

        [HarmonyPatch(typeof(TreeBase), nameof(TreeBase.Damage))]
        [HarmonyPostfix]
        private static void TreeBase_Damage_Postfix(HitData hit) => BreakShroudIfPlayerAttacker(hit);

        [HarmonyPatch(typeof(TreeLog), nameof(TreeLog.Damage))]
        [HarmonyPostfix]
        private static void TreeLog_Damage_Postfix(HitData hit) => BreakShroudIfPlayerAttacker(hit);

        [HarmonyPatch(typeof(Destructible), nameof(Destructible.Damage))]
        [HarmonyPostfix]
        private static void Destructible_Damage_Postfix(HitData hit) => BreakShroudIfPlayerAttacker(hit);

        [HarmonyPatch(typeof(MineRock), nameof(MineRock.Damage))]
        [HarmonyPostfix]
        private static void MineRock_Damage_Postfix(HitData hit) => BreakShroudIfPlayerAttacker(hit);

        [HarmonyPatch(typeof(MineRock5), nameof(MineRock5.Damage))]
        [HarmonyPostfix]
        private static void MineRock5_Damage_Postfix(HitData hit) => BreakShroudIfPlayerAttacker(hit);

        [HarmonyPatch(typeof(WearNTear), nameof(WearNTear.Damage))]
        [HarmonyPostfix]
        private static void WearNTear_Damage_Postfix(HitData hit) => BreakShroudIfPlayerAttacker(hit);
    }
}
