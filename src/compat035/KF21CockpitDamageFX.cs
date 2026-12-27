using System;
using System.Collections.Generic;
using UnityEngine;

namespace KF21Compat035
{
    // =========================================================================
    // KAI KF-21 BORAMAE — CANOPY GLASS DESTRUCTION + COCKPIT LOSS-OF-CONTROL FX
    //   1. 4-Stage Night-Safe Canopy Glass Fracture (0=Clear, 1=Spiderweb,
    //      2=Heavy Web+Soot+Flutter, 3=Blown-Out Hole + 3D Flying Glass Shards!)
    //      Strictly preserves URP/Lit Transparent (zero emission/metallic/envRefl)
    //      so cracks NEVER whiteout under +8 EV night auto-exposure!
    //   2. Multi-Signal Flight Loss-of-Control Detector (Stall AoA, Spin Rate,
    //      Broken Parts, Cockpit HP, Engine Failure, Disabled)
    //   3. Exposes real-time Buffet/HydroFail signals to KF21VisualAnimSync
    //      (HOTAS stick/pedal shake & asymmetric wing-loss pull + throttle shudder)
    //   4. Intermittent Cockpit Electrical Sparks, Low-Density Smoke & Interior Scorch
    //   5. Plan B Synchronized Native PhysicalHUDRoot Voltage-Drop Fault Flicker!
    // =========================================================================
    public class KF21CockpitDamageFX : MonoBehaviour
    {
        private Aircraft _ac;
        private Canopy _canopy;
        private UnitPart _cockpitPart;
        private KF21DamageModelSync _dmgSync;
        private Turbojet[] _turbojets;

        // Canopy Glass Renderer & Instanced Night-Safe Material
        private MeshRenderer _glassRenderer;
        private Material _glassMat;
        private Vector3 _glassBaseLocalPos;
        private bool _glassBaseCaptured;
        private int _currentGlassStage; // 0..3
        private float _glassImpactTimer;
        private bool _shatterBurstFired;

        // Cockpit Structural Interior Scorch Materials
        private readonly List<(Material mat, Color baseCol)> _interiorMats = new List<(Material, Color)>();
        private float _lastScorchT = -1f;

        // 3D Particle Systems (Glass Shards, Electrical Sparks, Subtle Cockpit Smoke)
        private ParticleSystem _shardPs;
        private ParticleSystem _sparkPsL;
        private ParticleSystem _sparkPsR;
        private ParticleSystem _smokePs;
        private float _nextSparkTime;

        // Plan B Native PhysicalHUDRoot Fault Sync (cached via reflection, 0 GC!)
        private Component _physHudRoot;
        private System.Reflection.MethodInfo _physSetHudActive;
        private bool _physHudSearched;
        private bool _physHudMutedByFault;

        // Cached Static Procedural Canopy Fracture & Particle Textures (shared across all KF-21 spawns!)
        private static Texture2D _texGlassStage1;
        private static Texture2D _texGlassStage2;
        private static Texture2D _texGlassStage3;
        private static Texture2D _texSoftSmoke;
        private static Texture2D _texSparkDot;
        private static Texture2D _texGlassShard;

        // Public Telemetry Signals consumed by KF21FullScreenLad & KF21VisualAnimSync
        public float GlassDamage01 { get; private set; }
        public int   GlassStage    => _currentGlassStage;
        public float StallSeverity { get; private set; }
        public bool  IsSpinning    { get; private set; }
        public float CritDamage01  { get; private set; }
        public bool  IsBrownoutOff { get; private set; }
        public float StickBuffetAmp { get; private set; }
        public Vector2 HydroFailBias { get; private set; } // x=rollBias, y=pitchBias
        public float ThrottleShudder { get; private set; }
        public float CurrentAoADeg { get; private set; }
        public bool  LeftWingLost  { get; private set; }
        public bool  RightWingLost { get; private set; }

        private bool _initialized;

        public void Initialize(Aircraft aircraft)
        {
            if (_initialized || aircraft == null) return;
            _initialized = true;
            _ac = aircraft;
            _canopy = aircraft.GetComponentInChildren<Canopy>(true);
            _dmgSync = aircraft.GetComponent<KF21DamageModelSync>();
            _turbojets = aircraft.GetComponentsInChildren<Turbojet>(true);

            // Locate native cockpit UnitPart
            if (aircraft.partLookup != null)
            {
                for (int i = 0; i < aircraft.partLookup.Count; i++)
                {
                    var up = aircraft.partLookup[i];
                    if (up != null && up.gameObject != null && up.gameObject.name.Equals("cockpit", StringComparison.OrdinalIgnoreCase))
                    {
                        _cockpitPart = up;
                        break;
                    }
                }
            }

            // Locate KF21_window_lf canopy glass & isolate its material instance cleanly
            foreach (var mr in aircraft.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                string nm = mr.gameObject.name;
                if (nm == "KF21_window_lf")
                {
                    _glassRenderer = mr;
                    _glassBaseLocalPos = mr.transform.localPosition;
                    _glassBaseCaptured = true;
                    var mats = mr.materials; // instanced once per aircraft
                    if (mats != null && mats.Length > 0 && mats[0] != null)
                    {
                        _glassMat = mats[0];
                        EnsureNightSafeGlassMat(_glassMat);
                    }
                }
                else if (nm == "KF21_Cockpit_Static")
                {
                    var mats = mr.materials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m == null || !m.HasProperty("_BaseColor")) continue;
                        string mn = m.name ?? "";
                        if (mn.Contains("HeroStruct") || mn.Contains("HeroDark") || mn.Contains("Coaming"))
                            _interiorMats.Add((m, m.GetColor("_BaseColor")));
                    }
                }
            }

            EnsureFractureTexturesBuilt();
            BuildCockpitParticles();
        }

        private static void EnsureNightSafeGlassMat(Material m)
        {
            if (m == null) return;
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_SpecularHighlights")) { m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
            if (m.HasProperty("_EnvironmentReflections")) { m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
            if (m.HasProperty("_EmissionColor")) { m.SetColor("_EmissionColor", Color.black); m.DisableKeyword("_EMISSION"); }
        }

        // =====================================================================
        // PROCEDURAL NIGHT-SAFE 512x512 CANOPY FRACTURE TEXTURES (STAGES 1..3)
        //   Dark-grey/cool-slate translucent cracks (RGB 0.16..0.38, ZERO whiteout!)
        // =====================================================================
        private static void EnsureFractureTexturesBuilt()
        {
            if (_texGlassStage1 != null) return;
            _texGlassStage1 = BuildGlassTexture(1, 512);
            _texGlassStage2 = BuildGlassTexture(2, 512);
            _texGlassStage3 = BuildGlassTexture(3, 512);
        }

        private static Texture2D BuildGlassTexture(int stage, int res)
        {
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false)
            {
                name = $"KF21_CanopyGlass_DmgStage{stage}",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[res * res];
            // Base ultra-clear canopy tint (matches SKILL.md verified night-safe glass: RGB ~ 8..13, Alpha ~ 7!)
            byte baseA = (byte)(stage == 1 ? 9 : (stage == 2 ? 13 : 16));
            for (int i = 0; i < px.Length; i++)
                px[i] = new Color32(10, 13, 16, baseA);

            var rng = new System.Random(2100 + stage * 97);

            void BlendPx(int x, int y, byte r, byte g, byte b, byte a)
            {
                if (x < 0 || x >= res || y < 0 || y >= res) return;
                int idx = y * res + x;
                if (a > px[idx].a)
                    px[idx] = new Color32(r, g, b, a);
            }

            void DrawLine(float x0, float y0, float x1, float y1, float thick, byte r, byte g, byte b, byte a)
            {
                float dx = x1 - x0, dy = y1 - y0;
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(dx * dx + dy * dy) * 1.4f));
                int rad = Mathf.Max(0, Mathf.FloorToInt(thick * 0.5f));
                for (int s = 0; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    int cx = Mathf.RoundToInt(x0 + dx * t);
                    int cy = Mathf.RoundToInt(y0 + dy * t);
                    for (int oy = -rad; oy <= rad; oy++)
                        for (int ox = -rad; ox <= rad; ox++)
                            BlendPx(cx + ox, cy + oy, r, g, b, a);
                }
            }

            void DrawImpactStar(float cx, float cy, float maxR, int rays, int rings, bool breachHole)
            {
                // Radial fracture rays with realistic jagged kinks
                float[] rayAngles = new float[rays];
                for (int ri = 0; ri < rays; ri++)
                {
                    float ang = (ri / (float)rays) * Mathf.PI * 2f + (float)(rng.NextDouble() - 0.5) * 0.25f;
                    rayAngles[ri] = ang;
                    float len = maxR * (0.45f + (float)rng.NextDouble() * 0.65f);
                    float px0 = cx, py0 = cy;
                    int segs = 5;
                    for (int sg = 1; sg <= segs; sg++)
                    {
                        float f = sg / (float)segs;
                        float jitter = (float)(rng.NextDouble() - 0.5) * 0.16f;
                        float px1 = cx + Mathf.Cos(ang + jitter) * (len * f);
                        float py1 = cy + Mathf.Sin(ang + jitter) * (len * f);
                        byte alpha = (byte)Mathf.Lerp(175f, 65f, f);
                        // Cool dark-slate crack core (looks crisp by day, NEVER glows white at night!)
                        DrawLine(px0, py0, px1, py1, sg <= 2 ? 2.2f : 1.2f, 58, 72, 82, alpha);
                        px0 = px1; py0 = py1;
                    }
                }
                // Concentric spiderweb cross-fractures
                for (int rIdx = 1; rIdx <= rings; rIdx++)
                {
                    float rr = maxR * (rIdx / (float)(rings + 1)) * 0.72f;
                    byte alpha = (byte)Mathf.Lerp(160f, 75f, rIdx / (float)(rings + 1));
                    for (int ri = 0; ri < rays; ri++)
                    {
                        if (rng.NextDouble() < 0.22) continue;
                        float a0 = rayAngles[ri];
                        float a1 = rayAngles[(ri + 1) % rays];
                        DrawLine(cx + Mathf.Cos(a0) * rr, cy + Mathf.Sin(a0) * rr,
                                 cx + Mathf.Cos(a1) * rr, cy + Mathf.Sin(a1) * rr,
                                 1.1f, 52, 64, 74, alpha);
                    }
                }
                // Impact core or blown-out breach hole rim
                float holeR = breachHole ? maxR * 0.34f : maxR * 0.08f;
                int ir = Mathf.CeilToInt(holeR + 8f);
                for (int oy = -ir; oy <= ir; oy++)
                {
                    for (int ox = -ir; ox <= ir; ox++)
                    {
                        float d = Mathf.Sqrt(ox * ox + oy * oy);
                        float jag = Mathf.Sin(Mathf.Atan2(oy, ox) * 9f) * (breachHole ? 6.5f : 1.5f);
                        float dj = d + jag;
                        int xx = Mathf.RoundToInt(cx + ox), yy = Mathf.RoundToInt(cy + oy);
                        if (xx < 0 || xx >= res || yy < 0 || yy >= res) continue;
                        if (breachHole && dj < holeR)
                        {
                            // Complete transparent breach hole!
                            px[yy * res + xx] = new Color32(0, 0, 0, 0);
                        }
                        else if (dj < holeR + (breachHole ? 7f : 4f))
                        {
                            // Dark scorched jagged fracture edge
                            px[yy * res + xx] = new Color32(28, 34, 40, 185);
                        }
                    }
                }
            }

            if (stage == 1)
            {
                DrawImpactStar(res * 0.34f, res * 0.56f, res * 0.19f, 12, 3, false);
                DrawImpactStar(res * 0.72f, res * 0.42f, res * 0.14f, 10, 2, false);
            }
            else if (stage == 2)
            {
                DrawImpactStar(res * 0.32f, res * 0.58f, res * 0.30f, 16, 5, false);
                DrawImpactStar(res * 0.68f, res * 0.44f, res * 0.26f, 14, 4, false);
                DrawImpactStar(res * 0.52f, res * 0.74f, res * 0.20f, 12, 3, false);
            }
            else
            {
                DrawImpactStar(res * 0.36f, res * 0.56f, res * 0.36f, 18, 6, true);
                DrawImpactStar(res * 0.70f, res * 0.46f, res * 0.28f, 15, 5, true);
                DrawImpactStar(res * 0.50f, res * 0.26f, res * 0.22f, 12, 3, false);
            }

            // Subtle dark edge soot/grime for Stage 2-3 (never bright!)
            if (stage >= 2)
            {
                float sootMax = stage == 3 ? 82f : 44f;
                for (int y = 0; y < res; y++)
                {
                    float ey = Mathf.Min(y, res - 1 - y) / (res * 0.22f);
                    for (int x = 0; x < res; x++)
                    {
                        float ex = Mathf.Min(x, res - 1 - x) / (res * 0.22f);
                        float edge = 1f - Mathf.Clamp01(Mathf.Min(ex, ey));
                        if (edge > 0.01f)
                        {
                            byte sa = (byte)(edge * edge * sootMax);
                            int idx = y * res + x;
                            if (sa > px[idx].a)
                                px[idx] = new Color32(18, 20, 22, sa);
                        }
                    }
                }
            }

            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        // =====================================================================
        // 3D COCKPIT SHARDS, ELECTRICAL SPARKS & SOFT WISPY SMOKE PARTICLE SYSTEMS
        // =====================================================================
        private static void EnsureParticleTexturesBuilt()
        {
            if (_texSoftSmoke != null) return;
            const int S = 64;
            float c = (S - 1) * 0.5f;

            // 1. Soft multi-lobe wispy smoke cloud puff (strictly 0 alpha at edges -> ZERO square paper quads!)
            _texSoftSmoke = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var pSmk = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float nx = (x - c) / c;
                    float ny = (y - c) / c;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float ang = Mathf.Atan2(ny, nx);
                    float wisp = 1f + 0.14f * Mathf.Sin(ang * 3f + 0.7f) + 0.09f * Mathf.Cos(ang * 5f - 1.2f);
                    float t = Mathf.Clamp01(1f - (r / (0.88f * wisp)));
                    float a = t * t * (3f - 2f * t); // C1-smooth cubic falloff to 0 before border!
                    pSmk[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            _texSoftSmoke.SetPixels32(pSmk); _texSoftSmoke.Apply(false, true);

            // 2. Tight hot-core radial spark flare
            _texSparkDot = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var pSpk = new Color32[S * S];
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float nx = (x - c) / c, ny = (y - c) / c;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.6f);
                    pSpk[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            _texSparkDot.SetPixels32(pSpk); _texSparkDot.Apply(false, true);

            // 3. Sharp irregular crystalline glass shard silhouette
            _texGlassShard = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            var pShd = new Color32[S * S];
            Vector2[] poly = { new Vector2(0.05f, 0.85f), new Vector2(0.72f, 0.25f), new Vector2(0.35f, -0.82f), new Vector2(-0.62f, -0.45f), new Vector2(-0.78f, 0.35f) };
            for (int y = 0; y < S; y++)
            {
                float ny = (y - c) / c;
                for (int x = 0; x < S; x++)
                {
                    float nx = (x - c) / c;
                    bool inside = false;
                    for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                    {
                        if (((poly[i].y > ny) != (poly[j].y > ny)) &&
                            (nx < (poly[j].x - poly[i].x) * (ny - poly[i].y) / (poly[j].y - poly[i].y + 1e-5f) + poly[i].x))
                            inside = !inside;
                    }
                    pShd[y * S + x] = inside ? new Color32(235, 248, 255, 195) : new Color32(0, 0, 0, 0);
                }
            }
            _texGlassShard.SetPixels32(pShd); _texGlassShard.Apply(false, true);
        }

        private void BuildCockpitParticles()
        {
            EnsureParticleTexturesBuilt();
            Transform parent = _glassRenderer != null ? _glassRenderer.transform.parent : _ac.transform;
            Vector3 ckpCenter = _ac.transform.TransformPoint(new Vector3(0f, 0.35f, 6.75f));
            Shader pSh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");

            // 1. 3D Canopy Glass Shards Burst (one-shot high-speed aft spray on Stage 3 shatter!)
            _shardPs = CreatePs("KF21_CanopyGlassShards", parent, ckpCenter + _ac.transform.up * 0.42f + _ac.transform.forward * 0.20f, pSh,
                _texGlassShard, new Color(0.68f, 0.78f, 0.86f, 0.58f), additive: false, loop: false);
            if (_shardPs != null)
            {
                var main = _shardPs.main;
                main.duration = 0.6f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 11f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.055f);
                main.startRotation3D = true;
                main.gravityModifier = 0.4f;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.maxParticles = 40;
                var sh = _shardPs.shape;
                sh.shapeType = ParticleSystemShapeType.Box;
                sh.scale = new Vector3(0.58f, 0.20f, 0.65f);
                var vel = _shardPs.velocityOverLifetime;
                vel.enabled = true;
                // ALL 3 axes MUST use identical TwoConstants mode in Unity ParticleSystem!
                vel.x = new ParticleSystem.MinMaxCurve(-1.2f, 1.2f);
                vel.y = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);
                vel.z = new ParticleSystem.MinMaxCurve(-18f, -9f);
                var rot = _shardPs.rotationOverLifetime;
                rot.enabled = true;
                rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
            }

            // 2. Left & Right Console Electrical Spark Bursts (short bright cyan-white arcs!)
            _sparkPsL = CreateSparkPs("KF21_CockpitSparks_L", parent, _ac.transform.TransformPoint(new Vector3(-0.34f, 0.36f, 6.95f)), pSh);
            _sparkPsR = CreateSparkPs("KF21_CockpitSparks_R", parent, _ac.transform.TransformPoint(new Vector3(+0.34f, 0.36f, 6.95f)), pSh);

            // 3. Soft Translucent Wispy Cockpit Smoke (radial puff + fade-in/out + gentle expand -> ZERO black paper squares!)
            _smokePs = CreatePs("KF21_CockpitSmoke", parent, _ac.transform.TransformPoint(new Vector3(0f, 0.14f, 6.82f)), pSh,
                _texSoftSmoke, new Color(0.56f, 0.60f, 0.64f, 0.15f), additive: false, loop: true);
            if (_smokePs != null)
            {
                var main = _smokePs.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.8f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.22f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.maxParticles = 20;
                var em = _smokePs.emission;
                em.enabled = true;
                em.rateOverTime = 0f;
                var sh = _smokePs.shape;
                sh.shapeType = ParticleSystemShapeType.Box;
                sh.scale = new Vector3(0.42f, 0.05f, 0.28f);
                var vel = _smokePs.velocityOverLifetime;
                vel.enabled = true;
                // ALL 3 axes MUST use identical TwoConstants mode in Unity ParticleSystem!
                vel.x = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
                vel.y = new ParticleSystem.MinMaxCurve(0.16f, 0.28f);
                vel.z = new ParticleSystem.MinMaxCurve(-0.22f, -0.08f);
                var colLife = _smokePs.colorOverLifetime;
                colLife.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(new Color(0.60f, 0.64f, 0.68f), 0f), new GradientColorKey(new Color(0.42f, 0.45f, 0.48f), 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.22f), new GradientAlphaKey(0.65f, 0.65f), new GradientAlphaKey(0f, 1f) });
                colLife.color = new ParticleSystem.MinMaxGradient(grad);
                var szLife = _smokePs.sizeOverLifetime;
                szLife.enabled = true;
                szLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.65f, 1f, 1.85f));
                var rot = _smokePs.rotationOverLifetime;
                rot.enabled = true;
                rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            }
        }

        private static ParticleSystem CreateSparkPs(string name, Transform parent, Vector3 worldPos, Shader sh)
        {
            var ps = CreatePs(name, parent, worldPos, sh, _texSparkDot, new Color(0.75f, 0.92f, 1.00f, 0.95f), additive: true, loop: false);
            if (ps == null) return null;
            var main = ps.main;
            main.duration = 0.25f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.30f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.7f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.010f, 0.024f);
            main.gravityModifier = 0.8f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 24;
            var shM = ps.shape;
            shM.shapeType = ParticleSystemShapeType.Hemisphere;
            shM.radius = 0.03f;
            var em = ps.emission;
            em.enabled = false;
            return ps;
        }

        private static ParticleSystem CreatePs(string name, Transform parent, Vector3 worldPos, Shader sh, Texture2D tex, Color col, bool additive, bool loop)
        {
            var go = new GameObject(name);
            go.layer = 14;
            go.transform.SetParent(parent, true);
            go.transform.position = worldPos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = loop;
            main.startColor = col;
            var em = ps.emission;
            em.enabled = false;
            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null && sh != null)
            {
                var mat = new Material(sh) { name = name + "_Mat" };
                if (tex != null)
                {
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
                }
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
                if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
                if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
                if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = 3100;
                psr.sharedMaterial = mat;
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        // =====================================================================
        // REAL-TIME FLIGHT LOSS-OF-CONTROL, GLASS SHATTER & PHYSICALHUD FAULT LOOP
        // =====================================================================
        private void LateUpdate()
        {
            if (!_initialized || _ac == null) return;
            float dt = Time.unscaledDeltaTime;

            bool isPlayer = (CombatHUD.i == null || CombatHUD.i.aircraft == null || CombatHUD.i.aircraft == _ac);
            bool inCockpit = isPlayer && (CameraStateManager.cameraMode == CameraMode.cockpit);

            // 1. Compute Canopy Glass Damage (0..1) from BOTH native Canopy.GlassDamage & severe cockpit UnitPart hits!
            //    Ignore minor carrier-touchdown / hard-landing scratches above 65 HP so heavy landings NEVER crack glass!
            float gDmg = 0f;
            try { if (_canopy != null) gDmg = Mathf.Max(gDmg, _canopy.GlassDamage); } catch { }
            if (_cockpitPart != null && _cockpitPart.hitPoints < 68f)
            {
                float ckpGlass = Mathf.InverseLerp(68f, 0f, _cockpitPart.hitPoints);
                gDmg = Mathf.Max(gDmg, ckpGlass);
            }
            if (_ac.disabled) gDmg = Mathf.Max(gDmg, 0.86f);
            GlassDamage01 = Mathf.Clamp01(gDmg);

            int targetStage = GlassDamage01 >= 0.82f ? 3 : (GlassDamage01 >= 0.58f ? 2 : (GlassDamage01 >= 0.32f ? 1 : 0));
            if (targetStage > _currentGlassStage)
            {
                _currentGlassStage = targetStage;
                _glassImpactTimer = 0.28f;
                ApplyGlassStage(targetStage);
                if (targetStage == 3 && !_shatterBurstFired)
                {
                    _shatterBurstFired = true;
                    if (_shardPs != null && inCockpit) _shardPs.Emit(30);
                }
            }
            else if (targetStage < _currentGlassStage && GlassDamage01 < 0.05f)
            {
                // Clean reset on repair / rearm
                _currentGlassStage = 0;
                _shatterBurstFired = false;
                ApplyGlassStage(0);
            }

            // High-speed canopy flutter vibration when cracked (Stage 2-3) or on fresh impact!
            if (_glassRenderer != null && _glassBaseCaptured)
            {
                float vib = 0f;
                if (_glassImpactTimer > 0f) { _glassImpactTimer -= dt; vib += 0.0045f * (_glassImpactTimer / 0.28f); }
                if (_currentGlassStage >= 2 && _ac.speed > 55f)
                    vib += Mathf.Clamp01((_ac.speed - 55f) / 280f) * (_currentGlassStage == 3 ? 0.0022f : 0.0012f);
                if (vib > 1e-5f && inCockpit)
                {
                    float t = Time.unscaledTime * 68f;
                    _glassRenderer.transform.localPosition = _glassBaseLocalPos + new Vector3(
                        Mathf.Sin(t * 1.3f) * vib,
                        Mathf.Cos(t * 1.7f) * vib,
                        0f);
                }
                else if (_glassRenderer.transform.localPosition != _glassBaseLocalPos)
                {
                    _glassRenderer.transform.localPosition = _glassBaseLocalPos;
                }
            }

            // 2. Compute Stall / Spin / Loss-of-Control Severity (0..1)
            float spd = _ac.speed;
            float aoaDeg = 0f;
            float spinRate = 0f;
            if (_ac.rb != null && spd > 22f)
            {
                Vector3 localVel = _ac.transform.InverseTransformDirection(_ac.rb.linearVelocity);
                aoaDeg = Mathf.Atan2(-localVel.y, Mathf.Max(5f, localVel.z)) * Mathf.Rad2Deg;
                Vector3 angVel = _ac.transform.InverseTransformDirection(_ac.rb.angularVelocity);
                spinRate = Mathf.Abs(angVel.y) + Mathf.Abs(angVel.z) * 0.45f;
            }
            CurrentAoADeg = aoaDeg;
            // Require genuine altitude (>18m AGL) so carrier deck flare/touchdown NEVER triggers false stall/spin glitches!
            bool airborne = (_ac.radarAlt > 18f) && spd > 32f;
            float aoaStall = airborne ? Mathf.InverseLerp(24f, 38f, Mathf.Abs(aoaDeg)) : 0f;
            float spinSev  = airborne ? Mathf.InverseLerp(1.50f, 2.90f, spinRate) : 0f;
            IsSpinning = (spinSev > 0.45f);
            StallSeverity = Mathf.Clamp01(Mathf.Max(aoaStall, spinSev));

            // 3. Compute Critical Airframe Damage Severity + Asymmetric Wing-Loss Bias!
            //    Count ONLY major structural/propulsion/avionics losses (ignore minor gear/flap/door scuffs from firm carrier landings!)
            int majorBroken = 0;
            LeftWingLost = false; RightWingLost = false;
            if (_ac.partLookup != null)
            {
                for (int i = 0; i < _ac.partLookup.Count; i++)
                {
                    var up = _ac.partLookup[i];
                    if (up == null || up.gameObject == null) continue;
                    bool dead = up.hitPoints <= 1f || up.IsDetached();
                    if (!dead) continue;
                    string pn = up.gameObject.name;
                    if (pn == "wing1_L" || pn == "wing2_L" || pn == "wingtip_L") LeftWingLost = true;
                    else if (pn == "wing1_R" || pn == "wing2_R" || pn == "wingtip_R") RightWingLost = true;
                    if (pn == "wing1_L" || pn == "wing1_R" || pn == "wing2_L" || pn == "wing2_R"
                        || pn == "engine_L" || pn == "engine_R" || pn == "fuselage_F" || pn == "fuselage_R"
                        || pn == "cockpit" || pn == "tail_L" || pn == "tail_R" || pn == "intake_L" || pn == "intake_R")
                        majorBroken++;
                }
            }
            int engFail = 0;
            if (_turbojets != null)
            {
                for (int i = 0; i < _turbojets.Length; i++)
                    if (_turbojets[i] != null && !_turbojets[i].enabled) engFail++;
            }
            // Only count cockpit avionics damage once cockpit HP drops below 65 (immune to hard carrier arrestments!)
            float ckpDmg = (_cockpitPart != null && _cockpitPart.hitPoints < 65f)
                ? Mathf.InverseLerp(65f, 0f, _cockpitPart.hitPoints) : 0f;
            float rawCrit = Mathf.Clamp01(majorBroken * 0.28f + engFail * 0.24f + ckpDmg * 0.72f + (_ac.disabled ? 0.90f : 0f));
            CritDamage01 = Mathf.Lerp(CritDamage01, rawCrit, Mathf.Clamp01(dt * 6f));

            float rollBias = (LeftWingLost && !RightWingLost) ? -0.55f : ((RightWingLost && !LeftWingLost) ? +0.55f : 0f);
            float pitchBias = (_ac.disabled || majorBroken >= 3) ? 0.35f * Mathf.Sin(Time.unscaledTime * 3.1f) : 0f;
            HydroFailBias = new Vector2(rollBias, pitchBias);
            StickBuffetAmp = Mathf.Clamp01(StallSeverity * 0.85f + CritDamage01 * 0.60f + Mathf.InverseLerp(8.2f, 10.8f, _ac.gForce) * 0.30f);
            ThrottleShudder = (engFail > 0 || CritDamage01 > 0.55f) ? Mathf.Clamp01(engFail * 0.5f + CritDamage01 * 0.45f) : 0f;

            // 4. Cockpit Interior Scorch Tint when cockpit takes heavy direct combat damage
            if (_interiorMats.Count > 0 && Mathf.Abs(ckpDmg - _lastScorchT) > 0.04f)
            {
                _lastScorchT = ckpDmg;
                float dark = Mathf.Lerp(1.0f, 0.55f, Mathf.Clamp01((ckpDmg - 0.15f) / 0.80f));
                for (int i = 0; i < _interiorMats.Count; i++)
                {
                    var (m, bc) = _interiorMats[i];
                    if (m != null) m.SetColor("_BaseColor", new Color(bc.r * dark, bc.g * dark * 0.96f, bc.b * dark * 0.92f, bc.a));
                }
            }

            // 5. Intermittent Electrical Sparks & Subtle Smoke (ONLY in 1st-person cockpit under heavy combat damage!)
            if (inCockpit && CritDamage01 > 0.52f)
            {
                if (Time.unscaledTime >= _nextSparkTime)
                {
                    float interval = Mathf.Lerp(2.8f, 0.48f, Mathf.InverseLerp(0.52f, 1.0f, CritDamage01));
                    _nextSparkTime = Time.unscaledTime + interval * UnityEngine.Random.Range(0.55f, 1.35f);
                    var sp = (UnityEngine.Random.value < 0.5f) ? _sparkPsL : _sparkPsR;
                    if (sp != null) sp.Emit(UnityEngine.Random.Range(6, 14));
                }
                if (_smokePs != null && CritDamage01 > 0.60f)
                {
                    var em = _smokePs.emission;
                    em.rateOverTime = Mathf.Lerp(0f, 7.0f, Mathf.InverseLerp(0.60f, 1.00f, CritDamage01));
                    if (!_smokePs.isPlaying) _smokePs.Play();
                }
                else if (_smokePs != null && _smokePs.isPlaying)
                {
                    _smokePs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
            else if (_smokePs != null && _smokePs.isPlaying)
            {
                _smokePs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            // 6. Voltage-Drop Brownout Flicker + Plan B Synchronized Native PhysicalHUDRoot Fault!
            //    Requires severe combat damage (>0.70) or aircraft disabled — NEVER fires on a firm carrier landing!
            bool brownout = false;
            if (inCockpit && (CritDamage01 > 0.70f || _ac.disabled))
            {
                float t = Time.unscaledTime;
                float wave = Mathf.Sin(t * 29.3f) * Mathf.Sin(t * 11.7f) + Mathf.Sin(t * 47.1f) * 0.5f;
                float thresh = Mathf.Lerp(1.20f, 0.45f, Mathf.InverseLerp(0.70f, 1.00f, CritDamage01));
                brownout = (wave > thresh);
                if (_ac.disabled && majorBroken >= 3 && (t % 2.4f) > 0.55f) brownout = true;
            }
            IsBrownoutOff = brownout;
            SyncNativePhysicalHudFault(inCockpit && brownout);
        }

        private void ApplyGlassStage(int stage)
        {
            if (_glassMat == null) return;
            EnsureNightSafeGlassMat(_glassMat);
            Texture2D tex = stage == 1 ? _texGlassStage1 : (stage == 2 ? _texGlassStage2 : (stage == 3 ? _texGlassStage3 : null));
            if (_glassMat.HasProperty("_BaseMap")) _glassMat.SetTexture("_BaseMap", tex);
            if (_glassMat.HasProperty("_MainTex")) _glassMat.SetTexture("_MainTex", tex);
            if (_glassMat.HasProperty("_BaseColor"))
            {
                // When texture is assigned, texture alpha controls cracks/holes cleanly while preserving crystal-clear sky!
                _glassMat.SetColor("_BaseColor", tex != null
                    ? new Color(0.85f, 0.90f, 0.95f, 1.0f)
                    : new Color(0.03f, 0.04f, 0.05f, 0.028f));
            }
        }

        private void SyncNativePhysicalHudFault(bool hideNow)
        {
            if (!_physHudSearched && hideNow)
            {
                _physHudSearched = true;
                var t = Type.GetType("NuclearOption.PhysicalHUD.PhysicalHUDRoot, Assembly-CSharp");
                if (t != null)
                {
                    _physHudRoot = UnityEngine.Object.FindFirstObjectByType(t, FindObjectsInactive.Include) as Component;
                    _physSetHudActive = t.GetMethod("SetHUDActive",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                }
            }
            if (_physHudRoot == null || _physSetHudActive == null) return;
            if (hideNow && !_physHudMutedByFault)
            {
                _physHudMutedByFault = true;
                try { _physSetHudActive.Invoke(_physHudRoot, new object[] { false }); } catch { }
            }
            else if (!hideNow && _physHudMutedByFault)
            {
                _physHudMutedByFault = false;
                try { _physSetHudActive.Invoke(_physHudRoot, new object[] { true }); } catch { }
            }
        }

        private void OnDestroy()
        {
            if (_physHudMutedByFault) SyncNativePhysicalHudFault(false);
            if (_glassMat != null) Destroy(_glassMat);
        }
    }
}
