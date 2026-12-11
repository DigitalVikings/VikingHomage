using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using VikingHomage.Core;
using VikingHomage.UI;
using VikingLib.UI.Hub;

namespace VikingHomage.Spells
{
    /// <summary>
    /// Executes all 27 deity spells, deducting favor, locking cast animations,
    /// and updating ongoing spell effects (Chain-lightning, Erosion, Raven's Eye, Golden Harvest, Dread).
    /// </summary>
    public static class SpellCaster
    {
        private sealed class ActiveLightningChain
        {
            public Player Attacker = null!;
            public Character LastTarget = null!;
            public Vector3 LastPoint;
            public HashSet<Character> HitSet = new();
            public int BouncesRemaining;
            public float BounceRange;
            public float Damage;
            public float DelayTimer;
        }

        private sealed class ErosionCompilerTarget
        {
            public TerrainComp Comp = null!;
            public Heightmap Hmap = null!;
            public float[] LevelDelta = null!;
            public float[] SmoothDelta = null!;
            public bool[] Modified = null!;
            public Color[]? PaintMask;
            public bool[]? ModifiedPaint;
            public List<(int Idx, float StartLevelDelta, float StartSmoothDelta, float TotalDrop)> Vertices = new();
            public List<int> PaintIndices = new();
        }

        private sealed class ActiveErosion
        {
            public Vector3 Center;
            public float Radius;
            public int TotalSteps;
            public int CurrentStep;
            public float StepInterval;
            public float StepTimer;
            public List<ErosionCompilerTarget> Targets = new();
        }

        public static readonly HashSet<Plant> TrackedPlants = new();
        public static readonly HashSet<Pickable> TrackedPickables = new();
        public static readonly HashSet<ItemDrop> TrackedItemDrops = new();
        private static readonly Dictionary<Character, float> FearedEnemies = new();
        private static readonly Dictionary<Character, float> HarmedByPlayer = new();
        private static readonly Dictionary<Character, float> FlamebladeTargets = new();

        private sealed class PendingCast
        {
            public Player Player = null!;
            public SpellDefinition Spell = null!;
            public float Timer;
        }

        private static Player? _castLockPlayer;
        private static float _castLockElapsed;
        private const float CastLockMinGrace = 0.35f;
        private const float CastLockMaxSafety = 3.5f;
        private static readonly List<PendingCast> _pendingCasts = new();
        private static readonly List<int> _activeBlessingOrder = new();
        private static Player? _regrowthHotPlayer;
        private static float _regrowthHotRemaining;
        private static float _regrowthHotTickTimer;
        private static float _regrowthHotTotalHeal;
        private static Player? _pendingRecallArrivalPlayer;
        private static bool _pendingRecallArrivalWait;
        private static float _pendingRecallArrivalTimeout;
        private static float _pendingRecallArrivalElapsed;
        private static Player? _bifrostFallImmunePlayer;
        private static float _bifrostFallImmuneUntil;
        private static float _huginCheckTimer;
        private const string HuginReadyTutorialKey = "vikinghomage_eikthyr_ready";
        private static Projectile? _ridingArrow;
        private static Player? _ridingPlayer;
        private static Vector3 _ridingLastPos;
        private static GameObject? _ridingTrailGo;
        private static readonly List<Renderer> _hiddenRideRenderers = new();
        private static Collider? _hiddenRideCollider;
        private static bool _wasRideKinematic;
        private static float _goldenHarvestTimer;
        private static readonly List<ActiveLightningChain> _activeChains = new();
        private static readonly List<ActiveErosion> _activeErosions = new();

        // Raven's Eye state
        private static Player? _ravenPlayer;
        private static Vector3 _ravenPos;
        private static Vector3 _ravenVel;
        private static float _ravenYaw;
        private static float _ravenPitch;
        private static float _ravenRoll;
        private static float _ravenFovOffset;
        private static float _ravenRemaining;
        private static float _ravenElapsed;
        private static float _ravenBlend;
        private static bool _ravenExiting;
        private static float _ravenExploreTimer;
        private static float _ravenMaxRange = 300f;
        private static Vector3 _ravenBodyAnchor;
        private static float _ravenHomePokeTimer;
        public static bool IsRavenEyeActive => _ravenPlayer != null && (_ravenRemaining > 0f || (_ravenExiting && _ravenBlend > 0.001f));
        public static bool IsRavenCameraAway => IsRavenEyeActive && !_ravenExiting && _ravenBlend > 0.35f;
        public static Vector3 RavenEyePosition => _ravenPos;
        public static bool InRavenCameraScope;

        private static readonly MethodInfo? MinimapExploreMethod = AccessTools.Method(typeof(Minimap), "Explore", new[] { typeof(Vector3), typeof(float) });
        private static readonly MethodInfo? PlayerStopEmoteMethod = AccessTools.Method(typeof(Player), "StopEmote");
        private static readonly MethodInfo? ZoneSystemPokeLocalZoneMethod = AccessTools.Method(typeof(ZoneSystem), "PokeLocalZone", new[] { typeof(Vector2s) });
        private static readonly FieldInfo? CharacterMaxAirAltitudeField = AccessTools.Field(typeof(Character), "m_maxAirAltitude");
        private static readonly FieldInfo? GameCameraCamField = AccessTools.Field(typeof(GameCamera), "m_camera");
        private static readonly FieldInfo? GameCameraSkyCamField = AccessTools.Field(typeof(GameCamera), "m_skyCamera");

        private static readonly FieldInfo? HmapField = AccessTools.Field(typeof(TerrainComp), "m_hmap");
        private static readonly FieldInfo? WidthField = AccessTools.Field(typeof(TerrainComp), "m_width");
        private static readonly FieldInfo? LevelDeltaField = AccessTools.Field(typeof(TerrainComp), "m_levelDelta");
        private static readonly FieldInfo? SmoothDeltaField = AccessTools.Field(typeof(TerrainComp), "m_smoothDelta");
        private static readonly FieldInfo? ModifiedHeightField = AccessTools.Field(typeof(TerrainComp), "m_modifiedHeight");
        private static readonly FieldInfo? PaintMaskField = AccessTools.Field(typeof(TerrainComp), "m_paintMask");
        private static readonly FieldInfo? ModifiedPaintField = AccessTools.Field(typeof(TerrainComp), "m_modifiedPaint");
        private static readonly FieldInfo? NviewField = AccessTools.Field(typeof(TerrainComp), "m_nview");
        private static readonly MethodInfo? SaveMethod = AccessTools.Method(typeof(TerrainComp), "Save");
        private static readonly MethodInfo? PlantGrowTimeMethod = AccessTools.Method(typeof(Plant), "GetGrowTime");
        private static readonly MethodInfo? PlantTimeSinceMethod = AccessTools.Method(typeof(Plant), "TimeSincePlanted");
        private static readonly FieldInfo? PlantNviewField = AccessTools.Field(typeof(Plant), "m_nview");

        private static readonly FieldInfo? RightItemField = AccessTools.Field(typeof(Humanoid), "m_rightItem");
        private static readonly FieldInfo? LeftItemField = AccessTools.Field(typeof(Humanoid), "m_leftItem");
        private static readonly FieldInfo? HelmetField = AccessTools.Field(typeof(Humanoid), "m_helmetItem");
        private static readonly FieldInfo? ChestField = AccessTools.Field(typeof(Humanoid), "m_chestItem");
        private static readonly FieldInfo? LegField = AccessTools.Field(typeof(Humanoid), "m_legItem");
        private static readonly FieldInfo? ShoulderField = AccessTools.Field(typeof(Humanoid), "m_shoulderItem");
        private static readonly FieldInfo? UtilityField = AccessTools.Field(typeof(Humanoid), "m_utilityItem");

        public static bool IsCasting(Player? player)
        {
            if (player == null || player.IsDead()) return false;
            return (_castLockPlayer == player) || (IsRavenEyeActive && _ravenPlayer == player) || IsRidingBifrostArrow(player);
        }

        public static bool IsRidingBifrostArrow(Player? player)
        {
            return player != null && _ridingPlayer == player && _ridingArrow != null;
        }

        public static bool IsFeared(Character? c)
        {
            return c != null && FearedEnemies.TryGetValue(c, out float until) && Time.time < until;
        }

        public static void MarkHarmedByPlayer(Character? c)
        {
            if (c != null)
            {
                HarmedByPlayer[c] = Time.time + 180f;
            }
        }

        public static bool WasHarmedByPlayer(Character? c)
        {
            return c != null && HarmedByPlayer.TryGetValue(c, out float until) && Time.time < until;
        }

        public static void MarkFlamebladeTarget(Character? c)
        {
            if (c != null)
            {
                FlamebladeTargets[c] = Time.time + 0.75f;
            }
        }

        public static bool WasRecentlyFlamebladeHit(Character? c)
        {
            return c != null && FlamebladeTargets.TryGetValue(c, out float until) && Time.time < until;
        }

        public static bool IsBifrostFallImmune(Player? player)
        {
            return player != null && _bifrostFallImmunePlayer == player && Time.time < _bifrostFallImmuneUntil;
        }

        public static void StartBifrostArrowRide(Projectile arrow, Player owner, GameObject? trailGo)
        {
            if (arrow == null || owner == null) return;
            if (_ridingPlayer != null)
            {
                EndBifrostArrowRide(_ridingLastPos, Vector3.up);
            }

            SpellVfxManager.PlayBifrostBeam(owner.transform.position, playSfx: true);

            _hiddenRideRenderers.Clear();
            foreach (Renderer r in owner.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null && r.enabled)
                {
                    r.enabled = false;
                    _hiddenRideRenderers.Add(r);
                }
            }

            _hiddenRideCollider = owner.GetCollider();
            if (_hiddenRideCollider != null && _hiddenRideCollider.enabled)
            {
                _hiddenRideCollider.enabled = false;
            }
            else
            {
                _hiddenRideCollider = null;
            }

            if (owner.GetComponent<Rigidbody>() is Rigidbody rb)
            {
                _wasRideKinematic = rb.isKinematic;
                rb.isKinematic = true;
                rb.linearVelocity = Vector3.zero;
            }

            _ridingArrow = arrow;
            _ridingPlayer = owner;
            _ridingLastPos = arrow.transform.position;
            _ridingTrailGo = trailGo;
        }

        public static void CompleteBifrostArrow(Projectile arrow, Vector3 hitPoint, Vector3 normal)
        {
            if (arrow == null || arrow != _ridingArrow) return;
            EndBifrostArrowRide(hitPoint != Vector3.zero ? hitPoint : _ridingLastPos, normal);
        }

        private static void EndBifrostArrowRide(Vector3 landPoint, Vector3 normal)
        {
            Player? player = _ridingPlayer;
            GameObject? trailGo = _ridingTrailGo;
            _ridingArrow = null;
            _ridingPlayer = null;
            _ridingTrailGo = null;

            SpellVfxManager.DetachRainbowTrail(trailGo);

            for (int i = 0; i < _hiddenRideRenderers.Count; i++)
            {
                if (_hiddenRideRenderers[i] != null)
                {
                    _hiddenRideRenderers[i].enabled = true;
                }
            }
            _hiddenRideRenderers.Clear();

            if (_hiddenRideCollider != null)
            {
                _hiddenRideCollider.enabled = true;
                _hiddenRideCollider = null;
            }

            Vector3 dest = landPoint + (normal.sqrMagnitude > 0.01f ? normal.normalized * 0.65f : Vector3.zero) + Vector3.up * 0.30f;
            if (ZoneSystem.instance != null)
            {
                float groundY = ZoneSystem.instance.GetGroundHeight(dest);
                if (dest.y < groundY + 0.35f)
                {
                    dest.y = groundY + 0.35f;
                }
            }

            if (player != null)
            {
                _bifrostFallImmunePlayer = player;
                _bifrostFallImmuneUntil = Time.time + 2.5f;
                CharacterMaxAirAltitudeField?.SetValue(player, dest.y);
                player.transform.position = dest;
                if (player.GetComponent<Rigidbody>() is Rigidbody rb)
                {
                    rb.isKinematic = _wasRideKinematic;
                    rb.position = dest;
                    rb.linearVelocity = Vector3.zero;
                }
                CharacterMaxAirAltitudeField?.SetValue(player, dest.y);
                SpellVfxManager.PlayBifrostBeam(dest, playSfx: true);
                SpellVfxManager.PlayBifrostColorPulse(player, duration: 0.95f, strength: 1.0f);
            }
        }

        public static void CancelRavenEye(bool instant = false)
        {
            if (instant || _ravenPlayer == null || _ravenBlend <= 0.01f)
            {
                Player? prev = _ravenPlayer;
                _ravenPlayer = null;
                _ravenRemaining = 0f;
                _ravenElapsed = 0f;
                _ravenBlend = 0f;
                _ravenExiting = false;
                _ravenVel = Vector3.zero;
                _ravenRoll = 0f;
                _ravenFovOffset = 0f;
                _ravenExploreTimer = 0f;
                InRavenCameraScope = false;
                if (prev != null)
                {
                    if (_ravenBodyAnchor != Vector3.zero)
                    {
                        if (ZoneSystem.instance != null && !ZoneSystem.instance.IsZoneLoaded(_ravenBodyAnchor))
                        {
                            ZoneSystemPokeLocalZoneMethod?.Invoke(ZoneSystem.instance, new object[] { ZoneSystem.GetZone(_ravenBodyAnchor) });
                        }
                        ZNet.instance?.SetReferencePosition(_ravenBodyAnchor);
                        prev.transform.position = _ravenBodyAnchor;
                    }
                    if (!prev.IsDead())
                    {
                        if (prev.InEmote())
                        {
                            PlayerStopEmoteMethod?.Invoke(prev, null);
                        }
                        SpellVfxManager.PlayRavensEyeReturn(prev);
                    }
                }
                _ravenBodyAnchor = Vector3.zero;
                return;
            }

            _ravenExiting = true;
            _ravenRemaining = 0f;
        }

        public static void UpdateRavenEyeCamera(GameCamera cam, float dt)
        {
            if (!IsRavenEyeActive || _ravenPlayer == null || _ravenPlayer.IsDead())
            {
                CancelRavenEye(instant: true);
                return;
            }

            _ravenElapsed += dt;
            if (_ravenBodyAnchor != Vector3.zero && ZoneSystem.instance != null)
            {
                _ravenHomePokeTimer -= dt;
                if (_ravenHomePokeTimer <= 0f)
                {
                    _ravenHomePokeTimer = 0.75f;
                    ZoneSystemPokeLocalZoneMethod?.Invoke(ZoneSystem.instance, new object[] { ZoneSystem.GetZone(_ravenBodyAnchor) });
                }
            }
            if (!_ravenExiting)
            {
                _ravenBlend = Mathf.MoveTowards(_ravenBlend, 1f, dt / 0.55f);
                _ravenRemaining -= dt;
                if (_ravenRemaining <= 0f)
                {
                    CancelRavenEye(instant: false);
                }
                else if (_ravenElapsed >= 0.35f &&
                         (ZInput.GetKeyDown(KeyCode.Mouse1) || ZInput.GetButtonDown("Block") || ZInput.GetKeyDown(KeyCode.Escape)))
                {
                    CancelRavenEye(instant: false);
                }
            }
            else
            {
                if (_ravenBodyAnchor != Vector3.zero)
                {
                    _ravenPlayer.transform.position = _ravenBodyAnchor;
                    if (ZoneSystem.instance != null && !ZoneSystem.instance.IsZoneLoaded(_ravenBodyAnchor))
                    {
                        ZoneSystemPokeLocalZoneMethod?.Invoke(ZoneSystem.instance, new object[] { ZoneSystem.GetZone(_ravenBodyAnchor) });
                    }
                }
                _ravenBlend = Mathf.MoveTowards(_ravenBlend, 0f, dt / 0.50f);
                if (_ravenBlend <= 0.001f)
                {
                    CancelRavenEye(instant: true);
                    return;
                }
            }

            bool uiBlocking = Console.IsVisible() || Menu.IsVisible() || InventoryGui.IsVisible() ||
                              Minimap.IsOpen() || TextInput.IsVisible() || StoreGui.IsVisible() ||
                              (Chat.instance != null && Chat.instance.HasFocus()) ||
                              (TextViewer.instance != null && TextViewer.instance.IsVisible());

            bool sprinting = false;
            if (!_ravenExiting && !uiBlocking)
            {
                Vector2 mouseDelta = ZInput.GetMouseDelta();
                float yawDelta = mouseDelta.x * 0.22f * PlayerController.m_mouseSens;
                float pitchDelta = mouseDelta.y * 0.22f * PlayerController.m_mouseSens * (PlayerController.m_invertMouse ? -1f : 1f);

                yawDelta += ZInput.GetJoyRightStickX() * 110f * PlayerController.m_gamepadSens * dt;
                pitchDelta += -ZInput.GetJoyRightStickY() * 110f * PlayerController.m_gamepadSens * (PlayerController.m_invertCameraY ? -1f : 1f) * dt;

                _ravenYaw += yawDelta;
                _ravenPitch = Mathf.Clamp(_ravenPitch - pitchDelta, -80f, 80f);

                Quaternion flatRot = Quaternion.Euler(_ravenPitch, _ravenYaw, 0f);
                Vector3 move = Vector3.zero;
                if (ZInput.GetButton("Forward") || ZInput.GetKey(KeyCode.W)) move += flatRot * Vector3.forward;
                if (ZInput.GetButton("Backward") || ZInput.GetKey(KeyCode.S)) move -= flatRot * Vector3.forward;
                if (ZInput.GetButton("Right") || ZInput.GetKey(KeyCode.D)) move += flatRot * Vector3.right;
                if (ZInput.GetButton("Left") || ZInput.GetKey(KeyCode.A)) move -= flatRot * Vector3.right;
                if (ZInput.GetButton("Jump") || ZInput.GetKey(KeyCode.Space)) move += Vector3.up;
                if (ZInput.GetButton("Crouch") || ZInput.GetKey(KeyCode.LeftControl) || ZInput.GetKey(KeyCode.C)) move -= Vector3.up;

                float joyX = ZInput.GetJoyLeftStickX();
                float joyY = ZInput.GetJoyLeftStickY();
                if (Mathf.Abs(joyX) > 0.05f) move += flatRot * Vector3.right * joyX;
                if (Mathf.Abs(joyY) > 0.05f) move += flatRot * Vector3.forward * joyY;

                sprinting = ZInput.GetButton("Run") || ZInput.GetButton("JoyRun") || ZInput.GetKey(KeyCode.LeftShift);
                float speed = sprinting ? 46f : 26f;
                Vector3 desiredVel = move.sqrMagnitude > 0.001f ? move.normalized * speed : Vector3.zero;
                _ravenVel = Vector3.Lerp(_ravenVel, desiredVel, 1f - Mathf.Exp(-dt * 8f));

                float lateralSpeed = Vector3.Dot(_ravenVel, flatRot * Vector3.right);
                float targetRoll = Mathf.Clamp(-lateralSpeed * 0.22f - yawDelta * 0.45f, -6.5f, 6.5f);
                _ravenRoll = Mathf.Lerp(_ravenRoll, targetRoll, 1f - Mathf.Exp(-dt * 7f));

                Vector3 step = _ravenVel * dt;
                if (step.sqrMagnitude > 1e-6f)
                {
                    int solidMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");
                    if (Physics.SphereCast(_ravenPos, 0.35f, step.normalized, out RaycastHit hit, step.magnitude + 0.1f, solidMask, QueryTriggerInteraction.Ignore))
                    {
                        step = Vector3.ProjectOnPlane(step, hit.normal);
                        if (step.sqrMagnitude > 1e-6f &&
                            Physics.SphereCast(_ravenPos, 0.35f, step.normalized, out RaycastHit hit2, step.magnitude + 0.05f, solidMask, QueryTriggerInteraction.Ignore))
                        {
                            step = step.normalized * Mathf.Max(0f, hit2.distance - 0.05f);
                        }
                    }

                    Vector3 candidate = _ravenPos + step;
                    Vector3 anchor = _ravenBodyAnchor != Vector3.zero ? _ravenBodyAnchor + Vector3.up * 2f : _ravenPlayer.transform.position + Vector3.up * 2f;
                    Vector3 offset = candidate - anchor;
                    if (offset.magnitude > _ravenMaxRange)
                    {
                        candidate = anchor + offset.normalized * _ravenMaxRange;
                    }

                    float liquidY = Floating.GetLiquidLevel(candidate, 1f, LiquidType.All);
                    if (ZoneSystem.instance != null && ZoneSystem.instance.IsZoneLoaded(candidate))
                    {
                        float groundY = ZoneSystem.instance.GetGroundHeight(candidate);
                        float minY = Mathf.Max(groundY + 0.8f, liquidY + 0.5f);
                        if (candidate.y < minY)
                        {
                            candidate.y = minY;
                        }
                    }
                    else
                    {
                        float minY = liquidY + 1.5f;
                        if (candidate.y < minY)
                        {
                            candidate.y = minY;
                        }
                    }
                    _ravenPos = candidate;
                }

                _ravenExploreTimer -= dt;
                if (_ravenExploreTimer <= 0f && Minimap.instance != null)
                {
                    _ravenExploreTimer = 0.5f;
                    MinimapExploreMethod?.Invoke(Minimap.instance, new object[] { _ravenPos, Minimap.instance.m_exploreRadius * 0.75f });
                }
            }
            else
            {
                _ravenVel = Vector3.Lerp(_ravenVel, Vector3.zero, 1f - Mathf.Exp(-dt * 8f));
                _ravenRoll = Mathf.Lerp(_ravenRoll, 0f, 1f - Mathf.Exp(-dt * 7f));
            }

            float targetFovOffset = (!_ravenExiting && sprinting) ? 7f : 0f;
            _ravenFovOffset = Mathf.Lerp(_ravenFovOffset, targetFovOffset, 1f - Mathf.Exp(-dt * 6f));
            if (GameCameraCamField?.GetValue(cam) is Camera mainCam && mainCam != null)
            {
                mainCam.fieldOfView += _ravenFovOffset * _ravenBlend;
            }
            if (GameCameraSkyCamField?.GetValue(cam) is Camera skyCam && skyCam != null)
            {
                skyCam.fieldOfView += _ravenFovOffset * _ravenBlend;
            }

            Quaternion ravenRot = Quaternion.Euler(_ravenPitch, _ravenYaw, _ravenRoll);
            float t = Mathf.SmoothStep(0f, 1f, _ravenBlend);
            Vector3 arc = Vector3.up * (Mathf.Sin(t * Mathf.PI) * 2.2f);
            cam.transform.position = Vector3.Lerp(cam.transform.position, _ravenPos, t) + arc;
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, ravenRot, t);
        }

        public static void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_castLockPlayer != null)
            {
                if (_castLockPlayer.IsDead())
                {
                    _castLockPlayer = null;
                    _castLockElapsed = 0f;
                }
                else
                {
                    _castLockElapsed += dt;
                    if ((_castLockElapsed >= CastLockMinGrace && !_castLockPlayer.InEmote()) || _castLockElapsed >= CastLockMaxSafety)
                    {
                        _castLockPlayer = null;
                        _castLockElapsed = 0f;
                    }
                }
            }

            for (int i = _pendingCasts.Count - 1; i >= 0; i--)
            {
                PendingCast pending = _pendingCasts[i];
                if (pending.Player == null || pending.Player.IsDead())
                {
                    _pendingCasts.RemoveAt(i);
                    continue;
                }

                pending.Timer -= dt;
                if (pending.Timer > 0f) continue;

                _pendingCasts.RemoveAt(i);
                switch (pending.Spell.Id)
                {
                    case "thor_earthshatter":
                        CastEarthshatter(pending.Player, pending.Spell);
                        break;
                    case "thor_reforge":
                        CastReforge(pending.Player);
                        break;
                    case "heimdall_recall":
                        CastRecall(pending.Player);
                        break;
                    case "heimdall_bifrost_arrow":
                        SpellVfxManager.PlayBifrostArrowCast(pending.Player);
                        break;
                }
            }

            if (_pendingRecallArrivalWait && _pendingRecallArrivalPlayer != null)
            {
                _pendingRecallArrivalTimeout -= dt;
                _pendingRecallArrivalElapsed += dt;
                if (_pendingRecallArrivalPlayer.IsDead() || _pendingRecallArrivalTimeout <= 0f)
                {
                    _pendingRecallArrivalWait = false;
                    _pendingRecallArrivalPlayer = null;
                }
                else if (_pendingRecallArrivalElapsed >= 0.25f && !_pendingRecallArrivalPlayer.IsTeleporting())
                {
                    SpellVfxManager.PlayBifrostPillar(_pendingRecallArrivalPlayer.transform.position, playSfx: true);
                    SpellVfxManager.PlayBifrostColorPulse(_pendingRecallArrivalPlayer, duration: 0.9f, strength: 0.8f);
                    _pendingRecallArrivalWait = false;
                    _pendingRecallArrivalPlayer = null;
                }
            }

            if (_regrowthHotPlayer != null)
            {
                if (_regrowthHotPlayer.IsDead())
                {
                    _regrowthHotPlayer = null;
                    _regrowthHotRemaining = 0f;
                }
                else
                {
                    _regrowthHotRemaining -= dt;
                    _regrowthHotTickTimer -= dt;
                    if (_regrowthHotTickTimer <= 0f)
                    {
                        _regrowthHotTickTimer += 1f;
                        _regrowthHotPlayer.Heal(_regrowthHotTotalHeal / 15f, showText: true);
                    }
                    if (_regrowthHotRemaining <= 0f)
                    {
                        _regrowthHotPlayer = null;
                        _regrowthHotRemaining = 0f;
                    }
                }
            }

            if (_ridingPlayer != null)
            {
                if (_ridingPlayer.IsDead())
                {
                    EndBifrostArrowRide(_ridingPlayer.transform.position, Vector3.up);
                }
                else if (_ridingArrow == null)
                {
                    EndBifrostArrowRide(_ridingLastPos, Vector3.up);
                }
                else
                {
                    Vector3 pos = _ridingArrow.transform.position;
                    _ridingLastPos = pos;
                    _ridingPlayer.transform.position = pos;
                    if (_ridingPlayer.GetComponent<Rigidbody>() is Rigidbody rb)
                    {
                        rb.position = pos;
                        rb.linearVelocity = Vector3.zero;
                    }
                    CharacterMaxAirAltitudeField?.SetValue(_ridingPlayer, pos.y);
                }
            }

            Player? localPlayer = Player.m_localPlayer;
            if (localPlayer != null && !localPlayer.IsDead() && !localPlayer.InCutscene() && !localPlayer.IsTeleporting())
            {
                _huginCheckTimer -= dt;
                if (_huginCheckTimer <= 0f)
                {
                    _huginCheckTimer = 2.0f;
                    TryShowHuginReadyHint(localPlayer);
                }
            }

            if (localPlayer != null && !localPlayer.IsDead() && localPlayer.GetSEMan().HaveStatusEffect(HomageStatusEffects.GoldenHarvestHash))
            {
                PullGoldenHarvestDrops(localPlayer, dt);
                _goldenHarvestTimer -= dt;
                if (_goldenHarvestTimer <= 0f)
                {
                    _goldenHarvestTimer = 0.25f;
                    TickGoldenHarvest(localPlayer);
                }
            }

            for (int i = _activeChains.Count - 1; i >= 0; i--)
            {
                ActiveLightningChain chain = _activeChains[i];
                chain.DelayTimer -= dt;
                if (chain.DelayTimer > 0f) continue;

                if (chain.Attacker == null || chain.Attacker.IsDead() || chain.BouncesRemaining <= 0)
                {
                    _activeChains.RemoveAt(i);
                    continue;
                }

                List<Character> all = Character.GetAllCharacters();
                Vector3 origin = chain.LastTarget != null ? chain.LastTarget.transform.position : chain.LastPoint;
                Character? next = FindNearestEnemy(chain.Attacker, origin, chain.BounceRange, chain.HitSet, all);
                if (next == null)
                {
                    next = FindNearestEnemy(chain.Attacker, origin, chain.BounceRange, null, all, exclude: chain.LastTarget);
                }

                if (next == null)
                {
                    _activeChains.RemoveAt(i);
                    continue;
                }

                Vector3 nextPoint = StrikeChainTarget(chain.Attacker, next, chain.Damage);
                SpellVfxManager.PlayChainLightningSegment(chain.LastPoint, nextPoint, playSfx: false);

                chain.HitSet.Add(next);
                chain.LastTarget = next;
                chain.LastPoint = nextPoint;
                chain.BouncesRemaining--;
                chain.DelayTimer = 0.22f;

                if (chain.BouncesRemaining <= 0)
                {
                    _activeChains.RemoveAt(i);
                }
            }

            for (int i = _activeErosions.Count - 1; i >= 0; i--)
            {
                ActiveErosion erosion = _activeErosions[i];
                erosion.StepTimer -= dt;
                if (erosion.StepTimer > 0f) continue;

                erosion.CurrentStep++;
                float frac = (float)erosion.CurrentStep / erosion.TotalSteps;
                for (int tIdx = 0; tIdx < erosion.Targets.Count; tIdx++)
                {
                    ErosionCompilerTarget target = erosion.Targets[tIdx];
                    if (target.Comp == null || target.Hmap == null) continue;

                    for (int vIdx = 0; vIdx < target.Vertices.Count; vIdx++)
                    {
                        var v = target.Vertices[vIdx];
                        float dropNow = v.TotalDrop * frac;
                        target.SmoothDelta[v.Idx] = v.StartSmoothDelta * (1f - frac);
                        target.LevelDelta[v.Idx] = Mathf.Clamp(v.StartLevelDelta - dropNow + v.StartSmoothDelta * frac, -8f, 8f);
                        target.Modified[v.Idx] = true;
                    }

                    if (erosion.CurrentStep == 1 && target.PaintMask != null && target.ModifiedPaint != null)
                    {
                        for (int pIdx = 0; pIdx < target.PaintIndices.Count; pIdx++)
                        {
                            int idx = target.PaintIndices[pIdx];
                            if (idx >= 0 && idx < target.PaintMask.Length)
                            {
                                target.PaintMask[idx] = new Color(1f, 0f, 0f, 0f);
                                target.ModifiedPaint[idx] = true;
                            }
                        }
                    }

                    SaveMethod?.Invoke(target.Comp, new object[] { false });
                    target.Hmap.Poke();
                }

                ClutterSystem.instance?.ResetGrass(erosion.Center, erosion.Radius + 1f);
                if (erosion.CurrentStep > 1)
                {
                    SpellVfxManager.PlayErosionStepDust(erosion.Center, erosion.Radius);
                }

                if (erosion.CurrentStep >= erosion.TotalSteps)
                {
                    _activeErosions.RemoveAt(i);
                }
                else
                {
                    erosion.StepTimer = erosion.StepInterval;
                }
            }
        }

        public static void Cleanup()
        {
            _castLockPlayer = null;
            _castLockElapsed = 0f;
            _pendingCasts.Clear();
            _activeBlessingOrder.Clear();
            _regrowthHotPlayer = null;
            _regrowthHotRemaining = 0f;
            _regrowthHotTickTimer = 0f;
            _regrowthHotTotalHeal = 0f;
            _pendingRecallArrivalPlayer = null;
            _pendingRecallArrivalWait = false;
            _pendingRecallArrivalTimeout = 0f;
            _pendingRecallArrivalElapsed = 0f;
            _bifrostFallImmunePlayer = null;
            _bifrostFallImmuneUntil = 0f;
            CancelRavenEye(instant: true);
            _activeChains.Clear();
            _activeErosions.Clear();
            FearedEnemies.Clear();
            HarmedByPlayer.Clear();
            FlamebladeTargets.Clear();
            if (_ridingPlayer != null)
            {
                EndBifrostArrowRide(_ridingLastPos, Vector3.up);
            }
            TrackedPickables.Clear();
            TrackedItemDrops.Clear();
        }

        public static bool TryCast(Player? player, SpellDefinition spell)
        {
            if (player == null || player.IsDead() || player.InCutscene() || player.IsStaggering() || IsCasting(player)) return false;
            if (!SpellCatalog.IsUnlocked(player, spell)) return false;

            float currentFavor = FavorEngine.GetFavor(player, spell.Deity);
            float requiredFavor = Mathf.Max(spell.FavorCost, FavorEngine.GetMinFavorToCast());
            if (currentFavor < requiredFavor)
            {
                VikingHubTheme.PlaySfx("sfx_unarmed_hit");
                player.Message(MessageHud.MessageType.TopLeft, $"Not enough {spell.Deity} favor ({currentFavor:F1}/{requiredFavor:F0}).");
                return false;
            }

            if (spell.Id == "odin_daybreak")
            {
                if (EnvMan.instance == null) return false;
                float frac = EnvMan.instance.GetDayFraction();
                bool isNightOrDusk = EnvMan.IsNight() || frac >= 0.72f || frac <= 0.14f;
                if (!isNightOrDusk)
                {
                    VikingHubTheme.PlaySfx("sfx_unarmed_hit");
                    player.Message(MessageHud.MessageType.TopLeft, "Daybreak can only be invoked at dusk or night.");
                    return false;
                }
            }
            else if (spell.Id == "heimdall_recall" && !spell.AllowMetals && !player.IsTeleportable(false))
            {
                VikingHubTheme.PlaySfx("sfx_unarmed_hit");
                player.Message(MessageHud.MessageType.TopLeft, "You cannot Recall while carrying non-teleportable metals.");
                return false;
            }

            player.StartEmote(spell.EmoteName, oneshot: spell.Id != "odin_ravens_eye");
            _castLockPlayer = player;
            _castLockElapsed = 0f;
            ExecuteSpell(player, spell);
            return true;
        }

        private static void ExecuteSpell(Player player, SpellDefinition spell)
        {
            if (player == null || player.IsDead()) return;

            float currentFavor = FavorEngine.GetFavor(player, spell.Deity);
            float requiredFavor = Mathf.Max(spell.FavorCost, FavorEngine.GetMinFavorToCast());
            if (currentFavor < requiredFavor)
            {
                VikingHubTheme.PlaySfx("sfx_unarmed_hit");
                player.Message(MessageHud.MessageType.TopLeft, $"Not enough {spell.Deity} favor ({currentFavor:F1}/{requiredFavor:F0}).");
                return;
            }

            FavorEngine.SpendFavor(player, spell.Deity, spell.FavorCost);

            if (ObjectDB.instance != null && ObjectDB.instance.GetStatusEffect(HomageStatusEffects.VigilHash) == null)
            {
                HomageStatusEffects.RegisterAll(ObjectDB.instance);
            }

            switch (spell.Id)
            {
                // Odin
                case "odin_ravens_eye":
                    CastRavensEye(player, spell);
                    break;
                case "odin_shroud":
                    ApplyBlessing(player, HomageStatusEffects.ShroudHash);
                    SpellVfxManager.PlayShroudCast(player);
                    break;
                case "odin_ravens_wings":
                    ApplyBlessing(player, HomageStatusEffects.RavensWingsHash);
                    SpellVfxManager.PlayRavensWingsCast(player);
                    break;
                case "odin_daybreak":
                    EnvMan.instance?.SkipToMorning();
                    SpellVfxManager.PlayDaybreak(player);
                    break;
                case "odin_fortune":
                    ApplyBlessing(player, HomageStatusEffects.FortuneHash);
                    SpellVfxManager.PlayFortuneCast(player);
                    break;

                // Thor
                case "thor_erosion":
                    CastErosion(player);
                    break;
                case "thor_forgefire":
                    ApplyBlessing(player, HomageStatusEffects.ForgefireHash);
                    SpellVfxManager.PlayForgefireCast(player);
                    break;
                case "thor_earthshatter":
                    _pendingCasts.Add(new PendingCast { Player = player, Spell = spell, Timer = 0.55f });
                    break;
                case "thor_reforge":
                    _pendingCasts.Add(new PendingCast { Player = player, Spell = spell, Timer = 0.65f });
                    break;
                case "thor_stormcaller":
                    ApplyBlessing(player, HomageStatusEffects.StormcallerHash);
                    SpellVfxManager.PlayStormcallerCast(player);
                    break;
                case "thor_chain_lightning":
                    ApplyBlessing(player, HomageStatusEffects.ChainLightningHash);
                    SpellVfxManager.PlayChainLightningCharge(player);
                    break;

                // Tyr
                case "tyr_shockwave":
                    ApplyBlessing(player, HomageStatusEffects.ShockwaveHash);
                    SpellVfxManager.PlayShockwaveCharge(player);
                    break;
                case "tyr_dread":
                    ApplyBlessing(player, HomageStatusEffects.DreadHash);
                    SpellVfxManager.PlayDreadCharge(player);
                    break;
                case "tyr_steel_skin":
                    ApplyBlessing(player, HomageStatusEffects.SteelSkinHash);
                    SpellVfxManager.PlaySteelSkinCast(player);
                    break;
                case "tyr_berserk":
                    ApplyBlessing(player, HomageStatusEffects.BerserkHash);
                    SpellVfxManager.PlayBerserkCast(player);
                    break;
                case "tyr_flameblade":
                    ApplyBlessing(player, HomageStatusEffects.FlamebladeHash);
                    SpellVfxManager.PlayFlamebladeCast(player);
                    break;

                // Heimdall
                case "heimdall_feather_step":
                    ApplyBlessing(player, HomageStatusEffects.FeatherStepHash);
                    SpellVfxManager.PlayFeatherStepCast(player);
                    break;
                case "heimdall_water_walk":
                    ApplyBlessing(player, HomageStatusEffects.WaterWalkHash);
                    SpellVfxManager.PlayWaterWalkCast(player);
                    break;
                case "heimdall_vigil":
                    ApplyBlessing(player, HomageStatusEffects.VigilHash);
                    SpellVfxManager.PlaySightCast(player);
                    break;
                case "heimdall_bifrost_arrow":
                    ApplyBlessing(player, HomageStatusEffects.BifrostArrowHash);
                    _pendingCasts.Add(new PendingCast { Player = player, Spell = spell, Timer = 0.65f });
                    break;
                case "heimdall_recall":
                    _pendingCasts.Add(new PendingCast { Player = player, Spell = spell, Timer = 0.55f });
                    break;

                // Freya
                case "freya_sanctuary":
                    ApplyBlessing(player, HomageStatusEffects.SanctuaryHash);
                    if (!player.IsSensed())
                    {
                        player.GetSEMan().AddStatusEffect(SEMan.s_statusEffectRested, resetTime: true);
                    }
                    SpellVfxManager.PlaySanctuaryCast(player);
                    break;
                case "freya_green_thumb":
                    ApplyBlessing(player, HomageStatusEffects.GreenThumbHash);
                    SpellVfxManager.PlayGreenThumbCast(player);
                    break;
                case "freya_regrowth":
                    ApplyBlessing(player, HomageStatusEffects.RegrowthHash);
                    SpellVfxManager.PlayRegrowthCast(player);
                    break;
                case "freya_kinship":
                    ApplyBlessing(player, HomageStatusEffects.KinshipHash);
                    SpellVfxManager.PlayKinshipCast(player);
                    break;
                case "freya_golden_harvest":
                    ApplyBlessing(player, HomageStatusEffects.GoldenHarvestHash);
                    SpellVfxManager.PlayGoldenHarvestCast(player);
                    break;
                case "freya_lifespark":
                    ApplyBlessing(player, HomageStatusEffects.LifesparkHash);
                    SpellVfxManager.PlayLifesparkCast(player);
                    break;
            }

            if (VikingHubRegistry.IsOpen) VikingHubRegistry.RefreshActiveTab();
            OfferingModalUI.RefreshIfOpen();
        }

        public static int GetMaxActiveBlessings(Player? player)
        {
            if (FavorEngine.HasDefeatedBoss(player, "defeated_goblinking")) return 3;
            if (FavorEngine.HasDefeatedBoss(player, "defeated_gdking")) return 2;
            return 1;
        }

        private static void ApplyBlessing(Player player, int hash)
        {
            SEMan seman = player.GetSEMan();
            _activeBlessingOrder.RemoveAll(h => !seman.HaveStatusEffect(h));
            for (int i = 0; i < HomageStatusEffects.AllBlessingHashes.Length; i++)
            {
                int known = HomageStatusEffects.AllBlessingHashes[i];
                if (seman.HaveStatusEffect(known) && !_activeBlessingOrder.Contains(known))
                {
                    _activeBlessingOrder.Add(known);
                }
            }

            if (seman.HaveStatusEffect(hash))
            {
                seman.AddStatusEffect(hash, resetTime: true);
                _activeBlessingOrder.Remove(hash);
                _activeBlessingOrder.Add(hash);
                return;
            }

            if (VikingHomage.Configuration.ModConfig.EnableBlessingCap.Value)
            {
                int maxCap = GetMaxActiveBlessings(player);
                while (_activeBlessingOrder.Count >= maxCap)
                {
                    int oldHash = _activeBlessingOrder[0];
                    _activeBlessingOrder.RemoveAt(0);
                    string oldName = seman.GetStatusEffect(oldHash)?.m_name ?? "previous blessing";
                    seman.RemoveStatusEffect(oldHash);
                    string newName = ObjectDB.instance?.GetStatusEffect(hash)?.m_name ?? "Blessing";
                    player.Message(MessageHud.MessageType.TopLeft, $"{newName} replaced {oldName} ({maxCap}/{maxCap} blessings).");
                }
            }

            seman.AddStatusEffect(hash, resetTime: true);
            _activeBlessingOrder.Add(hash);
        }

        public static void TriggerShockwave(Player player)
        {
            if (player == null || player.IsDead()) return;
            CastShockwave(player);
        }

        public static void TriggerDread(Player player)
        {
            if (player == null || player.IsDead()) return;
            var def = SpellCatalog.GetById("tyr_dread");
            if (def != null)
            {
                CastDread(player, def);
            }
        }

        public static void TriggerRegrowth(Player player)
        {
            if (player == null || player.IsDead()) return;
            float healPct = (SpellCatalog.GetById("freya_regrowth")?.HealPercent ?? 40f) / 100f;
            _regrowthHotPlayer = player;
            _regrowthHotRemaining = 15f;
            _regrowthHotTickTimer = 1f;
            _regrowthHotTotalHeal = player.GetMaxHealth() * healPct;
            player.GetSEMan().AddStatusEffect(HomageStatusEffects.RegrowthActiveHash, resetTime: true);
            SpellVfxManager.PlayRegrowthCast(player);
            player.Message(MessageHud.MessageType.TopLeft, "Regrowth triggered!");
        }

        public static void TriggerChainLightningOnTarget(Player attacker, Character target)
        {
            if (attacker == null || attacker.IsDead() || target == null) return;
            var def = SpellCatalog.GetById("thor_chain_lightning");
            float bounceRange = def?.BounceRange ?? 10f;
            float damage = def?.Damage ?? 80f;
            int bounces = def?.Bounces ?? 8;

            Vector3 origin = target.GetCenterPoint();
            if (!target.IsDead())
            {
                StrikeChainTarget(attacker, target, damage);
            }
            SpellVfxManager.PlayChainLightningImpact(origin);

            if (bounces > 0)
            {
                _activeChains.Add(new ActiveLightningChain
                {
                    Attacker = attacker,
                    LastTarget = target,
                    LastPoint = origin,
                    HitSet = new HashSet<Character> { target },
                    BouncesRemaining = bounces,
                    BounceRange = bounceRange,
                    Damage = damage,
                    DelayTimer = 0.08f
                });
            }
        }

        private static void TryShowHuginReadyHint(Player player)
        {
            if (Tutorial.instance == null || !FavorEngine.HasDefeatedBoss(player, "defeated_eikthyr")) return;
            if (player.HaveSeenTutorial(HuginReadyTutorialKey)) return;

            bool atFireOrStone = player.GetSEMan().HaveStatusEffect(SEMan.s_statusEffectCampFire) ||
                                 !string.IsNullOrEmpty(player.GetGuardianPowerName());
            if (!atFireOrStone) return;

            if (!Tutorial.instance.m_texts.Exists(t => t.m_name == HuginReadyTutorialKey))
            {
                Tutorial.instance.m_texts.Add(new Tutorial.TutorialText
                {
                    m_name = HuginReadyTutorialKey,
                    m_topic = "The Gods Take Notice",
                    m_label = "Divine Homage",
                    m_isMunin = false,
                    m_text = $"Eikthyr's fall has drawn the eyes of Odin, Thor, Tyr, Heimdall, and Freya.\n\nApproach any fire and press [{VikingHomage.Configuration.ModConfig.SpellRadialHotkey.Value}] to offer tribute on the Blót Wheel. Once a deity's favor reaches {FavorEngine.GetMinFavorToCast():F0}, press [{VikingHomage.Configuration.ModConfig.SpellRadialHotkey.Value}] elsewhere to invoke their blessings, or check the Homage tab in VikingHub."
                });
            }

            player.ShowTutorial(HuginReadyTutorialKey);
        }

        private static void CastRavensEye(Player player, SpellDefinition spell)
        {
            _ravenPlayer = player;
            _ravenBodyAnchor = player.transform.position;
            _ravenHomePokeTimer = 0f;
            _ravenPos = player.transform.position + Vector3.up * 3.5f;
            _ravenVel = Vector3.zero;
            _ravenYaw = player.transform.eulerAngles.y;
            _ravenPitch = 15f;
            _ravenRoll = 0f;
            _ravenFovOffset = 0f;
            _ravenRemaining = spell.DurationSeconds;
            _ravenElapsed = 0f;
            _ravenBlend = 0f;
            _ravenExiting = false;
            _ravenExploreTimer = 0f;
            _ravenMaxRange = spell.Range;
            SpellVfxManager.PlayRavensEyeCast(player);
            player.Message(MessageHud.MessageType.TopLeft, "Raven's Eye: Right-Click or Esc to return.");
        }

        private static void CastEarthshatter(Player player, SpellDefinition spell)
        {
            Vector3 origin = player.transform.position;
            Collider[] cols = Physics.OverlapSphere(origin, spell.Radius);
            var hitNonMineRock5 = new HashSet<IDestructible>();
            var hitColliders = new HashSet<Collider>();

            for (int i = 0; i < cols.Length; i++)
            {
                Collider col = cols[i];
                if (col == null) continue;
                IDestructible? dest = col.GetComponentInParent<IDestructible>();
                if (dest == null || dest is Character) continue;
                if (dest is not MineRock && dest is not MineRock5 && dest is not Destructible) continue;

                if (dest is MineRock5)
                {
                    if (!hitColliders.Add(col)) continue;
                }
                else
                {
                    if (!hitNonMineRock5.Add(dest)) continue;
                }

                var hit = new HitData();
                hit.m_damage.m_pickaxe = spell.Damage;
                hit.m_toolTier = 4;
                hit.m_hitCollider = col;
                hit.m_point = col.bounds.center;
                hit.m_dir = (hit.m_point - origin).normalized;
                hit.SetAttacker(player);
                dest.Damage(hit);
            }

            SpellVfxManager.PlayEarthshatter(origin, spell.Radius);
        }

        private static void CastReforge(Player player)
        {
            static void RepairItem(ItemDrop.ItemData? item)
            {
                if (item != null && item.m_shared != null && item.m_shared.m_useDurability)
                {
                    item.m_durability = item.GetMaxDurability();
                }
            }

            RepairItem(RightItemField?.GetValue(player) as ItemDrop.ItemData);
            RepairItem(LeftItemField?.GetValue(player) as ItemDrop.ItemData);
            RepairItem(HelmetField?.GetValue(player) as ItemDrop.ItemData);
            RepairItem(ChestField?.GetValue(player) as ItemDrop.ItemData);
            RepairItem(LegField?.GetValue(player) as ItemDrop.ItemData);
            RepairItem(ShoulderField?.GetValue(player) as ItemDrop.ItemData);
            RepairItem(UtilityField?.GetValue(player) as ItemDrop.ItemData);

            SpellVfxManager.PlayReforge(player);
            player.Message(MessageHud.MessageType.TopLeft, "Equipped gear reforged.");
        }

        private static void CastDread(Player player, SpellDefinition spell)
        {
            Vector3 origin = player.transform.position;
            List<Character> all = Character.GetAllCharacters();
            float until = Time.time + spell.DurationSeconds;
            var fearedPositions = new List<Vector3>();
            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c == player || c.IsDead() || c.IsBoss() || !BaseAI.IsEnemy(player, c)) continue;
                if (Vector3.Distance(origin, c.transform.position) <= spell.Radius)
                {
                    FearedEnemies[c] = until;
                    fearedPositions.Add(c.transform.position);
                }
            }
            SpellVfxManager.PlayDread(origin, spell.Radius, fearedPositions);
        }

        private static void CastRecall(Player player)
        {
            if (Game.instance == null) return;
            PlayerProfile profile = Game.instance.GetPlayerProfile();
            Vector3 dest = profile.HaveCustomSpawnPoint() ? profile.GetCustomSpawnPoint() : profile.GetHomePoint();
            SpellVfxManager.PlayBifrostPillar(player.transform.position, playSfx: true);
            SpellVfxManager.PlayBifrostColorPulse(player, duration: 1.1f, strength: 0.85f);
            player.TeleportTo(dest, Quaternion.identity, true);
            _pendingRecallArrivalPlayer = player;
            _pendingRecallArrivalWait = true;
            _pendingRecallArrivalTimeout = 12f;
            _pendingRecallArrivalElapsed = 0f;
        }

        private static void TickGoldenHarvest(Player player)
        {
            TrackedPickables.RemoveWhere(p => p == null);
            float radius = SpellCatalog.GetById("freya_golden_harvest")?.Radius ?? 6f;
            Vector3 origin = player.transform.position;
            var toPick = new List<Pickable>();

            foreach (Pickable p in TrackedPickables)
            {
                if (p == null || p.m_itemPrefab == null) continue;
                if (Vector3.Distance(origin, p.transform.position) > radius) continue;

                string prefabName = p.m_itemPrefab.name;
                if (string.Equals(prefabName, "Stone", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(prefabName, "Wood", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(prefabName, "Flint", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                toPick.Add(p);
            }

            for (int i = 0; i < toPick.Count; i++)
            {
                SpellVfxManager.PlayGoldenHarvestPickSpark(toPick[i].transform.position + Vector3.up * 0.25f);
                toPick[i].Interact(player, false, false);
            }
        }

        private static void PullGoldenHarvestDrops(Player player, float dt)
        {
            TrackedItemDrops.RemoveWhere(d => d == null);
            float pullRadius = (SpellCatalog.GetById("freya_golden_harvest")?.Radius ?? 6f) + 3f;
            Vector3 targetPos = player.GetCenterPoint();

            foreach (ItemDrop drop in TrackedItemDrops)
            {
                if (drop == null || !drop.CanPickup(true)) continue;

                string prefabName = drop.m_itemData?.m_dropPrefab != null
                    ? drop.m_itemData.m_dropPrefab.name
                    : Utils.GetPrefabName(drop.gameObject);
                if (string.Equals(prefabName, "Stone", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(prefabName, "Wood", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(prefabName, "Flint", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Vector3 pos = drop.transform.position;
                float dist = Vector3.Distance(pos, targetPos);
                if (dist > pullRadius || dist < 0.35f) continue;

                if (drop.GetComponent<ZNetView>() is ZNetView nview && nview.IsValid() && !nview.IsOwner())
                {
                    nview.ClaimOwnership();
                }

                drop.transform.position = Vector3.MoveTowards(pos, targetPos, 14f * dt);
                if (drop.GetComponent<Rigidbody>() is Rigidbody rb)
                {
                    rb.linearVelocity = Vector3.zero;
                }
            }
        }

        private static void CastChainLightning(Player player)
        {
            var def = SpellCatalog.GetById("thor_chain_lightning");
            float range = def?.Range ?? 24f;
            float bounceRange = def?.BounceRange ?? 10f;
            float damage = def?.Damage ?? 80f;
            int bounces = def?.Bounces ?? 8;

            List<Character> all = Character.GetAllCharacters();
            Character? first = FindNearestEnemy(player, player.transform.position, range, null, all);
            if (first == null)
            {
                player.Message(MessageHud.MessageType.TopLeft, "No enemies in range.");
                return;
            }

            Vector3 startPoint = player.GetCenterPoint() + Vector3.up * 0.3f;
            Vector3 firstPoint = StrikeChainTarget(player, first, damage);
            SpellVfxManager.PlayChainLightningSegment(startPoint, firstPoint, playSfx: true);

            if (bounces > 0)
            {
                _activeChains.Add(new ActiveLightningChain
                {
                    Attacker = player,
                    LastTarget = first,
                    LastPoint = firstPoint,
                    HitSet = new HashSet<Character> { first },
                    BouncesRemaining = bounces,
                    BounceRange = bounceRange,
                    Damage = damage,
                    DelayTimer = 0.22f
                });
            }
        }

        private static Vector3 StrikeChainTarget(Player attacker, Character target, float damage)
        {
            var hit = new HitData();
            hit.m_damage.m_lightning = damage;
            hit.m_point = target.GetCenterPoint();
            hit.m_dir = (target.transform.position - attacker.transform.position).normalized;
            hit.SetAttacker(attacker);
            target.Damage(hit);
            return hit.m_point;
        }

        private static Character? FindNearestEnemy(Player player, Vector3 origin, float maxRange, HashSet<Character>? excludeSet, List<Character> all, Character? exclude = null)
        {
            Character? best = null;
            float bestDist = maxRange;
            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c == player || c == exclude || c.IsDead()) continue;
                if (excludeSet != null && excludeSet.Contains(c)) continue;
                if (!BaseAI.IsEnemy(player, c)) continue;

                float d = Vector3.Distance(origin, c.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = c;
                }
            }
            return best;
        }

        private static void CastErosion(Player player)
        {
            var def = SpellCatalog.GetById("thor_erosion");
            float radius = def?.Radius ?? 8f;
            int steps = Mathf.Max(1, def?.Steps ?? 6);
            Vector3 center = player.transform.position;
            var compilers = new HashSet<TerrainComp>();

            void TryAdd(Vector3 p)
            {
                Heightmap? hm = Heightmap.FindHeightmap(p);
                if (hm == null) return;
                TerrainComp? tc = hm.GetAndCreateTerrainCompiler();
                if (tc != null) compilers.Add(tc);
            }

            TryAdd(center);
            for (int i = 0; i < 8; i++)
            {
                float ang = i * Mathf.PI * 0.25f;
                TryAdd(center + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius));
            }

            var erosion = new ActiveErosion
            {
                Center = center,
                Radius = radius,
                TotalSteps = steps,
                CurrentStep = 0,
                StepInterval = 0.22f,
                StepTimer = 0f
            };

            foreach (TerrainComp tc in compilers)
            {
                var hmap = HmapField?.GetValue(tc) as Heightmap;
                if (hmap == null) continue;
                if (NviewField?.GetValue(tc) is ZNetView nview && nview.IsValid()) nview.ClaimOwnership();

                int width = WidthField?.GetValue(tc) is int w ? w : 64;
                var levelDelta = LevelDeltaField?.GetValue(tc) as float[];
                var smoothDelta = SmoothDeltaField?.GetValue(tc) as float[];
                var modified = ModifiedHeightField?.GetValue(tc) as bool[];
                var paintMask = PaintMaskField?.GetValue(tc) as Color[];
                var modifiedPaint = ModifiedPaintField?.GetValue(tc) as bool[];
                if (levelDelta == null || smoothDelta == null || modified == null) continue;

                var target = new ErosionCompilerTarget
                {
                    Comp = tc,
                    Hmap = hmap,
                    LevelDelta = levelDelta,
                    SmoothDelta = smoothDelta,
                    Modified = modified,
                    PaintMask = paintMask,
                    ModifiedPaint = modifiedPaint
                };

                hmap.WorldToVertex(center, out int cx, out int cy);
                float localTargetY = center.y - tc.transform.position.y;
                float rVerts = radius / hmap.m_scale;
                int radCeil = Mathf.CeilToInt(rVerts);
                int stride = width + 1;
                var cVec = new Vector2(cx, cy);

                for (int y = cy - radCeil; y <= cy + radCeil; y++)
                {
                    for (int x = cx - radCeil; x <= cx + radCeil; x++)
                    {
                        if (x < 0 || y < 0 || x >= stride || y >= stride) continue;
                        if (Vector2.Distance(cVec, new Vector2(x, y)) > rVerts) continue;

                        int idx = y * stride + x;
                        target.PaintIndices.Add(idx);
                        float h = hmap.GetHeight(x, y);
                        if (h <= localTargetY) continue;

                        target.Vertices.Add((idx, levelDelta[idx], smoothDelta[idx], h - localTargetY));
                    }
                }

                if (target.Vertices.Count > 0 || target.PaintIndices.Count > 0)
                {
                    erosion.Targets.Add(target);
                }
            }

            if (erosion.Targets.Count > 0)
            {
                _activeErosions.Add(erosion);
            }
            SpellVfxManager.PlayErosion(center, radius);
        }

        private static void CastShockwave(Player player)
        {
            var def = SpellCatalog.GetById("tyr_shockwave");
            float radius = def?.Radius ?? 7.5f;
            float damage = def?.Damage ?? 30f;
            float staggerMult = def?.StaggerMultiplier ?? 4f;
            float pushForce = def?.PushForce ?? 12f;

            Vector3 origin = player.transform.position;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c == player || c.IsDead() || !BaseAI.IsEnemy(player, c)) continue;

                Vector3 toTarget = c.transform.position - origin;
                float dist = toTarget.magnitude;
                if (dist > radius || dist < 0.01f) continue;

                Vector3 flatDir = new Vector3(toTarget.x, 0f, toTarget.z).normalized;

                var hit = new HitData();
                hit.m_damage.m_blunt = damage;
                hit.m_staggerMultiplier = staggerMult;
                hit.m_pushForce = pushForce;
                hit.m_point = c.GetCenterPoint();
                hit.m_dir = flatDir;
                hit.SetAttacker(player);
                c.Damage(hit);
                c.Stagger(flatDir);
            }
            SpellVfxManager.PlayShockwave(player, radius);
        }

        public static void TryBoostNewlyPlanted(Plant plant)
        {
            if (plant == null || ZNet.instance == null) return;
            Player? player = Player.m_localPlayer;
            if (player == null || player.IsDead()) return;
            if (!player.GetSEMan().HaveStatusEffect(HomageStatusEffects.GreenThumbHash)) return;
            if (Vector3.Distance(player.transform.position, plant.transform.position) > 10f) return;
            if (PlantNviewField?.GetValue(plant) is not ZNetView nview || !nview.IsValid()) return;

            float growTime = PlantGrowTimeMethod?.Invoke(plant, null) is float gt ? gt : 0f;
            double elapsed = PlantTimeSinceMethod?.Invoke(plant, null) is double el ? el : 0.0;
            if (growTime <= 0.1f || elapsed > 2.5) return;

            var def = SpellCatalog.GetById("freya_green_thumb");
            double reductionFrac = Math.Clamp((def?.RemainingTimeReductionPercent ?? 60f) / 100.0, 0.0, 1.0);
            DateTime now = ZNet.instance.GetTime();

            nview.ClaimOwnership();
            long oldTicks = nview.GetZDO().GetLong(ZDOVars.s_plantTime, now.Ticks);
            long shiftTicks = TimeSpan.FromSeconds(growTime * reductionFrac).Ticks;
            nview.GetZDO().Set(ZDOVars.s_plantTime, oldTicks - shiftTicks);
            SpellVfxManager.PlayGreenThumbPlantSpark(plant.transform.position);
        }
    }
}
