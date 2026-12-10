using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.PostProcessing;
using UnityEngine.Rendering;
using VikingLib.UI.Hub;

namespace VikingHomage.Spells
{
    /// <summary>
    /// Zero-Unity procedural and native-prefab VFX/SFX manager for all 27 VikingHomage deity spells.
    /// Handles prismatic screen pulses, particle bursts, expanding rings, LineRenderer bolts/ribbons,
    /// weapon fire attachments, and TrailRenderers.
    /// </summary>
    public static class SpellVfxManager
    {
        private sealed class ActiveRing
        {
            public GameObject Go = null!;
            public LineRenderer Line = null!;
            public Vector3 Center;
            public float StartRadius;
            public float EndRadius;
            public float Elapsed;
            public float Duration;
            public Color BaseColor;
        }

        private sealed class ActiveBolt
        {
            public GameObject Go = null!;
            public LineRenderer Line = null!;
            public Vector3 Start;
            public Vector3 End;
            public float TravelDuration;
            public float Elapsed;
            public float Duration;
            public float JitterTimer;
        }

        private sealed class ActiveVortexRibbon
        {
            public GameObject Go = null!;
            public LineRenderer Line = null!;
            public Vector3 Center;
            public float StartAngle;
            public float Elapsed;
            public float Duration;
        }

        private sealed class SteelMatEntry
        {
            public Material Mat = null!;
            public Texture? OrigMainTex;
            public Color OrigColor;
            public bool HasColor;
            public Color OrigSkinColor;
            public bool HasSkinColor;
            public Color OrigEmission;
            public bool HasEmission;
            public bool TexRestored;
        }

        private static Texture2D? _softParticleTex;
        private static Material? _additiveParticleMat;
        private static Material? _alphaParticleMat;
        private static Material? _lineMat;

        private static readonly List<ActiveRing> _activeRings = new();
        private static readonly List<ActiveBolt> _activeBolts = new();
        private static readonly List<ActiveVortexRibbon> _activeVortex = new();

        // Odin/Heimdall - Prismatic Bifrost screen color-grading + chromatic aberration pulse state
        private static bool _sightPulseActive;
        private static float _sightPulseElapsed;
        private static float _sightPulseDuration = 1.8f;
        private static float _sightPulseStrength = 1f;
        private static PostProcessingBehaviour? _sightPostProc;
        private static bool _sightOrigEnabled;
        private static ColorGradingModel.Settings _sightOrigSettings;
        private static bool _sightOrigChromaticEnabled;
        private static ChromaticAberrationModel.Settings _sightOrigChromaticSettings;

        // Odin - Shroud persistent swirling mist, shadow form, & twilight vignette state
        private static GameObject? _shroudMistGo;
        private static readonly Dictionary<Renderer, (Material[] Mats, ShadowCastingMode ShadowMode)> _shroudOriginals = new();
        private static readonly List<Material> _shroudClones = new();
        private static bool _shroudVignetteActive;
        private static float _shroudVignetteBlend;
        private static PostProcessingBehaviour? _shroudPostProc;
        private static bool _shroudOrigVignetteEnabled;
        private static VignetteModel.Settings _shroudOrigVignetteSettings;

        // Tyr - Steel-skin metallic grey flash state
        private static bool _steelFlashActive;
        private static float _steelFlashElapsed;
        private const float SteelFlashDuration = 2.40f;
        private static readonly Dictionary<Renderer, Material[]> _steelOriginals = new();
        private static readonly List<SteelMatEntry> _steelClones = new();

        // Heimdall - Feather-step trail & Water-walk ripples
        private static GameObject? _featherTrailGo;
        private static TrailRenderer? _featherTrail;
        private static float _waterRippleTimer;

        // Tyr - Flameblade & Freya - Sanctuary persistent VFX
        private static GameObject? _flamebladeGo;
        private static GameObject? _sanctuaryGo;
        private static float _wingsFeatherTimer;
        private static float _forgefireSparkTimer;
        private static float _harvestSparkTimer;
        private static readonly System.Reflection.FieldInfo? RightItemInstanceField =
            HarmonyLib.AccessTools.Field(typeof(VisEquipment), "m_rightItemInstance");
        private static readonly System.Reflection.FieldInfo? LeftItemInstanceField =
            HarmonyLib.AccessTools.Field(typeof(VisEquipment), "m_leftItemInstance");

        private sealed class BifrostBowMatEntry
        {
            public Material Mat = null!;
            public Color OrigColor;
            public bool HasColor;
            public Color OrigEmission;
            public bool HasEmission;
        }

        private static GameObject? _bifrostBowGo;
        private static readonly Dictionary<Renderer, Material[]> _bifrostBowOriginals = new();
        private static readonly List<BifrostBowMatEntry> _bifrostBowClones = new();

        public static void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            UpdateRings(dt);
            UpdateBolts(dt);
            UpdateVortex(dt);
            UpdateSightPulse(dt);
            UpdateShroudVignette(dt);
            UpdateSteelFlash(dt);
        }

        public static void Cleanup()
        {
            RestoreSightPulse();
            RestoreShroudVignetteImmediate();
            RestoreShroudPlayerVisuals();
            DestroyShroudMist();
            RestoreSteelMaterials();
            RestoreBifrostBowMaterials();
            DestroyFeatherTrail();
            if (_flamebladeGo != null) { UnityEngine.Object.Destroy(_flamebladeGo); _flamebladeGo = null; }
            if (_sanctuaryGo != null) { UnityEngine.Object.Destroy(_sanctuaryGo); _sanctuaryGo = null; }

            for (int i = 0; i < _activeRings.Count; i++)
            {
                if (_activeRings[i].Go != null) UnityEngine.Object.Destroy(_activeRings[i].Go);
            }
            _activeRings.Clear();

            for (int i = 0; i < _activeBolts.Count; i++)
            {
                if (_activeBolts[i].Go != null) UnityEngine.Object.Destroy(_activeBolts[i].Go);
            }
            _activeBolts.Clear();

            for (int i = 0; i < _activeVortex.Count; i++)
            {
                if (_activeVortex[i].Go != null) UnityEngine.Object.Destroy(_activeVortex[i].Go);
            }
            _activeVortex.Clear();

            if (_additiveParticleMat != null) { UnityEngine.Object.Destroy(_additiveParticleMat); _additiveParticleMat = null; }
            if (_alphaParticleMat != null) { UnityEngine.Object.Destroy(_alphaParticleMat); _alphaParticleMat = null; }
            if (_lineMat != null) { UnityEngine.Object.Destroy(_lineMat); _lineMat = null; }
            if (_softParticleTex != null) { UnityEngine.Object.Destroy(_softParticleTex); _softParticleTex = null; }
        }

        // -------------------------------------------------------------------------
        // 1. Odin - Sight: Screen color distortion + eye-level pulse ring & mist
        // -------------------------------------------------------------------------
        public static void PlaySightCast(Player player)
        {
            if (player != null)
            {
                PlaySfxSafe(player.transform.position, "sfx_dverger_heal_start", "sfx_lootspawn");
            }
            PlayBifrostColorPulse(player!, duration: 1.8f, strength: 0.9f);
        }

        public static void PlayBifrostColorPulse(Player player, float duration = 1.6f, float strength = 1f)
        {
            if (player == null) return;

            Camera? cam = Utils.GetMainCamera();
            if (cam != null)
            {
                var ppb = cam.GetComponent<PostProcessingBehaviour>();
                if (ppb != null && ppb.profile != null && ppb.profile.colorGrading != null)
                {
                    if (!_sightPulseActive)
                    {
                        _sightPostProc = ppb;
                        _sightOrigEnabled = ppb.profile.colorGrading.enabled;
                        _sightOrigSettings = ppb.profile.colorGrading.settings;
                        if (ppb.profile.chromaticAberration != null)
                        {
                            _sightOrigChromaticEnabled = ppb.profile.chromaticAberration.enabled;
                            _sightOrigChromaticSettings = ppb.profile.chromaticAberration.settings;
                        }
                    }
                    ppb.profile.colorGrading.enabled = true;
                    if (ppb.profile.chromaticAberration != null)
                    {
                        ppb.profile.chromaticAberration.enabled = true;
                    }
                    _sightPulseActive = true;
                    _sightPulseElapsed = 0f;
                    _sightPulseDuration = Mathf.Max(0.25f, duration);
                    _sightPulseStrength = Mathf.Max(0.1f, strength);
                }
            }
        }

        private static void UpdateSightPulse(float dt)
        {
            if (!_sightPulseActive) return;

            _sightPulseElapsed += dt;
            if (_sightPostProc == null || _sightPostProc.profile == null || _sightPostProc.profile.colorGrading == null)
            {
                _sightPulseActive = false;
                return;
            }

            if (_sightPulseElapsed >= _sightPulseDuration)
            {
                RestoreSightPulse();
                return;
            }

            float t = _sightPulseElapsed / _sightPulseDuration;
            float intensity;
            if (t < 0.14f)
            {
                intensity = Mathf.SmoothStep(0f, 1f, t / 0.14f);
            }
            else if (t < 0.33f)
            {
                intensity = 1f;
            }
            else
            {
                intensity = Mathf.SmoothStep(1f, 0f, (t - 0.33f) / 0.67f);
            }

            ColorGradingModel.Settings s = _sightOrigSettings;
            s.basic.hueShift = Mathf.Clamp(_sightOrigSettings.basic.hueShift + Mathf.Sin(t * Mathf.PI * 3f) * 110f * intensity * _sightPulseStrength, -180f, 180f);
            s.basic.saturation = Mathf.Clamp(_sightOrigSettings.basic.saturation + 0.55f * intensity * _sightPulseStrength, 0f, 2f);
            s.basic.tint = Mathf.Clamp(_sightOrigSettings.basic.tint + Mathf.Cos(t * Mathf.PI * 4f) * 45f * intensity * _sightPulseStrength, -100f, 100f);
            s.basic.temperature = Mathf.Clamp(_sightOrigSettings.basic.temperature + Mathf.Sin(t * Mathf.PI * 2f) * 35f * intensity * _sightPulseStrength, -100f, 100f);
            _sightPostProc.profile.colorGrading.settings = s;

            if (_sightPostProc.profile.chromaticAberration != null)
            {
                ChromaticAberrationModel.Settings ca = _sightOrigChromaticSettings;
                ca.intensity = Mathf.Clamp01(_sightOrigChromaticSettings.intensity + 0.85f * intensity * _sightPulseStrength);
                _sightPostProc.profile.chromaticAberration.settings = ca;
            }
        }

        private static void RestoreSightPulse()
        {
            if (_sightPulseActive && _sightPostProc != null && _sightPostProc.profile != null)
            {
                if (_sightPostProc.profile.colorGrading != null)
                {
                    _sightPostProc.profile.colorGrading.settings = _sightOrigSettings;
                    _sightPostProc.profile.colorGrading.enabled = _sightOrigEnabled;
                }
                if (_sightPostProc.profile.chromaticAberration != null)
                {
                    _sightPostProc.profile.chromaticAberration.settings = _sightOrigChromaticSettings;
                    _sightPostProc.profile.chromaticAberration.enabled = _sightOrigChromaticEnabled;
                }
            }
            _sightPulseActive = false;
            _sightPulseElapsed = 0f;
            _sightPostProc = null;
        }

        // -------------------------------------------------------------------------
        // 2. Odin - Shroud: Indigo smoke swirl + persistent partial transparency
        // -------------------------------------------------------------------------
        public static void PlayShroudCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.9f;
            if (pos == Vector3.zero) return;

            PlaySfxSafe(pos, "sfx_wraith_alerted", "sfx_dodge");
            SpawnParticleBurst(
                pos,
                32,
                new Color(0.18f, 0.16f, 0.38f, 0.68f),
                0.7f,
                1.35f,
                0.6f,
                2.0f,
                -0.15f,
                0.6f,
                additive: false);
        }

        public static void PlayShroudBreak(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.9f;
            if (pos == Vector3.zero) return;

            SpawnParticleBurst(
                pos,
                22,
                new Color(0.24f, 0.20f, 0.48f, 0.60f),
                0.5f,
                0.95f,
                1.2f,
                3.2f,
                -0.1f,
                0.4f,
                additive: false);
        }

        public static void UpdateShroudMist(Player? player, bool active)
        {
            if (!active || player == null || player.IsDead())
            {
                DestroyShroudMist();
                RestoreShroudPlayerVisuals();
                _shroudVignetteActive = false;
                return;
            }

            ApplyShroudPlayerVisuals(player);
            _shroudVignetteActive = true;

            if (_shroudMistGo != null) return;

            EnsureSharedMaterials();
            _shroudMistGo = new GameObject("VikingHomage_ShroudMist");
            _shroudMistGo.transform.SetParent(player.transform, false);
            _shroudMistGo.transform.localPosition = new Vector3(0f, 0.85f, 0f);

            var ps = _shroudMistGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.28f);
            main.startColor = new Color(0.10f, 0.12f, 0.26f, 0.72f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 160;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 14f;
            emission.rateOverDistance = 3.2f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f;
            shape.scale = new Vector3(0.80f, 1.25f, 0.80f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.orbitalY = 0.9f;
            vel.y = 0.12f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.75f),
                new Keyframe(1f, 1.35f)));

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.12f),
                    new GradientAlphaKey(0.85f, 0.55f),
                    new GradientAlphaKey(0f, 1f)
                });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.material = _alphaParticleMat;
        }

        private static void DestroyShroudMist()
        {
            if (_shroudMistGo != null)
            {
                _shroudMistGo.transform.SetParent(null, true);
                if (_shroudMistGo.GetComponent<ParticleSystem>() is ParticleSystem ps)
                {
                    var em = ps.emission;
                    em.enabled = false;
                }
                UnityEngine.Object.Destroy(_shroudMistGo, 4f);
                _shroudMistGo = null;
            }
        }

        private static void ApplyShroudPlayerVisuals(Player player)
        {
            foreach (Renderer r in player.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (_shroudOriginals.ContainsKey(r)) continue;
                if (_shroudMistGo != null && r.transform.IsChildOf(_shroudMistGo.transform)) continue;
                if (_flamebladeGo != null && r.transform.IsChildOf(_flamebladeGo.transform)) continue;
                if (_sanctuaryGo != null && r.transform.IsChildOf(_sanctuaryGo.transform)) continue;

                Material[] origs = r.sharedMaterials;
                if (origs == null || origs.Length == 0) continue;

                _shroudOriginals[r] = (origs, r.shadowCastingMode);
                var clones = new Material[origs.Length];
                for (int i = 0; i < origs.Length; i++)
                {
                    if (origs[i] == null) continue;
                    var clone = new Material(origs[i]);
                    if (clone.HasProperty("_Color"))
                    {
                        clone.SetColor("_Color", Color.Lerp(clone.GetColor("_Color"), new Color(0.14f, 0.16f, 0.36f, 1f), 0.72f));
                    }
                    if (clone.HasProperty("_SkinColor"))
                    {
                        clone.SetColor("_SkinColor", Color.Lerp(clone.GetColor("_SkinColor"), new Color(0.14f, 0.16f, 0.36f, 1f), 0.72f));
                    }
                    if (clone.HasProperty("_EmissionColor"))
                    {
                        clone.EnableKeyword("_EMISSION");
                        clone.SetColor("_EmissionColor", new Color(0.16f, 0.20f, 0.46f));
                    }
                    _shroudClones.Add(clone);
                    clones[i] = clone;
                }
                r.sharedMaterials = clones;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static void RestoreShroudPlayerVisuals()
        {
            foreach (var kvp in _shroudOriginals)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.sharedMaterials = kvp.Value.Mats;
                    kvp.Key.shadowCastingMode = kvp.Value.ShadowMode;
                }
            }
            _shroudOriginals.Clear();
            for (int i = 0; i < _shroudClones.Count; i++)
            {
                if (_shroudClones[i] != null)
                {
                    UnityEngine.Object.Destroy(_shroudClones[i]);
                }
            }
            _shroudClones.Clear();
        }

        private static void UpdateShroudVignette(float dt)
        {
            if (!_shroudVignetteActive && _shroudVignetteBlend <= 0f) return;

            if (_shroudVignetteActive)
            {
                if (_shroudPostProc == null)
                {
                    Camera? cam = Utils.GetMainCamera();
                    var ppb = cam != null ? cam.GetComponent<PostProcessingBehaviour>() : null;
                    if (ppb == null || ppb.profile == null || ppb.profile.vignette == null) return;
                    _shroudPostProc = ppb;
                    _shroudOrigVignetteEnabled = ppb.profile.vignette.enabled;
                    _shroudOrigVignetteSettings = ppb.profile.vignette.settings;
                }
                _shroudPostProc.profile.vignette.enabled = true;
                _shroudVignetteBlend = Mathf.MoveTowards(_shroudVignetteBlend, 1f, dt / 0.45f);
            }
            else
            {
                _shroudVignetteBlend = Mathf.MoveTowards(_shroudVignetteBlend, 0f, dt / 0.35f);
                if (_shroudVignetteBlend <= 0.001f)
                {
                    RestoreShroudVignetteImmediate();
                    return;
                }
            }

            if (_shroudPostProc == null || _shroudPostProc.profile == null || _shroudPostProc.profile.vignette == null) return;
            VignetteModel.Settings s = _shroudOrigVignetteSettings;
            s.mode = VignetteModel.Mode.Classic;
            s.color = Color.Lerp(_shroudOrigVignetteSettings.color, new Color(0.05f, 0.06f, 0.16f, 1f), _shroudVignetteBlend);
            s.intensity = Mathf.Lerp(_shroudOrigVignetteSettings.intensity, Mathf.Max(_shroudOrigVignetteSettings.intensity, 0.45f), _shroudVignetteBlend);
            s.smoothness = Mathf.Lerp(_shroudOrigVignetteSettings.smoothness, 0.55f, _shroudVignetteBlend);
            _shroudPostProc.profile.vignette.settings = s;
        }

        private static void RestoreShroudVignetteImmediate()
        {
            if (_shroudPostProc != null && _shroudPostProc.profile != null && _shroudPostProc.profile.vignette != null)
            {
                _shroudPostProc.profile.vignette.settings = _shroudOrigVignetteSettings;
                _shroudPostProc.profile.vignette.enabled = _shroudOrigVignetteEnabled;
            }
            _shroudVignetteActive = false;
            _shroudVignetteBlend = 0f;
            _shroudPostProc = null;
        }

        // -------------------------------------------------------------------------
        // 3. Thor - Chain-lightning: Jagged bolts + spark bursts + thunder SFX
        // -------------------------------------------------------------------------
        public static void PlayChainLightningSegment(Vector3 from, Vector3 to, bool playSfx)
        {
            if (from == Vector3.zero || to == Vector3.zero) return;

            SpawnLightningBolt(from, to, 0.60f);
            SpawnParticleBurst(
                to,
                16,
                new Color(0.45f, 0.85f, 1f, 0.95f),
                0.24f,
                0.42f,
                2.5f,
                6.0f,
                0.2f,
                0.15f,
                additive: true);

            if (playSfx)
            {
                if (!SpawnPrefabSafe("sfx_lightning", to, Quaternion.identity, 1f))
                {
                    VikingHubTheme.PlaySfx("sfx_eikthyr_hit");
                }
            }
        }

        // -------------------------------------------------------------------------
        // 4. Thor - Erosion: Swirling wind vortex + dirt/pebble burst + rock SFX
        // -------------------------------------------------------------------------
        public static void PlayErosion(Vector3 center, float radius)
        {
            if (center == Vector3.zero) return;

            EnsureSharedMaterials();
            for (int r = 0; r < 3; r++)
            {
                var go = new GameObject("VikingHomage_ErosionVortex");
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 18;
                line.startWidth = 0.22f;
                line.endWidth = 0.04f;
                line.material = _lineMat;
                Color c = new(0.85f, 0.88f, 0.92f, 0.65f);
                line.startColor = c;
                line.endColor = new Color(c.r, c.g, c.b, 0f);

                var ribbon = new ActiveVortexRibbon
                {
                    Go = go,
                    Line = line,
                    Center = center,
                    StartAngle = r * (Mathf.PI * 2f / 3f),
                    Elapsed = 0f,
                    Duration = 1.45f
                };
                UpdateVortexRibbonPositions(ribbon, 0f);
                _activeVortex.Add(ribbon);
            }

            SpawnParticleBurst(
                center + Vector3.up * 0.25f,
                48,
                new Color(0.55f, 0.44f, 0.30f, 0.85f),
                0.35f,
                0.95f,
                1.5f,
                4.2f,
                0.85f,
                radius * 0.75f,
                additive: false);
            VikingHubTheme.PlaySfx("sfx_rock_hit");
        }

        public static void PlayErosionStepDust(Vector3 center, float radius)
        {
            if (center == Vector3.zero) return;
            SpawnParticleBurst(
                center + Vector3.up * 0.2f,
                18,
                new Color(0.55f, 0.44f, 0.30f, 0.65f),
                0.30f,
                0.75f,
                1.0f,
                3.0f,
                0.75f,
                radius * 0.75f,
                additive: false);
        }

        private static void UpdateVortex(float dt)
        {
            for (int i = _activeVortex.Count - 1; i >= 0; i--)
            {
                ActiveVortexRibbon ribbon = _activeVortex[i];
                ribbon.Elapsed += dt;
                if (ribbon.Elapsed >= ribbon.Duration || ribbon.Go == null)
                {
                    if (ribbon.Go != null) UnityEngine.Object.Destroy(ribbon.Go);
                    _activeVortex.RemoveAt(i);
                    continue;
                }

                float t = ribbon.Elapsed / ribbon.Duration;
                UpdateVortexRibbonPositions(ribbon, t);
                float alpha = 0.65f * (1f - t);
                ribbon.Line.startColor = new Color(0.85f, 0.88f, 0.92f, alpha);
                ribbon.Line.endColor = new Color(0.85f, 0.88f, 0.92f, 0f);
            }
        }

        private static void UpdateVortexRibbonPositions(ActiveVortexRibbon ribbon, float t)
        {
            int count = ribbon.Line.positionCount;
            float baseAngle = ribbon.StartAngle + t * Mathf.PI * 4f;
            float baseRadius = Mathf.Lerp(1.4f, 4.5f, t);

            for (int i = 0; i < count; i++)
            {
                float segT = (float)i / (count - 1);
                float ang = baseAngle - segT * 2.1f;
                float r = baseRadius * (1f - segT * 0.25f);
                float y = 0.2f + segT * 2.2f + t * 0.6f;
                ribbon.Line.SetPosition(i, ribbon.Center + new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r));
            }
        }

        // -------------------------------------------------------------------------
        // 5. Tyr - Steel-skin: Medium-length metallic grey flash across player model
        // -------------------------------------------------------------------------
        public static void PlaySteelSkinCast(Player player)
        {
            if (player == null) return;

            if (_steelFlashActive)
            {
                RestoreSteelMaterials();
            }

            GameObject? visual = player.GetVisual();
            if (visual == null) return;

            Color steelGrey = new(0.36f, 0.40f, 0.46f, 1f);
            Color steelEmission = new(0.05f, 0.06f, 0.08f, 1f);

            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;

                Material[] origMats = r.sharedMaterials;
                if (origMats == null || origMats.Length == 0) continue;

                _steelOriginals[r] = origMats;
                var cloned = new Material[origMats.Length];
                for (int m = 0; m < origMats.Length; m++)
                {
                    Material? src = origMats[m];
                    if (src == null) continue;

                    var mat = new Material(src) { hideFlags = HideFlags.HideAndDontSave };
                    var entry = new SteelMatEntry
                    {
                        Mat = mat,
                        OrigMainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null,
                        HasColor = mat.HasProperty("_Color"),
                        OrigColor = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white,
                        HasSkinColor = mat.HasProperty("_SkinColor"),
                        OrigSkinColor = mat.HasProperty("_SkinColor") ? mat.GetColor("_SkinColor") : Color.white,
                        HasEmission = mat.HasProperty("_EmissionColor"),
                        OrigEmission = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black
                    };

                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", Texture2D.whiteTexture);
                    if (entry.HasColor) mat.SetColor("_Color", steelGrey);
                    if (entry.HasSkinColor) mat.SetColor("_SkinColor", steelGrey);
                    if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.95f);
                    if (mat.HasProperty("_MetalGloss")) mat.SetFloat("_MetalGloss", 0.92f);
                    if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.85f);
                    if (entry.HasEmission)
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", steelEmission);
                    }

                    cloned[m] = mat;
                    _steelClones.Add(entry);
                }
                r.sharedMaterials = cloned;
            }

            _steelFlashActive = true;
            _steelFlashElapsed = 0f;
        }

        private static void UpdateSteelFlash(float dt)
        {
            if (!_steelFlashActive) return;

            _steelFlashElapsed += dt;
            if (_steelFlashElapsed >= SteelFlashDuration)
            {
                RestoreSteelMaterials();
                return;
            }

            float t = _steelFlashElapsed / SteelFlashDuration;
            if (t < 0.65f) return;

            float fade = Mathf.SmoothStep(1f, 0f, (t - 0.65f) / 0.35f);
            Color steelGrey = new(0.36f, 0.40f, 0.46f, 1f);
            Color steelEmission = new(0.05f, 0.06f, 0.08f, 1f);

            for (int i = 0; i < _steelClones.Count; i++)
            {
                SteelMatEntry entry = _steelClones[i];
                if (entry.Mat == null) continue;

                if (!entry.TexRestored)
                {
                    entry.TexRestored = true;
                    if (entry.Mat.HasProperty("_MainTex") && entry.OrigMainTex != null)
                    {
                        entry.Mat.SetTexture("_MainTex", entry.OrigMainTex);
                    }
                }

                if (entry.HasColor) entry.Mat.SetColor("_Color", Color.Lerp(entry.OrigColor, steelGrey, fade));
                if (entry.HasSkinColor) entry.Mat.SetColor("_SkinColor", Color.Lerp(entry.OrigSkinColor, steelGrey, fade));
                if (entry.HasEmission) entry.Mat.SetColor("_EmissionColor", Color.Lerp(entry.OrigEmission, steelEmission, fade));
            }
        }

        private static void RestoreSteelMaterials()
        {
            foreach (KeyValuePair<Renderer, Material[]> kvp in _steelOriginals)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.sharedMaterials = kvp.Value;
                }
            }
            _steelOriginals.Clear();

            for (int i = 0; i < _steelClones.Count; i++)
            {
                if (_steelClones[i].Mat != null) UnityEngine.Object.Destroy(_steelClones[i].Mat);
            }
            _steelClones.Clear();
            _steelFlashActive = false;
            _steelFlashElapsed = 0f;
        }

        // -------------------------------------------------------------------------
        // 6. Tyr - Shockwave: Big sledgehammer-style ground shockwave + ring
        // -------------------------------------------------------------------------
        public static void PlayShockwave(Player player, float radius)
        {
            if (player == null) return;
            Vector3 origin = player.transform.position;
            if (origin == Vector3.zero) return;

            if (!SpawnPrefabSafe("vfx_sledge_iron_hit", origin + Vector3.up * 0.1f, Quaternion.identity, 2.2f))
            {
                SpawnPrefabSafe("vfx_sledge_hit", origin + Vector3.up * 0.1f, Quaternion.identity, 2.2f);
            }
            if (!SpawnPrefabSafe("sfx_sledge_iron_hit", origin, Quaternion.identity, 1f))
            {
                SpawnPrefabSafe("sfx_sledge_hit", origin, Quaternion.identity, 1f);
            }

            SpawnExpandingRing(origin + Vector3.up * 0.15f, 0.6f, radius, 0.5f, 0.35f, new Color(0.95f, 0.38f, 0.18f, 0.9f));
        }

        // -------------------------------------------------------------------------
        // 7. Heimdall - Feather-step: Teal-gold wind streaks behind feet
        // -------------------------------------------------------------------------
        public static void UpdateFeatherStepTrail(Player? player, bool active)
        {
            if (!active || player == null || player.IsDead())
            {
                DestroyFeatherTrail();
                return;
            }

            if (_featherTrailGo == null)
            {
                EnsureSharedMaterials();
                _featherTrailGo = new GameObject("VikingHomage_FeatherStepTrail");
                _featherTrailGo.transform.SetParent(player.transform, false);
                _featherTrailGo.transform.localPosition = new Vector3(0f, 0.18f, 0f);

                _featherTrail = _featherTrailGo.AddComponent<TrailRenderer>();
                _featherTrail.time = 0.45f;
                _featherTrail.startWidth = 0.28f;
                _featherTrail.endWidth = 0.02f;
                _featherTrail.minVertexDistance = 0.15f;
                _featherTrail.material = _lineMat;

                var grad = new Gradient();
                grad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.25f, 0.90f, 0.85f), 0f),
                        new GradientColorKey(new Color(1.00f, 0.84f, 0.35f), 0.55f),
                        new GradientColorKey(new Color(1.00f, 0.84f, 0.35f), 1f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(0.85f, 0f),
                        new GradientAlphaKey(0.45f, 0.6f),
                        new GradientAlphaKey(0f, 1f)
                    });
                _featherTrail.colorGradient = grad;
            }

            if (_featherTrail != null)
            {
                _featherTrail.emitting = player.GetVelocity().sqrMagnitude > 0.25f;
            }
        }

        private static void DestroyFeatherTrail()
        {
            if (_featherTrailGo != null)
            {
                UnityEngine.Object.Destroy(_featherTrailGo);
                _featherTrailGo = null;
                _featherTrail = null;
            }
        }

        // -------------------------------------------------------------------------
        // 8. Heimdall - Water-walk: Subtle teal-gold ripple rings on water surface
        // -------------------------------------------------------------------------
        public static void UpdateWaterWalkRipples(Player? player, bool walkingOnWater, float waterLevel)
        {
            if (!walkingOnWater || player == null || player.IsDead())
            {
                _waterRippleTimer = 0f;
                return;
            }

            if (Mathf.Abs(player.transform.position.y - waterLevel) > 0.75f) return;

            _waterRippleTimer -= Time.deltaTime;
            if (_waterRippleTimer > 0f) return;

            bool moving = player.GetVelocity().sqrMagnitude > 0.25f;
            _waterRippleTimer = moving ? 0.28f : 0.85f;

            Vector3 ripplePos = new(player.transform.position.x, waterLevel + 0.05f, player.transform.position.z);
            if (ripplePos != Vector3.zero)
            {
                SpawnExpandingRing(ripplePos, 0.25f, 1.45f, 0.55f, 0.08f, new Color(0.35f, 0.92f, 0.82f, 0.68f));
            }
        }

        // -------------------------------------------------------------------------
        // 9. Freya - Regrowth: Warm golden-green rising sparkle burst
        // -------------------------------------------------------------------------
        public static void PlayRegrowthCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.4f;
            if (pos == Vector3.zero) return;

            PlaySfxSafe(pos, "sfx_dverger_heal_start", "sfx_potion_ready");
            SpawnParticleBurst(
                pos,
                36,
                new Color(0.55f, 0.95f, 0.42f, 0.9f),
                0.22f,
                1.3f,
                1.0f,
                2.6f,
                -0.15f,
                0.75f,
                additive: true);
        }

        // -------------------------------------------------------------------------
        // 10. Freya - Green thumb: Expanding golden-emerald ring + plant sparkles
        // -------------------------------------------------------------------------
        public static void PlayGreenThumbCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.2f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_dverger_heal_start", "sfx_lootspawn");
            SpawnExpandingRing(pos, 0.5f, 4.2f, 0.65f, 0.20f, new Color(0.42f, 0.92f, 0.45f, 0.88f));
            SpawnParticleBurst(pos + Vector3.up * 0.6f, 24, new Color(0.60f, 1f, 0.45f, 0.90f), 0.20f, 0.95f, 0.9f, 2.4f, -0.18f, 0.55f, additive: true);
        }

        public static void PlayGreenThumbPlantSpark(Vector3 pos)
        {
            if (pos == Vector3.zero) return;
            SpawnParticleBurst(pos + Vector3.up * 0.25f, 8, new Color(0.65f, 1.0f, 0.45f, 0.92f), 0.16f, 0.80f, 0.8f, 2.0f, -0.15f, 0.30f, additive: true);
        }

        public static void PlayGreenThumb(Vector3 origin, float radius, List<Vector3> plantPositions)
        {
            if (origin == Vector3.zero) return;

            PlaySfxSafe(origin, "sfx_dverger_heal_start", "sfx_lootspawn");
            SpawnExpandingRing(origin + Vector3.up * 0.15f, 0.6f, radius, 0.75f, 0.22f, new Color(0.42f, 0.92f, 0.45f, 0.85f));

            if (plantPositions == null) return;
            int maxBursts = Mathf.Min(plantPositions.Count, 24);
            for (int i = 0; i < maxBursts; i++)
            {
                Vector3 p = plantPositions[i];
                if (p == Vector3.zero) continue;
                SpawnParticleBurst(
                    p + Vector3.up * 0.25f,
                    8,
                    new Color(0.65f, 1.0f, 0.45f, 0.9f),
                    0.18f,
                    0.85f,
                    0.9f,
                    2.0f,
                    -0.1f,
                    0.3f,
                    additive: true);
            }
        }

        public static void PlayDaybreak(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 1.2f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_dverger_heal_start", "sfx_levelup");
            SpawnExpandingRing(pos, 0.5f, 10f, 0.85f, 0.20f, new Color(1f, 0.85f, 0.45f, 0.85f));
            SpawnParticleBurst(pos, 30, new Color(1f, 0.90f, 0.55f, 0.9f), 0.28f, 1.1f, 1.5f, 4.0f, -0.2f, 0.8f, additive: true);
        }

        public static void PlayEarthshatter(Vector3 origin, float radius)
        {
            if (origin == Vector3.zero) return;
            if (!SpawnPrefabSafe("vfx_sledge_iron_hit", origin + Vector3.up * 0.1f, Quaternion.identity, 2.5f))
            {
                SpawnPrefabSafe("vfx_sledge_hit", origin + Vector3.up * 0.1f, Quaternion.identity, 2.5f);
            }
            VikingHubTheme.PlaySfx("sfx_rock_hit");
            SpawnExpandingRing(origin + Vector3.up * 0.15f, 0.8f, radius, 0.65f, 0.32f, new Color(0.75f, 0.62f, 0.40f, 0.9f));
            SpawnParticleBurst(origin + Vector3.up * 0.3f, 42, new Color(0.55f, 0.45f, 0.32f, 0.9f), 0.35f, 0.95f, 2f, 5.5f, 0.9f, radius * 0.6f, additive: false);
        }

        public static void PlayReforge(Player player)
        {
            if (player == null) return;
            Vector3 weaponPos = player.transform.position + Vector3.up * 2.1f + player.transform.right * 0.3f;
            VisEquipment? vis = player.GetComponent<VisEquipment>();
            if (vis != null && RightItemInstanceField?.GetValue(vis) is GameObject weaponGo && weaponGo != null)
            {
                weaponPos = weaponGo.transform.position;
            }
            if (weaponPos == Vector3.zero) return;

            Vector3 skyPos = weaponPos + Vector3.up * 24f;
            SpawnLightningBolt(skyPos, weaponPos, 0.55f);
            PlaySfxSafe(weaponPos, "sfx_lightning");
            CraftingStation? forgeStation = ZNetScene.instance?.GetPrefab("forge")?.GetComponent<CraftingStation>();
            if (forgeStation != null && forgeStation.m_repairItemDoneEffects != null)
            {
                forgeStation.m_repairItemDoneEffects.Create(weaponPos, Quaternion.identity);
            }
            else
            {
                VikingHubTheme.PlaySfx("sfx_anvil_hit");
            }
            SpawnExpandingRing(weaponPos, 0.25f, 2.2f, 0.45f, 0.16f, new Color(1f, 0.88f, 0.48f, 0.92f));
            SpawnParticleBurst(weaponPos, 28, new Color(1f, 0.78f, 0.30f, 0.95f), 0.18f, 0.65f, 2.0f, 5.2f, 0.4f, 0.35f, additive: true);
            SpawnParticleBurst(weaponPos, 14, new Color(0.55f, 0.92f, 1f, 0.95f), 0.16f, 0.45f, 2.2f, 5.5f, 0.2f, 0.25f, additive: true);
        }

        public static void PlayDread(Vector3 origin, float radius, List<Vector3>? fearedPositions = null)
        {
            if (origin == Vector3.zero) return;
            PlaySfxSafe(origin, "sfx_wraith_alerted", "sfx_eikthyr_hit");
            SpawnExpandingRing(origin + Vector3.up * 0.2f, 0.6f, radius, 0.60f, 0.28f, new Color(0.75f, 0.12f, 0.15f, 0.9f));
            SpawnParticleBurst(origin + Vector3.up * 0.8f, 28, new Color(0.65f, 0.10f, 0.15f, 0.8f), 0.45f, 0.85f, 1.5f, 4.0f, -0.1f, 0.6f, additive: false);
            if (fearedPositions != null)
            {
                int count = Mathf.Min(fearedPositions.Count, 16);
                for (int i = 0; i < count; i++)
                {
                    Vector3 fp = fearedPositions[i];
                    if (fp == Vector3.zero) continue;
                    SpawnParticleBurst(fp + Vector3.up * 1.4f, 10, new Color(0.75f, 0.10f, 0.16f, 0.85f), 0.26f, 0.65f, 0.8f, 2.2f, -0.25f, 0.35f, additive: false);
                }
            }
        }

        public static void PlayBifrostBeam(Vector3 pos, bool playSfx = false)
        {
            if (pos == Vector3.zero) return;
            if (playSfx)
            {
                PlaySfxSafe(pos, "sfx_portal_teleport", "sfx_lootspawn");
            }
            SpawnExpandingRing(pos + Vector3.up * 0.15f, 0.3f, 3.5f, 0.65f, 0.22f, new Color(0.35f, 0.90f, 1f, 0.9f));
            SpawnParticleBurst(pos + Vector3.up * 0.8f, 32, new Color(0.45f, 0.92f, 1f, 0.95f), 0.24f, 0.9f, 1.5f, 4.5f, -0.35f, 0.6f, additive: true);
        }

        public static GameObject? AttachRainbowTrail(GameObject arrowGo)
        {
            if (arrowGo == null) return null;
            EnsureSharedMaterials();
            var trailGo = new GameObject("VikingHomage_BifrostTrail");
            trailGo.transform.SetParent(arrowGo.transform, false);
            trailGo.transform.localPosition = Vector3.zero;

            var trail = trailGo.AddComponent<TrailRenderer>();
            trail.time = 3.5f;
            trail.startWidth = 0.26f;
            trail.endWidth = 0.04f;
            trail.minVertexDistance = 0.2f;
            trail.material = _lineMat;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.25f, 0.25f), 0f),
                    new GradientColorKey(new Color(1f, 0.88f, 0.25f), 0.33f),
                    new GradientColorKey(new Color(0.25f, 0.95f, 0.65f), 0.66f),
                    new GradientColorKey(new Color(0.45f, 0.65f, 1f), 1f)
                },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = grad;
            return trailGo;
        }

        public static void DetachRainbowTrail(GameObject? trailGo)
        {
            if (trailGo == null) return;
            trailGo.transform.SetParent(null, true);
            if (trailGo.GetComponent<TrailRenderer>() is TrailRenderer trail)
            {
                trail.emitting = false;
            }
            UnityEngine.Object.Destroy(trailGo, 4.0f);
        }

        public static void PlayLifespark(Player player, float radius)
        {
            if (player == null) return;
            Vector3 origin = player.transform.position;
            if (origin == Vector3.zero) return;
            PlaySfxSafe(origin, "sfx_dverger_heal_start", "sfx_levelup");
            SpawnExpandingRing(origin + Vector3.up * 0.25f, 0.5f, radius, 0.65f, 0.32f, new Color(1f, 0.85f, 0.35f, 0.95f));
            SpawnParticleBurst(origin + Vector3.up * 0.9f, 44, new Color(1f, 0.88f, 0.40f, 0.95f), 0.28f, 1.1f, 2.0f, 6.0f, -0.15f, 0.7f, additive: true);
        }

        public static void PlayRavensEyeCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 1.3f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_crow_idle", "sfx_dodge");
            SpawnParticleBurst(pos, 24, new Color(0.16f, 0.18f, 0.32f, 0.85f), 0.26f, 0.95f, 1.4f, 3.8f, -0.25f, 0.45f, additive: false);
        }

        public static void PlayRavensEyeReturn(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 1.1f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_crow_idle", "sfx_dodge");
            SpawnParticleBurst(pos, 18, new Color(0.24f, 0.28f, 0.48f, 0.80f), 0.22f, 0.80f, 1.0f, 2.8f, -0.15f, 0.35f, additive: false);
        }

        public static void PlayRavensWingsCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 1.0f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_crow_idle", "sfx_dodge");
            SpawnParticleBurst(pos, 26, new Color(0.20f, 0.22f, 0.38f, 0.85f), 0.24f, 1.0f, 1.5f, 4.0f, -0.35f, 0.55f, additive: false);
        }

        public static void UpdateRavensWingsGliding(Player? player, bool active)
        {
            if (!active || player == null || player.IsDead() || player.IsOnGround())
            {
                _wingsFeatherTimer = 0f;
                return;
            }

            _wingsFeatherTimer -= Time.deltaTime;
            if (_wingsFeatherTimer > 0f) return;
            _wingsFeatherTimer = 0.18f;

            Vector3 pos = player.transform.position + Vector3.up * 0.8f;
            if (pos != Vector3.zero)
            {
                SpawnParticleBurst(pos, 4, new Color(0.22f, 0.25f, 0.42f, 0.78f), 0.20f, 0.85f, 0.3f, 1.2f, 0.25f, 0.35f, additive: false);
            }
        }

        public static void PlayFortuneCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.9f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_lootspawn", "sfx_coins_placed");
            SpawnExpandingRing(player.transform.position + Vector3.up * 0.2f, 0.4f, 3.2f, 0.55f, 0.16f, new Color(1f, 0.84f, 0.28f, 0.85f));
            SpawnParticleBurst(pos, 26, new Color(1f, 0.86f, 0.35f, 0.92f), 0.18f, 0.9f, 1.0f, 2.8f, -0.25f, 0.55f, additive: true);
        }

        public static void PlayForgefireCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.9f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_anvil_hit", "sfx_thunder");
            SpawnExpandingRing(player.transform.position + Vector3.up * 0.2f, 0.4f, 4.0f, 0.55f, 0.18f, new Color(1f, 0.60f, 0.18f, 0.85f));
            SpawnParticleBurst(pos, 28, new Color(0.45f, 0.88f, 1f, 0.90f), 0.20f, 0.85f, 1.6f, 4.2f, -0.15f, 0.5f, additive: true);
        }

        public static void PlayForgefireSmelterSpark(Vector3 pos)
        {
            if (pos == Vector3.zero) return;
            _forgefireSparkTimer -= Time.deltaTime;
            if (_forgefireSparkTimer > 0f) return;
            _forgefireSparkTimer = 0.35f;
            SpawnParticleBurst(pos, 6, new Color(0.55f, 0.92f, 1f, 0.85f), 0.14f, 0.45f, 0.8f, 2.2f, -0.2f, 0.35f, additive: true);
        }

        public static void PlayStormcallerCast(Player player)
        {
            if (player == null) return;
            Vector3 center = player.transform.position;
            if (center == Vector3.zero) return;
            PlaySfxSafe(center, "sfx_thunder", "sfx_mistlands_thunder");
            EnsureSharedMaterials();
            for (int r = 0; r < 3; r++)
            {
                var go = new GameObject("VikingHomage_StormcallerVortex");
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 18;
                line.startWidth = 0.20f;
                line.endWidth = 0.04f;
                line.material = _lineMat;
                Color c = new(0.50f, 0.90f, 1f, 0.72f);
                line.startColor = c;
                line.endColor = new Color(c.r, c.g, c.b, 0f);

                var ribbon = new ActiveVortexRibbon
                {
                    Go = go,
                    Line = line,
                    Center = center,
                    StartAngle = r * (Mathf.PI * 2f / 3f),
                    Elapsed = 0f,
                    Duration = 1.25f
                };
                UpdateVortexRibbonPositions(ribbon, 0f);
                _activeVortex.Add(ribbon);
            }
            SpawnParticleBurst(center + Vector3.up * 1.1f, 28, new Color(0.65f, 0.92f, 1f, 0.85f), 0.24f, 0.95f, 2.0f, 5.0f, -0.2f, 0.7f, additive: true);
        }

        public static void PlayBerserkCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.9f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_eikthyr_hit", "sfx_wraith_alerted");
            SpawnExpandingRing(player.transform.position + Vector3.up * 0.2f, 0.4f, 4.5f, 0.50f, 0.24f, new Color(0.95f, 0.18f, 0.16f, 0.92f));
            SpawnParticleBurst(pos, 32, new Color(1f, 0.28f, 0.14f, 0.92f), 0.26f, 0.85f, 1.8f, 4.8f, -0.25f, 0.55f, additive: true);
        }

        public static void PlayBerserkRefresh(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 1.0f;
            if (pos == Vector3.zero) return;
            SpawnExpandingRing(player.transform.position + Vector3.up * 0.2f, 0.3f, 2.2f, 0.35f, 0.16f, new Color(1f, 0.32f, 0.16f, 0.85f));
            SpawnParticleBurst(pos, 14, new Color(1f, 0.40f, 0.18f, 0.90f), 0.18f, 0.55f, 1.2f, 3.2f, -0.2f, 0.4f, additive: true);
        }

        public static void PlayFlamebladeCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 1.0f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_cinder_rain_hit", "sfx_firework_explode");
            SpawnParticleBurst(pos, 22, new Color(1f, 0.52f, 0.15f, 0.92f), 0.22f, 0.70f, 1.2f, 3.4f, -0.25f, 0.45f, additive: true);
        }

        public static void PlayFeatherStepCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.5f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_dodge");
            SpawnParticleBurst(pos, 20, new Color(0.55f, 0.95f, 0.88f, 0.88f), 0.18f, 0.75f, 1.2f, 3.2f, -0.35f, 0.5f, additive: true);
        }

        public static void PlayWaterWalkCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.2f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_dodge");
            SpawnExpandingRing(pos, 0.3f, 2.8f, 0.55f, 0.16f, new Color(0.35f, 0.92f, 0.85f, 0.85f));
            SpawnParticleBurst(pos + Vector3.up * 0.4f, 18, new Color(0.45f, 0.95f, 0.90f, 0.88f), 0.18f, 0.70f, 1.0f, 2.6f, -0.2f, 0.45f, additive: true);
        }

        public static void PlayBifrostArrowCast(Player player)
        {
            if (player == null) return;
            Vector3 handPos = player.transform.position + Vector3.up * 2.1f + player.transform.right * 0.25f;
            VisEquipment? vis = player.GetComponent<VisEquipment>();
            if (vis != null)
            {
                if (LeftItemInstanceField?.GetValue(vis) is GameObject leftGo && leftGo != null)
                {
                    handPos = leftGo.transform.position;
                }
                else if (RightItemInstanceField?.GetValue(vis) is GameObject rightGo && rightGo != null)
                {
                    handPos = rightGo.transform.position;
                }
            }
            if (handPos == Vector3.zero) return;

            PlaySfxSafe(handPos, "sfx_lootspawn", "sfx_portal_teleport");
            EnsureSharedMaterials();
            Color[] colors =
            {
                new Color(1f, 0.25f, 0.25f, 0.95f),
                new Color(1f, 0.86f, 0.25f, 0.95f),
                new Color(0.28f, 0.96f, 0.55f, 0.95f),
                new Color(0.32f, 0.90f, 1f, 0.95f),
                new Color(0.70f, 0.45f, 1f, 0.95f)
            };

            for (int i = 0; i < colors.Length; i++)
            {
                float angle = i * (Mathf.PI * 2f / colors.Length);
                Vector3 offset = new(Mathf.Cos(angle) * 0.10f, 0f, Mathf.Sin(angle) * 0.10f);
                var go = new GameObject("VikingHomage_BifrostHandBeam");
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.SetPosition(0, handPos + offset + Vector3.up * 22f);
                line.SetPosition(1, handPos + offset);
                line.startWidth = 0.10f;
                line.endWidth = 0.16f;
                line.material = _lineMat;
                line.startColor = colors[i];
                line.endColor = colors[i];

                _activeBolts.Add(new ActiveBolt
                {
                    Go = go,
                    Line = line,
                    Start = handPos + offset + Vector3.up * 22f,
                    End = handPos + offset,
                    TravelDuration = 0.06f,
                    Elapsed = 0f,
                    Duration = 0.60f,
                    JitterTimer = 99f
                });
            }

            SpawnParticleBurst(handPos, 10, new Color(1f, 0.30f, 0.30f, 0.90f), 0.16f, 0.65f, 1.0f, 2.6f, -0.15f, 0.35f, additive: true);
            SpawnParticleBurst(handPos, 10, new Color(1f, 0.88f, 0.25f, 0.90f), 0.16f, 0.65f, 1.0f, 2.6f, -0.15f, 0.35f, additive: true);
            SpawnParticleBurst(handPos, 10, new Color(0.30f, 0.92f, 1f, 0.90f), 0.16f, 0.65f, 1.0f, 2.6f, -0.15f, 0.35f, additive: true);
        }

        public static void UpdateBifrostBowVfx(Player? player, bool active)
        {
            GameObject? bowObj = null;
            if (active && player != null && !player.IsDead())
            {
                ItemDrop.ItemData? weapon = player.GetCurrentWeapon();
                if (weapon?.m_shared != null &&
                    (weapon.m_shared.m_skillType == Skills.SkillType.Bows ||
                     weapon.m_shared.m_skillType == Skills.SkillType.Crossbows))
                {
                    VisEquipment? vis = player.GetComponent<VisEquipment>();
                    if (vis != null)
                    {
                        bowObj = weapon.m_shared.m_skillType == Skills.SkillType.Bows
                            ? LeftItemInstanceField?.GetValue(vis) as GameObject
                            : RightItemInstanceField?.GetValue(vis) as GameObject;
                    }
                }
            }

            if (!active || bowObj == null)
            {
                RestoreBifrostBowMaterials();
                return;
            }

            if (bowObj != _bifrostBowGo)
            {
                RestoreBifrostBowMaterials();
                _bifrostBowGo = bowObj;
                foreach (Renderer r in bowObj.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                    Material[] origs = r.sharedMaterials;
                    if (origs == null || origs.Length == 0) continue;
                    _bifrostBowOriginals[r] = origs;
                    var clones = new Material[origs.Length];
                    for (int i = 0; i < origs.Length; i++)
                    {
                        if (origs[i] == null) continue;
                        var clone = new Material(origs[i]);
                        var entry = new BifrostBowMatEntry
                        {
                            Mat = clone,
                            HasColor = clone.HasProperty("_Color"),
                            OrigColor = clone.HasProperty("_Color") ? clone.GetColor("_Color") : Color.white,
                            HasEmission = clone.HasProperty("_EmissionColor"),
                            OrigEmission = clone.HasProperty("_EmissionColor") ? clone.GetColor("_EmissionColor") : Color.black
                        };
                        if (entry.HasEmission)
                        {
                            clone.EnableKeyword("_EMISSION");
                        }
                        _bifrostBowClones.Add(entry);
                        clones[i] = clone;
                    }
                    r.sharedMaterials = clones;
                }
            }

            Color rainbow = Color.HSVToRGB((Time.time * 0.35f) % 1f, 0.72f, 1f);
            for (int i = 0; i < _bifrostBowClones.Count; i++)
            {
                BifrostBowMatEntry entry = _bifrostBowClones[i];
                if (entry.Mat == null) continue;
                if (entry.HasColor)
                {
                    entry.Mat.SetColor("_Color", Color.Lerp(entry.OrigColor, rainbow, 0.28f));
                }
                if (entry.HasEmission)
                {
                    entry.Mat.SetColor("_EmissionColor", entry.OrigEmission + rainbow * 0.42f);
                }
            }
        }

        private static void RestoreBifrostBowMaterials()
        {
            foreach (var kvp in _bifrostBowOriginals)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.sharedMaterials = kvp.Value;
                }
            }
            _bifrostBowOriginals.Clear();
            for (int i = 0; i < _bifrostBowClones.Count; i++)
            {
                if (_bifrostBowClones[i].Mat != null)
                {
                    UnityEngine.Object.Destroy(_bifrostBowClones[i].Mat);
                }
            }
            _bifrostBowClones.Clear();
            _bifrostBowGo = null;
        }

        public static void PlaySanctuaryCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.25f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_dverger_heal_start", "sfx_potion_ready");
            SpawnExpandingRing(pos, 0.5f, 4.2f, 0.65f, 0.20f, new Color(1f, 0.88f, 0.45f, 0.85f));
            SpawnParticleBurst(pos + Vector3.up * 0.6f, 24, new Color(0.85f, 0.98f, 0.55f, 0.85f), 0.20f, 1.05f, 0.8f, 2.2f, -0.25f, 0.6f, additive: true);
        }

        public static void PlayKinshipCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.25f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_boar_love", "sfx_dverger_heal_start");
            SpawnExpandingRing(pos, 0.5f, 4.5f, 0.65f, 0.18f, new Color(0.55f, 0.95f, 0.55f, 0.85f));
            SpawnParticleBurst(pos + Vector3.up * 0.6f, 22, new Color(0.75f, 1f, 0.62f, 0.88f), 0.18f, 0.95f, 0.8f, 2.2f, -0.2f, 0.55f, additive: true);
        }

        public static void PlayGoldenHarvestCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.25f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_lootspawn");
            SpawnExpandingRing(pos, 0.5f, 5.0f, 0.60f, 0.20f, new Color(1f, 0.86f, 0.30f, 0.88f));
            SpawnParticleBurst(pos + Vector3.up * 0.6f, 24, new Color(0.95f, 0.92f, 0.35f, 0.90f), 0.20f, 0.90f, 1.0f, 2.8f, -0.2f, 0.6f, additive: true);
        }

        public static void PlayGoldenHarvestPickSpark(Vector3 pos)
        {
            if (pos == Vector3.zero) return;
            _harvestSparkTimer -= Time.deltaTime;
            if (_harvestSparkTimer > 0f) return;
            _harvestSparkTimer = 0.12f;
            SpawnParticleBurst(pos, 5, new Color(1f, 0.88f, 0.35f, 0.90f), 0.14f, 0.55f, 0.6f, 1.8f, -0.25f, 0.25f, additive: true);
        }

        public static void PlayBifrostPillar(Vector3 groundPos, bool playSfx = true)
        {
            if (groundPos == Vector3.zero) return;
            if (playSfx)
            {
                PlaySfxSafe(groundPos, "sfx_portal_teleport", "sfx_thunder");
            }

            EnsureSharedMaterials();
            Color[] colors =
            {
                new Color(1f, 0.25f, 0.25f, 0.95f),
                new Color(1f, 0.86f, 0.25f, 0.95f),
                new Color(0.28f, 0.96f, 0.55f, 0.95f),
                new Color(0.32f, 0.90f, 1f, 0.95f),
                new Color(0.70f, 0.45f, 1f, 0.95f)
            };

            for (int i = 0; i < colors.Length; i++)
            {
                float angle = i * (Mathf.PI * 2f / colors.Length);
                Vector3 offset = new(Mathf.Cos(angle) * 0.28f, 0f, Mathf.Sin(angle) * 0.28f);
                var go = new GameObject("VikingHomage_BifrostPillar");
                var line = go.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.SetPosition(0, groundPos + offset + Vector3.up * 28f);
                line.SetPosition(1, groundPos + offset);
                line.startWidth = 0.28f;
                line.endWidth = 0.42f;
                line.material = _lineMat;
                line.startColor = colors[i];
                line.endColor = colors[i];

                _activeBolts.Add(new ActiveBolt
                {
                    Go = go,
                    Line = line,
                    Start = groundPos + offset + Vector3.up * 28f,
                    End = groundPos + offset,
                    TravelDuration = 0.08f,
                    Elapsed = 0f,
                    Duration = 0.85f,
                    JitterTimer = 99f
                });
            }

            SpawnExpandingRing(groundPos + Vector3.up * 0.15f, 0.4f, 4.2f, 0.70f, 0.26f, new Color(0.45f, 0.92f, 1f, 0.92f));
            SpawnParticleBurst(groundPos + Vector3.up * 1.0f, 32, new Color(1f, 0.88f, 0.45f, 0.92f), 0.24f, 0.95f, 1.5f, 4.8f, -0.3f, 0.65f, additive: true);
        }

        public static void PlayDreadCharge(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.9f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_wraith_alerted", "sfx_eikthyr_hit");
            SpawnExpandingRing(player.transform.position + Vector3.up * 0.2f, 0.3f, 3.2f, 0.45f, 0.18f, new Color(0.75f, 0.12f, 0.18f, 0.90f));
            SpawnParticleBurst(pos, 20, new Color(0.70f, 0.12f, 0.18f, 0.88f), 0.22f, 0.75f, 1.0f, 2.8f, -0.2f, 0.45f, additive: false);
        }

        public static void PlayChainLightningCharge(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 1.0f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_thunder", "sfx_eikthyr_hit");
            SpawnExpandingRing(player.transform.position + Vector3.up * 0.2f, 0.3f, 3.2f, 0.45f, 0.16f, new Color(0.45f, 0.88f, 1f, 0.90f));
            SpawnParticleBurst(pos, 22, new Color(0.55f, 0.92f, 1f, 0.95f), 0.18f, 0.70f, 1.4f, 3.6f, -0.2f, 0.45f, additive: true);
        }

        public static void PlayChainLightningImpact(Vector3 pos)
        {
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_lightning", "sfx_eikthyr_hit");
            SpawnParticleBurst(pos, 20, new Color(0.45f, 0.88f, 1f, 0.95f), 0.24f, 0.48f, 2.5f, 6.2f, 0.2f, 0.2f, additive: true);
        }

        public static void PlayShockwaveCharge(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.9f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_eikthyr_hit", "sfx_anvil_hit");
            SpawnExpandingRing(player.transform.position + Vector3.up * 0.2f, 0.3f, 3.0f, 0.45f, 0.18f, new Color(1f, 0.42f, 0.18f, 0.90f));
            SpawnParticleBurst(pos, 20, new Color(1f, 0.55f, 0.22f, 0.92f), 0.20f, 0.70f, 1.2f, 3.2f, -0.2f, 0.45f, additive: true);
        }

        public static void PlayLifesparkCast(Player player)
        {
            if (player == null) return;
            Vector3 pos = player.transform.position + Vector3.up * 0.25f;
            if (pos == Vector3.zero) return;
            PlaySfxSafe(pos, "sfx_dverger_heal_start", "sfx_potion_ready");
            SpawnExpandingRing(pos, 0.4f, 3.2f, 0.55f, 0.18f, new Color(1f, 0.88f, 0.38f, 0.88f));
            SpawnParticleBurst(pos + Vector3.up * 0.7f, 24, new Color(1f, 0.90f, 0.45f, 0.92f), 0.20f, 0.95f, 1.0f, 2.8f, -0.25f, 0.55f, additive: true);
        }

        private static void PlaySfxSafe(Vector3 pos, params string[] candidates)
        {
            if (pos != Vector3.zero && ZNetScene.instance != null)
            {
                for (int i = 0; i < candidates.Length; i++)
                {
                    if (SpawnPrefabSafe(candidates[i], pos, Quaternion.identity, 3.5f))
                    {
                        return;
                    }
                }
            }
            if (candidates.Length > 0)
            {
                VikingHubTheme.PlaySfx(candidates[0]);
            }
        }

        public static void PlayKinshipFeed(Vector3 pos)
        {
            if (pos == Vector3.zero) return;
            SpawnParticleBurst(pos, 16, new Color(0.55f, 1f, 0.55f, 0.9f), 0.20f, 0.85f, 0.8f, 2.2f, -0.2f, 0.4f, additive: true);
        }

        public static void UpdateFlamebladeVfx(Player? player, bool active)
        {
            GameObject? weaponObj = null;
            if (active && player != null && !player.IsDead() && IsMeleeWeaponEquipped(player))
            {
                VisEquipment? vis = player.GetComponent<VisEquipment>();
                if (vis != null)
                {
                    weaponObj = RightItemInstanceField?.GetValue(vis) as GameObject;
                }
            }

            if (!active || weaponObj == null)
            {
                if (_flamebladeGo != null)
                {
                    UnityEngine.Object.Destroy(_flamebladeGo);
                    _flamebladeGo = null;
                }
                return;
            }

            if (_flamebladeGo != null && _flamebladeGo.transform.parent == weaponObj.transform) return;
            if (_flamebladeGo != null) UnityEngine.Object.Destroy(_flamebladeGo);

            ComputeWeaponBladePlacement(weaponObj, out Vector3 bladeLocalPos, out float bladeScale);

            GameObject? burningPrefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("vfx_Burning") : null;
            if (burningPrefab != null)
            {
                _flamebladeGo = UnityEngine.Object.Instantiate(burningPrefab, weaponObj.transform, false);
                _flamebladeGo.name = "VikingHomage_FlamebladeVfx";
                _flamebladeGo.transform.localPosition = bladeLocalPos;
                _flamebladeGo.transform.localRotation = Quaternion.identity;
                _flamebladeGo.transform.localScale = Vector3.one * bladeScale;

                foreach (TimedDestruction td in _flamebladeGo.GetComponentsInChildren<TimedDestruction>(true))
                {
                    UnityEngine.Object.Destroy(td);
                }
                foreach (ZNetView nv in _flamebladeGo.GetComponentsInChildren<ZNetView>(true))
                {
                    UnityEngine.Object.Destroy(nv);
                }
                foreach (ZSFX zsfx in _flamebladeGo.GetComponentsInChildren<ZSFX>(true))
                {
                    UnityEngine.Object.Destroy(zsfx);
                }
                foreach (ParticleSystem ps in _flamebladeGo.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = ps.main;
                    main.loop = true;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    main.startSizeMultiplier *= 0.72f;
                    var em = ps.emission;
                    em.rateOverTimeMultiplier *= 0.55f;
                }
                foreach (Light light in _flamebladeGo.GetComponentsInChildren<Light>(true))
                {
                    light.intensity *= 0.45f;
                    light.range *= 0.65f;
                }
                return;
            }

            EnsureSharedMaterials();
            _flamebladeGo = new GameObject("VikingHomage_FlamebladeVfx");
            _flamebladeGo.transform.SetParent(weaponObj.transform, false);
            _flamebladeGo.transform.localPosition = bladeLocalPos;

            var fallbackPs = _flamebladeGo.AddComponent<ParticleSystem>();
            var fallbackMain = fallbackPs.main;
            fallbackMain.loop = true;
            fallbackMain.playOnAwake = true;
            fallbackMain.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.50f);
            fallbackMain.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.26f);
            fallbackMain.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
            fallbackMain.startColor = new Color(1f, 0.45f, 0.12f, 0.85f);
            fallbackMain.simulationSpace = ParticleSystemSimulationSpace.World;
            fallbackMain.maxParticles = 32;

            var emission = fallbackPs.emission;
            emission.enabled = true;
            emission.rateOverTime = 24f;

            var shape = fallbackPs.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            fallbackPs.GetComponent<ParticleSystemRenderer>().material = _additiveParticleMat;
        }

        private static void ComputeWeaponBladePlacement(GameObject weaponObj, out Vector3 localPos, out float scale)
        {
            Bounds combined = default;
            bool hasBounds = false;

            foreach (Renderer r in weaponObj.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                Bounds lb = r switch
                {
                    MeshRenderer mr => mr.GetComponent<MeshFilter>()?.sharedMesh != null
                        ? mr.GetComponent<MeshFilter>().sharedMesh.bounds
                        : default,
                    SkinnedMeshRenderer smr => smr.localBounds,
                    _ => default
                };
                if (lb.size == Vector3.zero) continue;

                Matrix4x4 toWeapon = weaponObj.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                Vector3 c = lb.center;
                Vector3 e = lb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 pt = toWeapon.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                            if (!hasBounds)
                            {
                                combined = new Bounds(pt, Vector3.zero);
                                hasBounds = true;
                            }
                            else
                            {
                                combined.Encapsulate(pt);
                            }
                        }
                    }
                }
            }

            if (!hasBounds)
            {
                localPos = new Vector3(0f, 0.45f, 0f);
                scale = 0.30f;
                return;
            }

            Vector3 size = combined.size;
            Vector3 center = combined.center;
            int axis = 1;
            if (size.x >= size.y && size.x >= size.z) axis = 0;
            else if (size.z >= size.x && size.z >= size.y) axis = 2;

            float maxAxis = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            float sign = center[axis] >= 0f ? 1f : -1f;
            center[axis] += sign * (size[axis] * 0.22f);
            localPos = center;
            scale = Mathf.Clamp(maxAxis * 0.28f, 0.14f, 0.34f);
        }

        private static bool IsMeleeWeaponEquipped(Player player)
        {
            ItemDrop.ItemData? weapon = player.GetCurrentWeapon();
            if (weapon?.m_shared == null) return false;
            ItemDrop.ItemData.ItemType itemType = weapon.m_shared.m_itemType;
            if (itemType != ItemDrop.ItemData.ItemType.OneHandedWeapon &&
                itemType != ItemDrop.ItemData.ItemType.TwoHandedWeapon &&
                itemType != ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft)
            {
                return false;
            }
            Skills.SkillType skill = weapon.m_shared.m_skillType;
            return skill != Skills.SkillType.None &&
                   skill != Skills.SkillType.Unarmed &&
                   skill != Skills.SkillType.Bows &&
                   skill != Skills.SkillType.Crossbows &&
                   skill != Skills.SkillType.ElementalMagic &&
                   skill != Skills.SkillType.BloodMagic;
        }

        public static void UpdateSanctuaryVfx(Player? player, bool active)
        {
            if (!active || player == null || player.IsDead())
            {
                if (_sanctuaryGo != null)
                {
                    UnityEngine.Object.Destroy(_sanctuaryGo);
                    _sanctuaryGo = null;
                }
                return;
            }

            if (_sanctuaryGo != null) return;

            EnsureSharedMaterials();
            _sanctuaryGo = new GameObject("VikingHomage_SanctuaryVfx");
            _sanctuaryGo.transform.SetParent(player.transform, false);
            _sanctuaryGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);

            var ps = _sanctuaryGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.28f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.35f);
            main.startColor = new Color(1f, 0.86f, 0.45f, 0.55f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 24;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 8f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.8f;

            ps.GetComponent<ParticleSystemRenderer>().material = _additiveParticleMat;
        }

        // -------------------------------------------------------------------------
        // Shared Helpers & Lifecycle Updates
        // -------------------------------------------------------------------------
        private static bool SpawnPrefabSafe(string prefabName, Vector3 pos, Quaternion rot, float scale, float fallbackDestroySec = 5f)
        {
            if (pos == Vector3.zero || ZNetScene.instance == null) return false;
            GameObject? prefab = ZNetScene.instance.GetPrefab(prefabName);
            if (prefab == null) return false;

            GameObject go = UnityEngine.Object.Instantiate(prefab, pos, rot);
            if (Mathf.Abs(scale - 1f) > 0.01f)
            {
                go.transform.localScale = Vector3.one * scale;
            }
            if (go.GetComponent<TimedDestruction>() == null)
            {
                UnityEngine.Object.Destroy(go, fallbackDestroySec);
            }
            return true;
        }

        private static void SpawnParticleBurst(
            Vector3 pos,
            int count,
            Color color,
            float size,
            float lifetime,
            float minSpeed,
            float maxSpeed,
            float gravityMod,
            float spawnRadius,
            bool additive)
        {
            if (pos == Vector3.zero) return;
            EnsureSharedMaterials();

            var go = new GameObject("VikingHomage_ParticleBurst");
            go.transform.position = pos;

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = lifetime;
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.65f, size * 1.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startColor = color;
            main.gravityModifier = gravityMod;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count + 4;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Mathf.Max(0.05f, spawnRadius);

            var colOverLife = ps.colorOverLifetime;
            colOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.material = additive ? _additiveParticleMat : _alphaParticleMat;

            ps.Emit(count);
            UnityEngine.Object.Destroy(go, lifetime + 0.5f);
        }

        private static void SpawnExpandingRing(Vector3 center, float startRadius, float endRadius, float duration, float width, Color color)
        {
            if (center == Vector3.zero) return;
            EnsureSharedMaterials();

            const int segments = 36;
            var go = new GameObject("VikingHomage_ExpandingRing");
            go.transform.position = center;

            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = segments;
            line.startWidth = width;
            line.endWidth = width;
            line.material = _lineMat;
            line.startColor = color;
            line.endColor = color;

            var ring = new ActiveRing
            {
                Go = go,
                Line = line,
                Center = center,
                StartRadius = startRadius,
                EndRadius = endRadius,
                Elapsed = 0f,
                Duration = duration,
                BaseColor = color
            };
            SetRingPositions(ring, startRadius);
            _activeRings.Add(ring);
        }

        private static void SetRingPositions(ActiveRing ring, float radius)
        {
            int count = ring.Line.positionCount;
            for (int i = 0; i < count; i++)
            {
                float ang = i * (Mathf.PI * 2f / count);
                ring.Line.SetPosition(i, ring.Center + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius));
            }
        }

        private static void UpdateRings(float dt)
        {
            for (int i = _activeRings.Count - 1; i >= 0; i--)
            {
                ActiveRing ring = _activeRings[i];
                ring.Elapsed += dt;
                if (ring.Elapsed >= ring.Duration || ring.Go == null)
                {
                    if (ring.Go != null) UnityEngine.Object.Destroy(ring.Go);
                    _activeRings.RemoveAt(i);
                    continue;
                }

                float t = ring.Elapsed / ring.Duration;
                float eased = 1f - (1f - t) * (1f - t);
                float r = Mathf.Lerp(ring.StartRadius, ring.EndRadius, eased);
                SetRingPositions(ring, r);

                Color c = ring.BaseColor;
                c.a = ring.BaseColor.a * (1f - t);
                ring.Line.startColor = c;
                ring.Line.endColor = c;
            }
        }

        private static void SpawnLightningBolt(Vector3 start, Vector3 end, float duration)
        {
            if (start == Vector3.zero || end == Vector3.zero) return;
            EnsureSharedMaterials();

            const int points = 12;
            var go = new GameObject("VikingHomage_LightningBolt");
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = points;
            line.startWidth = 0.14f;
            line.endWidth = 0.08f;
            line.material = _lineMat;
            Color boltCol = new(0.65f, 0.92f, 1f, 1f);
            line.startColor = boltCol;
            line.endColor = boltCol;

            var bolt = new ActiveBolt
            {
                Go = go,
                Line = line,
                Start = start,
                End = end,
                TravelDuration = 0.14f,
                Elapsed = 0f,
                Duration = duration,
                JitterTimer = 0f
            };
            SetBoltPositions(bolt, start);
            _activeBolts.Add(bolt);
        }

        private static void SetBoltPositions(ActiveBolt bolt, Vector3 currentEnd)
        {
            int points = bolt.Line.positionCount;
            Vector3 dir = currentEnd - bolt.Start;
            Vector3 perpA = Vector3.Cross(dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward, Vector3.up);
            if (perpA.sqrMagnitude < 0.01f) perpA = Vector3.right;
            perpA.Normalize();
            Vector3 perpB = Vector3.Cross(dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward, perpA).normalized;

            for (int i = 0; i < points; i++)
            {
                float t = (float)i / (points - 1);
                Vector3 p = Vector3.Lerp(bolt.Start, currentEnd, t);
                if (i > 0 && i < points - 1)
                {
                    float jitterA = UnityEngine.Random.Range(-0.35f, 0.35f);
                    float jitterB = UnityEngine.Random.Range(-0.35f, 0.35f);
                    p += perpA * jitterA + perpB * jitterB;
                }
                bolt.Line.SetPosition(i, p);
            }
        }

        private static void UpdateBolts(float dt)
        {
            for (int i = _activeBolts.Count - 1; i >= 0; i--)
            {
                ActiveBolt bolt = _activeBolts[i];
                bolt.Elapsed += dt;
                if (bolt.Elapsed >= bolt.Duration || bolt.Go == null)
                {
                    if (bolt.Go != null) UnityEngine.Object.Destroy(bolt.Go);
                    _activeBolts.RemoveAt(i);
                    continue;
                }

                float travelT = Mathf.Clamp01(bolt.Elapsed / bolt.TravelDuration);
                Vector3 currentEnd = Vector3.Lerp(bolt.Start, bolt.End, travelT);

                bolt.JitterTimer -= dt;
                if (travelT < 1f || bolt.JitterTimer <= 0f)
                {
                    bolt.JitterTimer = 0.055f;
                    SetBoltPositions(bolt, currentEnd);
                }

                float holdEnd = bolt.TravelDuration + 0.15f;
                float a = bolt.Elapsed <= holdEnd
                    ? 1f
                    : Mathf.Clamp01(1f - (bolt.Elapsed - holdEnd) / Mathf.Max(0.01f, bolt.Duration - holdEnd));
                Color c = new(0.65f, 0.92f, 1f, a);
                bolt.Line.startColor = c;
                bolt.Line.endColor = c;
            }
        }

        private static void EnsureSharedMaterials()
        {
            if (_softParticleTex == null)
            {
                const int sz = 32;
                _softParticleTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp
                };
                float half = (sz - 1) * 0.5f;
                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        float dx = (x - half) / half;
                        float dy = (y - half) / half;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(1f - d);
                        a *= a;
                        _softParticleTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                _softParticleTex.Apply();
            }

            Shader? spriteShader = Shader.Find("Sprites/Default");
            if (_additiveParticleMat == null && spriteShader != null)
            {
                _additiveParticleMat = new Material(spriteShader)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    mainTexture = _softParticleTex
                };
                _additiveParticleMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                _additiveParticleMat.SetInt("_DstBlend", (int)BlendMode.One);
            }

            if (_alphaParticleMat == null && spriteShader != null)
            {
                _alphaParticleMat = new Material(spriteShader)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    mainTexture = _softParticleTex
                };
            }

            if (_lineMat == null && spriteShader != null)
            {
                _lineMat = new Material(spriteShader)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
            }
        }
    }
}
