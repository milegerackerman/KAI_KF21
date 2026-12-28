using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace KF21Compat035
{
    [BepInPlugin("com.kf21.compat035", "KF-21 Boramae 0.35 Flagship Compat", "2.1.0")]
    [BepInDependency("com.nikkorap.blueprinter", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.aryx.weaponpack1", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.erogeweaponpack.runtime", BepInDependency.DependencyFlags.SoftDependency)]
    public class KF21Compat035Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal const string AircraftKey = "KF21_Boramae";
        internal static readonly BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static bool _prefabPatched;
        private static int _lastWeaponPackEncCount = -1;
        private static int _lastWeaponPackTotalAdded = -1;
        private static Sprite _mapIcon;
        private static Sprite _statusWireframe;
        private static Dictionary<string, Sprite> _statusPartSprites;

        private void Awake()
        {
            Log = Logger;
            try
            {
                var harmony = new Harmony("com.kf21.compat035");
                harmony.PatchAll(typeof(Patches));
                PatchBlueprinterVersionCheck(harmony);
                StartCoroutine(DelayedEnsurePatch());
                StartCoroutine(DelayedWeaponPackSync());
                Log.LogInfo("KF-21 Boramae 0.35 Flagship runtime plugin v2.1.0 initialized.");
            }
            catch (Exception ex)
            {
                Log.LogError("KF21Compat035Plugin.Awake failed: " + ex);
            }
        }

        private IEnumerator DelayedEnsurePatch()
        {
            float[] waits = { 1.5f, 3.0f, 5.0f };
            for (int i = 0; i < waits.Length; i++)
            {
                yield return new WaitForSecondsRealtime(waits[i]);
                if (Encyclopedia.i != null && Encyclopedia.i.aircraft != null && Encyclopedia.i.aircraft.Count > 0)
                {
                    EnsurePatched();
                    if (_prefabPatched) yield break;
                }
            }
        }

        // ErogeWeaponPack registers several weapons asynchronously after Blueprinter finishes loading;
        // poll quietly a few times after boot so late-indexed mounts are bound cleanly without touching anything if absent.
        private IEnumerator DelayedWeaponPackSync()
        {
            float[] waits = { 2.0f, 3.0f, 4.0f, 5.0f, 8.0f };
            for (int i = 0; i < waits.Length; i++)
            {
                yield return new WaitForSecondsRealtime(waits[i]);
                try
                {
                    var enc = Encyclopedia.i;
                    if (enc == null || enc.aircraft == null || enc.weaponMounts == null) continue;
                    AircraftDefinition kfDef = null;
                    foreach (var def in enc.aircraft)
                        if (def != null && def.jsonKey == AircraftKey) { kfDef = def; break; }
                    if (kfDef != null && kfDef.unitPrefab != null)
                        EnsureThirdPartyWeaponPackMounts(enc, kfDef.unitPrefab, logSummary: true);
                }
                catch (Exception ex)
                {
                    Log.LogWarning("[KF21WeaponPacks] Delayed sync skipped: " + ex.Message);
                }
            }
        }

        private static void PatchBlueprinterVersionCheck(Harmony harmony)
        {
            try
            {
                Type brType = AccessTools.TypeByName("Blueprinter.BundleRegistry");
                if (brType == null) return;
                var checkMethod = AccessTools.Method(brType, "CheckOutdatedMods");
                if (checkMethod == null) return;
                harmony.Patch(
                    checkMethod,
                    prefix: new HarmonyMethod(typeof(KF21Compat035Plugin), nameof(OnCheckOutdatedModsPrefix)),
                    postfix: new HarmonyMethod(typeof(KF21Compat035Plugin), nameof(OnCheckOutdatedModsPostfix))
                );
            }
            catch (Exception ex)
            {
                Log.LogWarning("Could not hook Blueprinter.BundleRegistry.CheckOutdatedMods: " + ex.Message);
            }
        }

        private static void OnCheckOutdatedModsPrefix(object __instance)
        {
            try
            {
                if (__instance == null) return;
                string curVer = "0.35";
                Type pt = AccessTools.TypeByName("Blueprinter.Plugin");
                if (pt != null)
                {
                    var inst = pt.GetField("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
                    if (inst != null)
                    {
                        var gv = GetField<string>(inst, "GameVersion");
                        if (!string.IsNullOrEmpty(gv)) curVer = gv;
                    }
                }
                var bundles = GetField<IList>(__instance, "Bundles");
                if (bundles != null)
                {
                    foreach (var b in bundles)
                    {
                        var manifest = b != null ? GetField<object>(b, "Manifest") : null;
                        if (manifest == null) continue;
                        string modName = GetField<string>(manifest, "modName");
                        if (string.Equals(modName, AircraftKey, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(modName, "KF21Mod", StringComparison.OrdinalIgnoreCase))
                        {
                            SetField(manifest, "gameVersion", curVer);
                            Log.LogInfo("Marked " + modName + " compatible with Nuclear Option " + curVer + ".");
                        }
                    }
                }
            }
            catch { }
        }

        private static void OnCheckOutdatedModsPostfix(object __instance)
        {
            try
            {
                var outdated = __instance != null ? GetField<List<string>>(__instance, "OutdatedMods") : null;
                if (outdated != null)
                    outdated.RemoveAll(s => s != null && s.IndexOf("KF21", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch { }
        }

        private static Sprite LoadEmbeddedSprite(string resName, string spriteName)
        {
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
                {
                    if (stream == null) return null;
                    byte[] data = new byte[stream.Length];
                    int off = 0;
                    while (off < data.Length)
                    {
                        int n = stream.Read(data, off, data.Length - off);
                        if (n <= 0) break;
                        off += n;
                    }
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    tex.name = spriteName + "_Tex";
                    tex.hideFlags = HideFlags.HideAndDontSave;
                    if (!ImageConversion.LoadImage(tex, data, false)) return null;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Bilinear;
                    var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    sp.name = spriteName;
                    sp.hideFlags = HideFlags.HideAndDontSave;
                    return sp;
                }
            }
            catch { return null; }
        }

        internal static Sprite GetMapIcon()
        {
            if (_mapIcon == null) _mapIcon = LoadEmbeddedSprite("KF21_MapIcon.png", "KF21_MapIcon");
            return _mapIcon;
        }

        internal static Sprite GetStatusWireframe()
        {
            if (_statusWireframe == null) _statusWireframe = LoadEmbeddedSprite("KF21_StatusWireframe.png", "KF21_StatusWireframe");
            return _statusWireframe;
        }

        private static readonly string[] StatusPartIdNames = {
            "",           // 0 = empty
            "nose",       // 1
            "cockpit",    // 2
            "fuselage_F", // 3
            "fuselage_R", // 4
            "tail",       // 5
            "nozzle_R",   // 6
            "nozzle_L",   // 7
            "engine_R",   // 8
            "engine_L",   // 9
            "gearbay_R",  // 10
            "gearbay_L",  // 11
            "wingRoot_R", // 12
            "wingRoot_L", // 13
            "wing1_FR",   // 14
            "wing1_FL",   // 15
            "wing1_R",    // 16
            "wing1_L",    // 17
            "wing2_FR",   // 18
            "wing2_FL",   // 19
            "wing2_R",    // 20
            "wing2_L",    // 21
            "wingtip_R",  // 22
            "wingtip_L",  // 23
            "flap_R",     // 24
            "flap_L",     // 25
            "aileron_R",  // 26
            "aileron_L",  // 27
            "elevator_R", // 28
            "elevator_L", // 29
            "tail_R",     // 30
            "tail_L",     // 31
        };

        internal static Dictionary<string, Sprite> GetStatusPartSprites()
        {
            if (_statusPartSprites != null) return _statusPartSprites;
            _statusPartSprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var asm = typeof(KF21Compat035Plugin).Assembly;
                using (var stream = asm.GetManifestResourceStream("KF21_StatusPartMap.png"))
                {
                    if (stream == null) return _statusPartSprites;
                    byte[] data = new byte[stream.Length];
                    int off = 0;
                    while (off < data.Length) { int n = stream.Read(data, off, data.Length - off); if (n <= 0) break; off += n; }
                    var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(src, data, false)) { UnityEngine.Object.Destroy(src); return _statusPartSprites; }
                    int w = src.width, h = src.height;
                    var srcPx = src.GetPixels32();
                    UnityEngine.Object.Destroy(src);

                    var partBufs = new Color32[StatusPartIdNames.Length][];
                    for (int pid = 1; pid < StatusPartIdNames.Length; pid++)
                        partBufs[pid] = new Color32[w * h];

                    for (int i = 0; i < srcPx.Length; i++)
                    {
                        byte pid = srcPx[i].r;
                        if (pid >= 1 && pid < StatusPartIdNames.Length && srcPx[i].a > 127)
                            partBufs[pid][i] = new Color32(255, 255, 255, 255);
                    }

                    for (int pid = 1; pid < StatusPartIdNames.Length; pid++)
                    {
                        var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
                        {
                            name = "KF21_Status_" + StatusPartIdNames[pid],
                            wrapMode = TextureWrapMode.Clamp,
                            filterMode = FilterMode.Bilinear,
                            hideFlags = HideFlags.HideAndDontSave
                        };
                        t.SetPixels32(partBufs[pid]);
                        t.Apply(false, true);
                        var sp = Sprite.Create(t, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
                        sp.name = t.name;
                        sp.hideFlags = HideFlags.HideAndDontSave;
                        _statusPartSprites[StatusPartIdNames[pid]] = sp;
                    }
                    Log?.LogInfo($"[KF21Status] Decoded {_statusPartSprites.Count} exact 1:1 KF-21 StatusDisplay part sprites ({w}x{h})!");
                }
            }
            catch (Exception ex) { Log?.LogWarning("[KF21Status] Part map decode error: " + ex.Message); }
            return _statusPartSprites;
        }

        internal static void EnsurePatched(Aircraft liveInstance = null)
        {
            try
            {
                var enc = Encyclopedia.i;
                if (enc == null || enc.aircraft == null) return;

                AircraftDefinition kfDef = null;
                AircraftDefinition krDef = null;
                foreach (var def in enc.aircraft)
                {
                    if (def == null) continue;
                    if (def.jsonKey == AircraftKey) kfDef = def;
                    else if (def.jsonKey == "Multirole1") krDef = def;
                }
                if (kfDef == null || krDef == null) return;

                var icon = GetMapIcon();
                if (icon != null && kfDef.mapIcon != icon) kfDef.mapIcon = icon;
                kfDef.radarSize = 0.10f;

                if (!_prefabPatched && kfDef.unitPrefab != null && krDef.unitPrefab != null)
                {
                    PatchAircraftObject(kfDef.unitPrefab, krDef.unitPrefab, isPrefab: true);
                    PatchParameters(kfDef.aircraftParameters, krDef.aircraftParameters, kfDef.unitPrefab);
                    SyncCarrierHangarsToDonor(enc, kfDef, krDef);
                    _prefabPatched = true;
                    Log.LogInfo("Successfully patched KF21_Boramae Flagship prefab (6x 4K liveries, Belly x4, 1400L DropTank, F414 Iris, 9G Aero) for Nuclear Option 0.35!");
                }

                // Always keep optional 3rd-party weapon packs (AryxWeaponsPack + ErogeWeaponPack) & isolated belly mounts synced onto KF-21 prefab
                if (kfDef.unitPrefab != null)
                {
                    EnsureIsolatedBellyMounts(kfDef.unitPrefab.GetComponentInChildren<WeaponManager>(true), logOnce: false);
                    EnsureThirdPartyWeaponPackMounts(enc, kfDef.unitPrefab, logSummary: true);
                }

                if (liveInstance != null && liveInstance.definition == kfDef && krDef.unitPrefab != null)
                {
                    bool needsPatch = GetField<AudioSource>(liveInstance, "distantAudio") == null;
                    if (needsPatch)
                        PatchAircraftObject(liveInstance.gameObject, krDef.unitPrefab, isPrefab: false);
                    EnsureIsolatedBellyMounts(liveInstance.weaponManager ?? liveInstance.GetComponentInChildren<WeaponManager>(true), logOnce: false);
                    EnsureThirdPartyWeaponPackMounts(enc, liveInstance.gameObject, logSummary: false);
                }
            }
            catch (Exception ex)
            {
                Log.LogError("EnsurePatched error: " + ex);
            }
        }

        private static void SyncCarrierHangarsToDonor(Encyclopedia enc, AircraftDefinition kfDef, AircraftDefinition krDef)
        {
            if (enc == null || enc.ships == null || kfDef == null || krDef == null) return;
            int added = 0, removed = 0;
            foreach (var ship in enc.ships)
            {
                if (ship == null || ship.unitPrefab == null) continue;
                var hangars = ship.unitPrefab.GetComponentsInChildren<Hangar>(true);
                if (hangars == null || hangars.Length == 0) continue;
                foreach (var h in hangars)
                {
                    if (h == null) continue;
                    var arr = GetField<AircraftDefinition[]>(h, "availableAircraft");
                    if (arr == null) continue;
                    var list = new List<AircraftDefinition>(arr);
                    bool allowsKr = list.Contains(krDef);
                    bool hasKf = list.Contains(kfDef);
                    if (allowsKr && !hasKf)
                    {
                        list.Add(kfDef);
                        SetField(h, "availableAircraft", list.ToArray());
                        added++;
                        Log.LogInfo($"[KF21Hangar] Added KF21_Boramae to {ship.jsonKey}/{h.gameObject.name} (matches KR-67).");
                    }
                    else if (!allowsKr && hasKf)
                    {
                        list.RemoveAll(d => d == kfDef);
                        SetField(h, "availableAircraft", list.ToArray());
                        removed++;
                        Log.LogInfo($"[KF21Hangar] Removed KF21_Boramae from helipad {ship.jsonKey}/{h.gameObject.name}!");
                    }
                }
            }
            if (added > 0 || removed > 0)
                Log.LogInfo($"[KF21Hangar] Carrier hangar sync complete: +{added} fighter bays, -{removed} helipads.");
        }

        private static void PatchAircraftObject(GameObject kfRoot, GameObject krRoot, bool isPrefab)
        {
            var kfAc = kfRoot.GetComponent<Aircraft>();
            var krAc = krRoot.GetComponent<Aircraft>();
            if (kfAc == null || krAc == null) return;

            // 1. Copy 0.35 scalar & AudioClip fields on Aircraft
            foreach (var f in new[] { "useDirectionalAudio", "turbineAirBasePitch", "turbineAirPitchRange",
                "flightSoundVolume", "gearTransitionDuration", "turbineAirInteriorSound", "turbineAirExteriorSound" })
                CopyField(kfAc, krAc, f);

            // 1b. Enforce Hanwha AESA Radar specs (70-deg cone, 90 km detection range!)
            foreach (var rad in kfRoot.GetComponentsInChildren<Radar>(true))
            {
                if (rad == null) continue;
                SetField(rad, "radarCone", 70.0f);
                rad.RadarParameters.maxRange = 90000.0f;
            }

            // 1c. Verify Mat_KF21_Exterior runs genuine live Nuclear Option Shader Graphs/AircraftSkin!
            //     (Guarantees 0% pink-shader risk & 100% native _HitPoints 100->0 progressive skin damage!)
            try
            {
                Shader liveSkinShader = null;
                foreach (var mr in krRoot.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null) continue;
                    foreach (var m in mr.sharedMaterials)
                    {
                        if (m != null && m.shader != null && m.shader.name.IndexOf("AircraftSkin", StringComparison.OrdinalIgnoreCase) >= 0)
                        { liveSkinShader = m.shader; break; }
                    }
                    if (liveSkinShader != null) break;
                }
                if (liveSkinShader != null)
                {
                    var visitedMats = new HashSet<Material>();
                    foreach (var mr in kfRoot.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (mr == null) continue;
                        foreach (var m in mr.sharedMaterials)
                        {
                            if (m == null || !visitedMats.Add(m)) continue;
                            if (m.name.StartsWith("Mat_KF21_Exterior", StringComparison.OrdinalIgnoreCase) && !m.name.Contains("Damaged"))
                            {
                                if (m.shader == null || m.shader.name.IndexOf("AircraftSkin", StringComparison.OrdinalIgnoreCase) < 0)
                                    m.shader = liveSkinShader;
                                if (m.HasProperty("_HitPoints")) m.SetFloat("_HitPoints", 100f);
                                // Preserve real 2K KF21_Body_AO_DCS.png (never overwrite with white!)
                                if (m.HasProperty("_AO") && m.GetTexture("_AO") == null) m.SetTexture("_AO", Texture2D.whiteTexture);
                                // CRITICAL FIX: Repair inverted _BasecolorDmg alpha mask (0.14 intact -> 0.95 solid,
                                // 1.00 bullet holes -> 0.17..0.28 vanilla KR-67 perforation alpha!) so 12.7mm hits
                                // NEVER alpha-clip 97% of the airframe skin into thin air!
                                if (m.HasProperty("_BasecolorDmg"))
                                {
                                    var dmgT = m.GetTexture("_BasecolorDmg") as Texture2D;
                                    if (dmgT != null)
                                        m.SetTexture("_BasecolorDmg", RepairDmgTextureAlpha(dmgT));
                                }
                            }
                            else if (mr.gameObject.name == "KF21_DamageMatHolder" && m.HasProperty("_BaseMap"))
                            {
                                var dmgT = m.GetTexture("_BaseMap") as Texture2D;
                                if (dmgT != null)
                                    m.SetTexture("_BaseMap", RepairDmgTextureAlpha(dmgT));
                            }
                            else if (m.name.IndexOf("CanopyGlass", StringComparison.OrdinalIgnoreCase) >= 0
                                  || m.name.IndexOf("HUD_Glass", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                // CRITICAL NIGHT-GLARE FIX: URP/Unlit outputs constant HDR white (1,1,1)*alpha
                                // regardless of sun darkness, which Nuclear Option's +8 EV night auto-exposure
                                // amplifies into a blinding opaque white wall! Convert to URP/Lit Transparent
                                // with zero emission & zero point-light specular so night visibility is 100% crystal clear!
                                var urpLit = Shader.Find("Universal Render Pipeline/Lit");
                                if (urpLit != null)
                                {
                                    bool isHud = m.name.IndexOf("HUD_Glass", StringComparison.OrdinalIgnoreCase) >= 0;
                                    m.shader = urpLit;
                                    m.SetOverrideTag("RenderType", "Transparent");
                                    m.SetFloat("_Surface", 1f);
                                    m.SetFloat("_Blend", 0f);
                                    m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                                    m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                                    m.SetFloat("_ZWrite", 0f);
                                    m.SetFloat("_Cull", 0f);
                                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                                    m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                                    m.DisableKeyword("_EMISSION");
                                    m.SetColor("_EmissionColor", Color.black);
                                    m.SetColor("_BaseColor", isHud
                                        ? new Color(0.05f, 0.14f, 0.09f, 0.045f)
                                        : new Color(0.03f, 0.04f, 0.05f, 0.028f));
                                    // Zero metallic, zero smoothness, zero specular & zero env-cubemap reflection
                                    // -> eliminates ALL fake circular light/sky orbs on curved canopy glass at night!
                                    m.SetFloat("_Metallic", 0.0f);
                                    m.SetFloat("_Smoothness", 0.0f);
                                    m.SetFloat("_SpecularHighlights", 0f);
                                    m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                                    m.SetFloat("_EnvironmentReflections", 0f);
                                    m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                                    m.renderQueue = 3000;
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            // 2. Clone & FULLY SYNC ALL 0.35 Aircraft AudioSources from live KR-67 donor!
            //    Preserve src.playOnAwake (KR-67 engine sources rely on playOnAwake=true + volume=0 modulated per frame!)
            //    and replace unresolved/placeholder clips, mixer groups, and CustomRolloff curves safely.
            CopyField(kfAc, krAc, "scrapeSound");
            float baseFlightVol = GetField<float>(krAc, "flightSoundVolume");
            float kfFlightVol = Mathf.Clamp((baseFlightVol > 0.01f ? baseFlightVol : 0.85f) * 1.40f, 0.95f, 1.55f);
            SetField(kfAc, "flightSoundVolume", kfFlightVol);
            int syncedAcSources = 0;
            foreach (var af in new[] { "distantAudio", "turbineAirAudio", "intakeAirAudio",
                "intakeAirDistantAudio", "exhaustAirMaxAudio", "exhaustAirMinAudio", "exhaustAirDistantAudio", "scrapeSource" })
            {
                var src = GetField<AudioSource>(krAc, af);
                var dst = GetField<AudioSource>(kfAc, af);
                if (dst == null && src != null)
                {
                    dst = CloneAudioSource(kfRoot, krRoot, src, "KF21_" + af);
                    SetField(kfAc, af, dst);
                    syncedAcSources++;
                }
                else if (dst != null && src != null)
                {
                    SyncAudioSource(dst, src);
                    syncedAcSources++;
                }
            }

            // 2b. Unconditionally copy Canopy ejectSound from live KR-67 donor (overrides silent placeholder!)
            var kfCan = kfRoot.GetComponentInChildren<Canopy>(true);
            var krCan = krRoot.GetComponentInChildren<Canopy>(true);
            if (kfCan != null && krCan != null)
                CopyField(kfCan, krCan, "ejectSound");

            // 3. Patch Twin GE F414 Turbojets (sync unresolved compass_turbine clip, mixer & rolloff while keeping playOnAwake!)
            var kfTjs = kfRoot.GetComponentsInChildren<Turbojet>(true);
            var krTjs = krRoot.GetComponentsInChildren<Turbojet>(true);
            string diagSpoolClip = "none";
            bool diagSpoolAwake = false;
            if (kfTjs.Length > 0 && krTjs.Length > 0)
            {
                var srcTj = krTjs[0];
                foreach (var tj in kfTjs)
                {
                    // Exact real twin GE F414-GE-400K thrust: 64 kN dry + 35 kN AB = 99 kN per engine (198 kN total!)
                    // Real KF-21 Block 1 top speed is Mach 1.81 (~540 m/s @ 10km, ~605 m/s ceiling)
                    SetField(tj, "maxThrust", 64000f);
                    SetField(tj, "maxSpeed", 605f);
                    foreach (var f in new[] { "interiorSpoolSound", "exteriorSpoolSound",
                        "turbineAudioBasePitch", "turbineAudioPitchRange", "failureMessageAudio" })
                        CopyField(tj, srcTj, f);
                    float srcVol = GetField<float>(srcTj, "turbineAudioVolume");
                    SetField(tj, "turbineAudioVolume", Mathf.Clamp((srcVol > 0.01f ? srcVol : 0.70f) * 1.60f, 1.00f, 1.65f));
                    foreach (var af in new[] { "turbineSpoolAudio", "turbineIntakeAudio" })
                    {
                        var sr = GetField<AudioSource>(srcTj, af);
                        var dst = GetField<AudioSource>(tj, af);
                        if (dst == null && sr != null)
                        {
                            dst = CloneAudioSource(tj.gameObject, krRoot, sr, "KF21_" + af);
                            SetField(tj, af, dst);
                        }
                        else if (dst != null && sr != null)
                        {
                            SyncAudioSource(dst, sr);
                        }
                        if (dst != null && af == "turbineSpoolAudio")
                        {
                            diagSpoolClip = dst.clip != null ? dst.clip.name : "NULL";
                            diagSpoolAwake = dst.playOnAwake;
                        }
                    }
                }
            }

            // 4. Patch Twin JetNozzles, Sync Afterburner AudioSources & Clips, Preserve Concentric Round FS-12 Afterburners!
            var kfNozzles = kfRoot.GetComponentsInChildren<JetNozzle>(true);
            var krNozzles = krRoot.GetComponentsInChildren<JetNozzle>(true);
            SetField(kfAc, "nozzles", kfNozzles);
            Quaternion aftParticleRot = kfRoot.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
            string diagAbClip = "none";
            bool diagAbAwake = false;
            if (kfNozzles.Length > 0 && krNozzles.Length > 0)
            {
                var srcNoz = krNozzles[0];
                foreach (var noz in kfNozzles)
                {
                    float srcThVol = GetField<float>(srcNoz, "thrustAudioVolume");
                    SetField(noz, "thrustAudioVolume", Mathf.Clamp((srcThVol > 0.01f ? srcThVol : 0.75f) * 1.50f, 1.00f, 1.60f));

                    Renderer flameR = null;
                    Renderer glowR = null;
                    var kfAb = GetField<Array>(noz, "afterburners");
                    var krAb = GetField<Array>(srcNoz, "afterburners");
                    if (kfAb != null && krAb != null && kfAb.Length > 0 && krAb.Length > 0)
                    {
                        var a0 = kfAb.GetValue(0);
                        var s0 = krAb.GetValue(0);
                        flameR = GetField<Renderer>(a0, "flameRenderer");
                        glowR  = GetField<Renderer>(a0, "nozzleGlowRenderer");

                        var jSrc = GetField<AudioSource>(a0, "source");
                        var fSrc = GetField<AudioSource>(s0, "source");
                        if (jSrc == null && fSrc != null)
                        {
                            jSrc = CloneAudioSource(noz.gameObject, krRoot, fSrc, "KF21_ABNear");
                            SetField(a0, "source", jSrc);
                        }
                        else if (jSrc != null && fSrc != null)
                        {
                            SyncAudioSource(jSrc, fSrc);
                        }
                        if (jSrc != null)
                        {
                            diagAbClip = jSrc.clip != null ? jSrc.clip.name : "NULL";
                            diagAbAwake = jSrc.playOnAwake;
                        }

                        var jDist = GetField<AudioSource>(a0, "distantSource");
                        var fDist = GetField<AudioSource>(s0, "distantSource");
                        if (jDist == null && fDist != null)
                        {
                            jDist = CloneAudioSource(noz.gameObject, krRoot, fDist, "KF21_ABDist");
                            SetField(a0, "distantSource", jDist);
                        }
                        else if (jDist != null && fDist != null)
                        {
                            SyncAudioSource(jDist, fDist);
                        }
                        else if (jDist == null && jSrc != null)
                        {
                            SetField(a0, "distantSource", jSrc);
                        }

                        CopyField(a0, s0, "interiorSound");
                        CopyField(a0, s0, "exteriorSound");
                        float srcAbVol = GetField<float>(s0, "afterburnerVolume");
                        SetField(a0, "afterburnerVolume", Mathf.Clamp((srcAbVol > 0.01f ? srcAbVol : 0.85f) * 1.25f, 0.95f, 1.40f));
                        // Exact GE F414-GE-400K AB thrust: +35 kN additive per engine (64 + 35 = 99 kN x 2 = 198 kN total!)
                        SetField(a0, "thrust", 35000f);
                        SetField(a0, "fuelConsumption", 3.4f);
                        kfAb.SetValue(a0, 0);
                    }

                    bool isLeft = noz.gameObject.name.EndsWith("_L", StringComparison.OrdinalIgnoreCase)
                               || kfRoot.transform.InverseTransformPoint(noz.transform.position).x < 0f;

                    // CRITICAL AERODYNAMIC FIX: Decouple physical JetNozzle.thrustTransform from visual flameRenderer!
                    // Donor KR-67 hosted flameRenderer on thrustTransform_L/R at balanced thrust axis Y = +0.176m.
                    // Moving flameRenderer down to Y = -0.160m for KF-21 visual nozzles inadvertently created a
                    // 0.336m x 198 kN = 66,500 N*m permanent nose-up pitch torque that flipped KF-21 into a
                    // supersonic flat spin during loops above 10,000m (where airDensity drops ~70%)!
                    string physThrustName = isLeft ? "KF21_PhysThrust_L" : "KF21_PhysThrust_R";
                    Transform physThrust = noz.transform.Find(physThrustName);
                    if (physThrust == null)
                    {
                        var ptGo = new GameObject(physThrustName);
                        ptGo.layer = 14;
                        physThrust = ptGo.transform;
                        physThrust.SetParent(noz.transform, false);
                    }
                    physThrust.position = kfRoot.transform.TransformPoint(new Vector3(isLeft ? -0.584f : +0.584f, +0.176f, -5.60f));
                    physThrust.rotation = kfRoot.transform.rotation;
                    physThrust.localScale = Vector3.one;
                    SetField(noz, "thrustTransform", physThrust);

                    Vector3 abPos = new Vector3(isLeft ? -0.584f : +0.584f, -0.160f, -5.32f);
                    string anchorName = isLeft ? "KF21_AfterburnerAnchor_L" : "KF21_AfterburnerAnchor_R";
                    Transform abAnchor = noz.transform.Find(anchorName);
                    if (abAnchor == null)
                    {
                        var go = new GameObject(anchorName);
                        go.layer = 14;
                        abAnchor = go.transform;
                        abAnchor.SetParent(noz.transform, false);
                    }
                    abAnchor.position = kfRoot.transform.TransformPoint(abPos);
                    abAnchor.rotation = kfRoot.transform.rotation;
                    abAnchor.localScale = new Vector3(0.74f, 0.74f, 0.95f);

                    if (flameR != null)
                    {
                        if (flameR.transform.parent != abAnchor)
                            flameR.transform.SetParent(abAnchor, false);
                        flameR.transform.position = kfRoot.transform.TransformPoint(new Vector3(abPos.x, abPos.y, -5.50f));
                        // Auto-measure exact forward-most mesh corner of FS-12 afterburner_flame in kfRoot space
                        // and bury its bright cylindrical base 36cm INSIDE the -5.58 nozzle exit lip (Z = -5.22)!
                        var fmf = flameR.GetComponent<MeshFilter>();
                        if (fmf != null && fmf.sharedMesh != null)
                        {
                            Bounds mb = fmf.sharedMesh.bounds;
                            float maxZ = float.MinValue;
                            Vector3 c = mb.center, e = mb.extents;
                            for (int sx = -1; sx <= 1; sx += 2)
                                for (int sy = -1; sy <= 1; sy += 2)
                                    for (int sz = -1; sz <= 1; sz += 2)
                                    {
                                        Vector3 wPt = flameR.transform.TransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                                        float lz = kfRoot.transform.InverseTransformPoint(wPt).z;
                                        if (lz > maxZ) maxZ = lz;
                                    }
                            float desiredFrontZ = -5.22f; // 36cm inside -5.58 nozzle lip -> ONLY Mach plume exits nozzle!
                            float shiftFwd = desiredFrontZ - maxZ;
                            flameR.transform.position += kfRoot.transform.forward * shiftFwd;
                            if (isPrefab)
                                Log.LogInfo($"[KF21AB] Aligned {flameR.name} front Z: {maxZ:F2} -> {desiredFrontZ:F2} (shift={shiftFwd:+0.00;-0.00}m, buried inside -5.58 nozzle lip).");
                        }
                    }
                    if (glowR != null)
                    {
                        if (glowR.transform.parent != abAnchor)
                            glowR.transform.SetParent(abAnchor, false);
                        // Scale narrower & shorter so bright combustion barrel is 100% BURIED INSIDE the titanium nozzle petals!
                        glowR.transform.localScale = new Vector3(0.82f, 0.82f, 0.72f);
                        glowR.transform.position = kfRoot.transform.TransformPoint(new Vector3(abPos.x, abPos.y, -5.15f));
                        var gmf = glowR.GetComponent<MeshFilter>();
                        if (gmf != null && gmf.sharedMesh != null)
                        {
                            Bounds gb = gmf.sharedMesh.bounds;
                            float minZ = float.MaxValue;
                            Vector3 c = gb.center, e = gb.extents;
                            for (int sx = -1; sx <= 1; sx += 2)
                                for (int sy = -1; sy <= 1; sy += 2)
                                    for (int sz = -1; sz <= 1; sz += 2)
                                    {
                                        Vector3 wPt = glowR.transform.TransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                                        float lz = kfRoot.transform.InverseTransformPoint(wPt).z;
                                        if (lz < minZ) minZ = lz;
                                    }
                            // Lock AFT-MOST edge of nozzleGlow strictly INSIDE the -5.58 nozzle exit lip (Z = -5.50)!
                            float desiredAftZ = -5.50f;
                            float shiftGlow = desiredAftZ - minZ;
                            glowR.transform.position += kfRoot.transform.forward * shiftGlow;
                            if (isPrefab)
                                Log.LogInfo($"[KF21AB] Buried {glowR.name} aft edge Z: {minZ:F2} -> {desiredAftZ:F2} (100% inside -5.58 nozzle!).");
                        }
                    }

                    // CRITICAL: heat_haze ParticleSystem emits along local +Z -> MUST be rotated 180 deg Y to flow AFT (-Z)!
                    foreach (var ch in noz.GetComponentsInChildren<Transform>(true))
                    {
                        if (ch == null || ch == noz.transform || ch == abAnchor) continue;
                        if (ch.name.IndexOf("heat_haze", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            ch.position = kfRoot.transform.TransformPoint(new Vector3(abPos.x, abPos.y, -5.58f));
                            ch.rotation = aftParticleRot;
                        }
                    }
                }
            }

            if (isPrefab)
            {
                var turbAir = GetField<AudioSource>(kfAc, "turbineAirAudio");
                string airClip = turbAir != null && turbAir.clip != null ? turbAir.clip.name : "NULL";
                bool airAwake = turbAir != null && turbAir.playOnAwake;
                Log.LogInfo($"[KF21Audio] Synced {syncedAcSources} Aircraft sources (flightVol={kfFlightVol:F2}, air={airClip}/awake={airAwake}), spool={diagSpoolClip}/awake={diagSpoolAwake}, AB={diagAbClip}/awake={diagAbAwake}.");
            }

            // 5. KF-21 Block 1 Supersonic Aerodynamics, Structural Reinforcement & 9G FBW (prefab-only so never compounds!)
            if (isPrefab)
            {
                int tunedParts = 0, reinforcedJoints = 0;
                foreach (var ap in kfRoot.GetComponentsInChildren<AeroPart>(true))
                {
                    if (ap == null) continue;
                    string apName = ap.gameObject.name;
                    float oldDrag = GetField<float>(ap, "dragArea");
                    if (oldDrag > 0.0001f)
                    {
                        // Calibrated for authentic twin 99 kN (198 kN) F414 Mach 1.81 dash + healthy high-alt spin damping!
                        SetField(ap, "dragArea", oldDrag * 0.72f);
                        tunedParts++;
                    }
                    float oldWing = GetField<float>(ap, "wingArea");
                    if (oldWing > 0.1f)
                    {
                        // Boost canted twin vertical tails (tail_L/R) for rock-solid supersonic directional stability,
                        // keep strong elevator authority in thin 10km air, and scale main wings to 11.8t mass!
                        if (apName == "tail_L" || apName == "tail_R")
                            SetField(ap, "wingArea", oldWing * 1.18f);
                        else if (apName == "elevator_L" || apName == "elevator_R")
                            SetField(ap, "wingArea", oldWing * 0.90f);
                        else
                            SetField(ap, "wingArea", oldWing * 0.84f);
                    }
                    float oldStream = GetField<float>(ap, "streamlining");
                    if (oldStream > 0.01f && oldStream < 0.95f)
                        SetField(ap, "streamlining", Mathf.Clamp(oldStream * 1.06f, 0.1f, 0.95f));

                    // Dual-regime structural strength:
                    //   - INTACT (100 HP): strong enough for 6+ tons of heavy wing ordnance (BrahMos/KH-38/GBU-31)
                    //     under 10G maneuvers & carrier launches (2.8x / >=2.6 MN PhysX on wing/carry-through joints)!
                    //   - COMBAT DAMAGED (<92 HP): OnUnitPartApplyDamage immediately clamps live joints to authentic
                    //     vanilla combat breakup strength (480 kN * hpFrac^2), so missiles still shatter wings cleanly!
                    bool isHeavyCarryPart = (apName == "wing1_L" || apName == "wing1_R"
                        || apName == "wing2_L" || apName == "wing2_R"
                        || apName == "wingtip_L" || apName == "wingtip_R"
                        || apName == "gearbay_L" || apName == "gearbay_R"
                        || apName == "wingRoot_L" || apName == "wingRoot_R"
                        || apName == "fuselage_F" || apName == "fuselage_R"
                        || apName == "engine_L" || apName == "engine_R");
                    float jMult = isHeavyCarryPart ? 3.2f : 1.8f;
                    float jFloor = isHeavyCarryPart ? 260000f : 80000f;
                    var joints = GetField<PartJoint[]>(ap, "joints");
                    if (joints != null)
                    {
                        for (int ji = 0; ji < joints.Length; ji++)
                        {
                            object pj = joints[ji];
                            if (pj == null) continue;
                            float bf = GetField<float>(pj, "breakForce");
                            float bt = GetField<float>(pj, "breakTorque");
                            if (bf > 10f) SetField(pj, "breakForce", Mathf.Max(bf * jMult, jFloor));
                            if (bt > 10f) SetField(pj, "breakTorque", Mathf.Max(bt * jMult, jFloor));
                            int si = GetField<int>(pj, "solverIterations");
                            if (si > 0 && si < 16) SetField(pj, "solverIterations", 16);
                            joints[ji] = (PartJoint)pj;
                            reinforcedJoints++;
                        }
                    }
                }
                Log.LogInfo($"[KF21Aero] Tuned {tunedParts} AeroParts & dual-regime {reinforcedJoints} PartJoints (wing >=2.6MN intact / vanilla combat breakup on hit, solverIter=16).");
            }
            else
            {
                // Live-instance safety: also upgrade any already-instantiated UnityEngine.Joints if spawned before prefab patch
                foreach (var ap in kfRoot.GetComponentsInChildren<AeroPart>(true))
                {
                    if (ap == null) continue;
                    var joints = GetField<PartJoint[]>(ap, "joints");
                    if (joints == null) continue;
                    for (int ji = 0; ji < joints.Length; ji++)
                    {
                        object pj = joints[ji];
                        if (pj == null) continue;
                        var uj = GetField<Joint>(pj, "joint");
                        if (uj != null)
                        {
                            float bf = GetField<float>(pj, "breakForce");
                            float bt = GetField<float>(pj, "breakTorque");
                            if (bf > 10f && uj.breakForce < bf * 9.5f) uj.breakForce = bf * 10f;
                            if (bt > 10f && uj.breakTorque < bt * 9.5f) uj.breakTorque = bt * 10f;
                        }
                    }
                    if (ap.rb != null)
                    {
                        if (ap.rb.solverIterations < 16) ap.rb.solverIterations = 16;
                        if (ap.rb.solverVelocityIterations < 4) ap.rb.solverVelocityIterations = 4;
                    }
                }
            }

            foreach (var cf in kfRoot.GetComponentsInChildren<ControlsFilter>(true))
            {
                var fbw = GetField<object>(cf, "flyByWire");
                if (fbw != null)
                {
                    // Tuned for non-TVC supersonic fighter (matching FS-12 directional/roll damping!):
                    // - inputSmoothing MUST be Vector3.zero (vanilla FlyByWire.Filter has an IL bug when non-zero
                    //   that overwrites roll with yaw and adds 50ms pitch phase lag!)
                    // - Strong yawTightness (3.8), yawWeathervaning (0.35), rollTightness (0.65), and capped
                    //   maxRollAngularVel (5.5 rad/s = 315 deg/s vs KR-67's TVC 10 rad/s = 573 deg/s) prevent
                    //   supersonic roll-pitch-yaw inertial coupling & flat spins above 10,000m!
                    SetField(fbw, "lockFactor", 1.0f);
                    SetField(fbw, "iFactor", 0.0f);
                    SetField(fbw, "pFactorFast", 6.5f);
                    SetField(fbw, "dFactorFast", 1.45f);
                    SetField(fbw, "gLimitPositive", 10.0f);
                    SetField(fbw, "alphaLimiter", 25.0f);
                    SetField(fbw, "alphaLimiterStrength", 0.12f);
                    SetField(fbw, "yawTightness", 2.6f);
                    SetField(fbw, "yawWeathervaning", 0.0f);
                    SetField(fbw, "rollTightness", 0.65f);
                    SetField(fbw, "maxRollAngularVel", 5.4f);
                    SetField(fbw, "maxRollSpeed", 300.0f);
                    SetField(fbw, "inputSmoothing", Vector3.zero);
                    SetField(cf, "flyByWire", fbw);
                }
            }

            // 6. Disable donor KR-67 CockpitWarningLights & PylonIndicator cleanly (eliminates 1.0 NRE/frame error flood!)
            foreach (var cwl in kfRoot.GetComponentsInChildren<CockpitWarningLights>(true))
                if (cwl != null) cwl.enabled = false;
            foreach (var pi in kfRoot.GetComponentsInChildren<PylonIndicator>(true))
                if (pi != null) pi.enabled = false;

            var kfCk = kfRoot.GetComponentInChildren<Cockpit>(true);
            var krCk = krRoot.GetComponentInChildren<Cockpit>(true);
            if (kfCk != null && krCk != null)
                CopyField(kfCk, krCk, "tacScreenUIPrefab");

            // Repair & verify ALL 6 KF-21 hardpointSets (CRITICAL: Hardpoint.part must be non-null UnitPart/AeroPart, arrays non-null!)
            var wm = kfRoot.GetComponentInChildren<WeaponManager>(true);
            var fallbackPart = kfRoot.GetComponentInChildren<UnitPart>(true);
            if (wm != null && wm.hardpointSets != null)
            {
                int hpIdx = 0;
                int fixedParts = 0;
                foreach (var hs in wm.hardpointSets)
                {
                    if (hs == null || hs.hardpoints == null) continue;
                    hs.SymmetryWithPrev = false;
                    hs.SymmetryName = string.Empty;
                    if (hs.precludingHardpointSets != null && hs.precludingHardpointSets.Count > 0)
                        hs.precludingHardpointSets.Clear();
                    foreach (var hp in hs.hardpoints)
                    {
                        if (hp == null) continue;
                        if (hp.part == null)
                        {
                            UnitPart up = hp.transform != null ? hp.transform.GetComponentInParent<UnitPart>() : null;
                            hp.part = up != null ? up : fallbackPart;
                            if (hp.part != null) fixedParts++;
                        }
                        if (hp.BuiltInWeapons == null) hp.BuiltInWeapons = new Weapon[0];
                        if (hp.BuiltInTurrets == null) hp.BuiltInTurrets = new Turret[0];
                        if (hp.bayDoors == null) hp.bayDoors = new BayDoor[0];
                        if (hp.Pylon == null && hp.transform != null && hp.transform.parent != null)
                        {
                            string pn = hp.transform.parent.name;
                            if (pn.StartsWith("pylon_", StringComparison.OrdinalIgnoreCase))
                                hp.Pylon = hp.transform.parent.GetComponent<Renderer>();
                        }
                        hp.HardpointIndex = hpIdx++;
                    }
                }
                if (isPrefab)
                    Log.LogInfo($"[KF21Hardpoints] Verified {wm.hardpointSets.Length} sets, {hpIdx} hardpoints (repaired {fixedParts} UnitPart links).");
                EnsureIsolatedBellyMounts(wm, isPrefab);
            }

            // 6b. Lock KF21_CockpitViewPoint onto root Aircraft transform while intact!
            //     ALL intact 3D cockpit meshes (KF21_Cockpit_Static, HUD glass, LAD, seat) live under KF21_Visual (root RB),
            //     whereas KF21_CockpitViewPoint was parented to the separate nose-gear-bearing 'cockpit' sub-RB.
            //     Under heavy Set 2/3 ordnance (KH-38/BrahMos/GBU), root RB sags while nose-gear 'cockpit' RB pushes UP across
            //     the FixedJoint, visibly lifting the camera inside the cockpit! Reparenting onto kfRoot locks eye-to-HUD at 0.000mm!
            //     (KF21DamageModelSync also maps KF21_CockpitViewPoint -> "cockpit" so breakup/detachment stays synced!)
            if (kfAc.cockpitViewPoint != null && kfAc.cockpitViewPoint.parent != kfRoot.transform)
            {
                kfAc.cockpitViewPoint.SetParent(kfRoot.transform, true);
            }

            kfAc.RCS = 0.08f;
        }

        private static WeaponMount PickOption(HardpointSet hs, params string[] preferredKeys)
        {
            if (hs == null || hs.weaponOptions == null) return null;
            if (preferredKeys != null)
            {
                foreach (var key in preferredKeys)
                {
                    foreach (var opt in hs.weaponOptions)
                    {
                        if (opt != null && opt.jsonKey != null &&
                            opt.jsonKey.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                            return opt;
                    }
                }
            }
            foreach (var opt in hs.weaponOptions)
                if (opt != null) return opt;
            return null;
        }

        private static NuclearOption.SavedMission.Loadout Make6SlotLoadout(params WeaponMount[] mounts)
        {
            var lo = new NuclearOption.SavedMission.Loadout();
            var list = lo.mounts;
            if (list == null) return lo;
            list.Clear();
            for (int i = 0; i < mounts.Length; i++)
                list.Add(mounts[i] != null
                    ? new NuclearOption.SavedMission.Loadout.Mount(mounts[i])
                    : NuclearOption.SavedMission.Loadout.Mount.Empty);
            return lo;
        }

        private static WeaponMount _m61A2Mount;

        private static WeaponMount FindVanilla20mmRotaryMount()
        {
            var enc = Encyclopedia.i;
            // Priority 1: Exact vanilla internal 20mm rotary cannon (FS-12 / 6,000 RPM 20mm Vulcan!)
            if (Encyclopedia.WeaponLookup != null)
            {
                foreach (var key in new[] { "gun_20mm_internal", "gun_20mm_internal_500", "gun_20mm_pod" })
                    if (Encyclopedia.WeaponLookup.TryGetValue(key, out var wm) && wm != null) return wm;
            }
            if (enc != null && enc.weaponMounts != null)
            {
                foreach (var wm in enc.weaponMounts)
                    if (wm != null && wm.jsonKey != null && wm.jsonKey.IndexOf("gun_20mm_internal", StringComparison.OrdinalIgnoreCase) >= 0)
                        return wm;
                foreach (var wm in enc.weaponMounts)
                    if (wm != null && wm.jsonKey != null && wm.jsonKey.IndexOf("20mm", StringComparison.OrdinalIgnoreCase) >= 0 && wm.jsonKey.IndexOf("turret", StringComparison.OrdinalIgnoreCase) < 0)
                        return wm;
            }
            return null;
        }

        private static WeaponMount CreateOrGetM61A2Mount(WeaponMount fallbackGun)
        {
            if (_m61A2Mount != null) return _m61A2Mount;
            // ALWAYS prefer genuine vanilla 20mm rotary cannon (NOT KR-67 donor's 27mm autocannon!)
            WeaponMount srcGun = FindVanilla20mmRotaryMount() ?? fallbackGun;
            if (srcGun == null) return null;
            try
            {
                var mount = UnityEngine.Object.Instantiate(srcGun);
                mount.name = "KF21_M61A2_20mm";
                UnityEngine.Object.DontDestroyOnLoad(mount);
                mount.jsonKey = "kf21_m61a2_20mm";
                mount.mountName = "M61A2 20mm Vulcan";
                mount.ammo = 480;   // Authentic KF-21 Block 1 internal drum capacity!
                mount.mass = 130f;  // 480 x 0.27 kg PGU-28/B 20x102mm

                if (srcGun.info != null)
                {
                    var info = UnityEngine.Object.Instantiate(srcGun.info);
                    info.name = "KF21_M61A2_20mm_Info";
                    UnityEngine.Object.DontDestroyOnLoad(info);
                    info.weaponName = "M61A2 20mm Vulcan";
                    info.shortName = "M61A2 20MM";
                    info.description = "General Dynamics M61A2 20mm 6-barrel rotary Vulcan cannon (6,000 RPM, 1,050 m/s PGU-28/B SAPHEI, 480-round internal drum).";
                    info.muzzleVelocity = 1050f;
                    info.pierceDamage = 400f;
                    info.blastDamage = 0.015f;
                    info.massPerRound = 0.27f;
                    info.targetRequirements.maxRange = 2000f;
                    mount.info = info;
                }

                if (srcGun.prefab != null)
                {
                    var holder = new GameObject("KF21_M61A2_PrefabHolder");
                    holder.SetActive(false);
                    UnityEngine.Object.DontDestroyOnLoad(holder);
                    var pref = UnityEngine.Object.Instantiate(srcGun.prefab, holder.transform);
                    pref.name = "KF21_M61A2_20mm_Prefab";
                    foreach (var g in pref.GetComponentsInChildren<Gun>(true))
                    {
                        SetField(g, "fireRate", 6000f);       // Authentic M61A2 6,000 RPM!
                        SetField(g, "muzzleVelocity", 1050f); // Authentic PGU-28/B 1,050 m/s!
                        SetField(g, "bulletSpread", 4.2f);    // Authentic 8-mil dispersion!
                        SetField(g, "recoilImpulse", 110f);
                        if (mount.info != null) g.info = mount.info;
                    }
                    mount.prefab = pref;
                }

                var enc = Encyclopedia.i;
                if (enc != null && enc.weaponMounts != null && !enc.weaponMounts.Contains(mount))
                    enc.weaponMounts.Add(mount);
                if (Encyclopedia.WeaponLookup != null && !Encyclopedia.WeaponLookup.ContainsKey(mount.jsonKey))
                    Encyclopedia.WeaponLookup[mount.jsonKey] = mount;
                // Register in Encyclopedia.i.IndexLookup & assign INetworkDefinition.LookupIndex so Mirage LoadoutWriters serializes cleanly!
                if (enc != null && enc.IndexLookup != null)
                {
                    var netDef = (INetworkDefinition)mount;
                    if (!netDef.LookupIndex.HasValue)
                    {
                        netDef.LookupIndex = enc.IndexLookup.Count;
                        enc.IndexLookup.Add(netDef);
                    }
                }

                _m61A2Mount = mount;
                Log.LogInfo($"[KF21Cannon] Cloned vanilla '{srcGun.jsonKey}' -> authentic M61A2 20mm Vulcan (6,000 RPM, 1,050 m/s, 480 rds, 4.2 mrad).");
                return _m61A2Mount;
            }
            catch (Exception ex)
            {
                Log.LogWarning("[KF21Cannon] M61A2 clone fallback to vanilla 20mm: " + ex.Message);
                return srcGun;
            }
        }

        // =====================================================================
        // PRIVATE ISOLATED CONFORMAL BELLY MOUNTS (100% immune to other aircraft
        // mods mutating shared vanilla AAM*_single_internal into x2 twin racks!)
        // =====================================================================
        private static readonly Dictionary<string, WeaponMount> _kf21BellyMounts =
            new Dictionary<string, WeaponMount>(StringComparer.OrdinalIgnoreCase);

        private static WeaponMount GetOrCreatePrivateBellyMount(string privateKey, string cleanName, params string[] sourceKeys)
        {
            if (_kf21BellyMounts.TryGetValue(privateKey, out var cached) && cached != null)
                return cached;

            var enc = Encyclopedia.i;
            WeaponMount src = null;
            // Prefer untouched external single-missile mounts (AAM*_single) over shared AAM*_single_internal
            // because other aircraft mods frequently mutate AAM*_single_internal in-place into x2 twin racks!
            for (int i = 0; i < sourceKeys.Length; i++)
            {
                WeaponMount cand = null;
                if (Encyclopedia.WeaponLookup != null)
                    Encyclopedia.WeaponLookup.TryGetValue(sourceKeys[i], out cand);
                if (cand == null && enc != null && enc.weaponMounts != null)
                {
                    for (int j = 0; j < enc.weaponMounts.Count; j++)
                    {
                        var m = enc.weaponMounts[j];
                        if (m != null && string.Equals(m.jsonKey, sourceKeys[i], StringComparison.OrdinalIgnoreCase))
                        { cand = m; break; }
                    }
                }
                if (cand != null && cand.ammo == 1 && (cand.mountName == null || cand.mountName.IndexOf("x2", StringComparison.OrdinalIgnoreCase) < 0))
                {
                    src = cand;
                    break;
                }
                if (src == null && cand != null) src = cand;
            }
            if (src == null) return null;

            try
            {
                var mount = UnityEngine.Object.Instantiate(src);
                mount.name = "KF21_" + privateKey;
                UnityEngine.Object.DontDestroyOnLoad(mount);
                mount.jsonKey = privateKey;
                mount.mountName = cleanName;
                mount.ammo = 1;
                mount.emptyMass = 0f;
                mount.emptyDrag = 0f;
                mount.emptyRCS = 0f;

                if (src.prefab != null)
                {
                    var holder = new GameObject("KF21_BellyHolder_" + privateKey);
                    holder.SetActive(false);
                    UnityEngine.Object.DontDestroyOnLoad(holder);
                    var pref = UnityEngine.Object.Instantiate(src.prefab, holder.transform);
                    pref.name = "KF21_Prefab_" + privateKey;

                    // Guarantee strictly 1 centered missile & strip ONLY external pylon/rail meshes!
                    // CRITICAL: holder is inactive (SetActive(false)), so GetComponentInParent MUST pass includeInactive=true!
                    var mms = pref.GetComponentsInChildren<MountedMissile>(true);
                    if (mms != null && mms.Length > 0)
                    {
                        for (int k = 1; k < mms.Length; k++)
                            if (mms[k] != null) UnityEngine.Object.DestroyImmediate(mms[k].gameObject);
                        if (mms.Length > 1 && mms[0] != null)
                        {
                            var lp = mms[0].transform.localPosition;
                            mms[0].transform.localPosition = new Vector3(0f, lp.y, lp.z);
                        }
                        var allMrs = pref.GetComponentsInChildren<MeshRenderer>(true);
                        bool hasMissileMr = false;
                        for (int k = 0; k < allMrs.Length; k++)
                        {
                            if (allMrs[k] != null && allMrs[k].GetComponentInParent<MountedMissile>(true) != null)
                            { hasMissileMr = true; break; }
                        }
                        if (hasMissileMr)
                        {
                            for (int k = 0; k < allMrs.Length; k++)
                            {
                                var mr = allMrs[k];
                                if (mr == null) continue;
                                if (mr.GetComponentInParent<MountedMissile>(true) == null)
                                    mr.enabled = false;
                            }
                        }
                    }
                    mount.prefab = pref;
                }

                if (enc != null && enc.weaponMounts != null && !enc.weaponMounts.Contains(mount))
                    enc.weaponMounts.Add(mount);
                if (Encyclopedia.WeaponLookup != null && !Encyclopedia.WeaponLookup.ContainsKey(mount.jsonKey))
                    Encyclopedia.WeaponLookup[mount.jsonKey] = mount;
                if (enc != null && enc.IndexLookup != null)
                {
                    var netDef = (INetworkDefinition)mount;
                    if (!netDef.LookupIndex.HasValue)
                    {
                        netDef.LookupIndex = enc.IndexLookup.Count;
                        enc.IndexLookup.Add(netDef);
                    }
                }

                _kf21BellyMounts[privateKey] = mount;
                return mount;
            }
            catch (Exception ex)
            {
                Log.LogWarning($"[KF21Belly] Failed to isolate {privateKey}: {ex.Message}");
                return src;
            }
        }

        private static bool IsHijackedOrMultiBellyOption(WeaponMount m)
        {
            if (m == null) return false;
            string jk = m.jsonKey ?? "";
            string mn = m.mountName ?? "";
            // Strip shared vanilla AAM*_single_internal (replaced by our private kf21_belly_* clones!)
            if (string.Equals(jk, "AAM2_single_internal", StringComparison.OrdinalIgnoreCase)
                || string.Equals(jk, "AAM4_single_internal", StringComparison.OrdinalIgnoreCase)
                || string.Equals(jk, "AAM3_single_internal", StringComparison.OrdinalIgnoreCase)
                || string.Equals(jk, "AAM1_single_internal", StringComparison.OrdinalIgnoreCase))
                return true;
            if (m.ammo > 1) return true;
            if (mn.IndexOf("x2", StringComparison.OrdinalIgnoreCase) >= 0
                || mn.IndexOf("x3", StringComparison.OrdinalIgnoreCase) >= 0
                || mn.IndexOf("x4", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return false;
        }

        private static void EnsureIsolatedBellyMounts(WeaponManager wm, bool logOnce)
        {
            if (wm == null || wm.hardpointSets == null || wm.hardpointSets.Length < 2) return;
            var sBelly = wm.hardpointSets[1];
            if (sBelly == null || sBelly.weaponOptions == null) return;

            var bAam2 = GetOrCreatePrivateBellyMount("kf21_belly_aam2", "AAM-29 Scythe",   "AAM2_single", "AAM2_single_internal");
            var bAam4 = GetOrCreatePrivateBellyMount("kf21_belly_aam4", "AAM-36 Scimitar", "AAM4_single", "AAM4_single_internal");
            var bAam3 = GetOrCreatePrivateBellyMount("kf21_belly_aam3", "IRM-S2",          "AAM3_single", "AAM3_single_internal");
            var bAam1 = GetOrCreatePrivateBellyMount("kf21_belly_aam1", "MMR-S3",          "AAM1_single", "AAM1_single_internal");

            // Preserve any valid slim single 3rd-party AAMs (Aryx/Eroge) while purging hijacked vanilla internal/x2 mounts!
            var keptExtras = new List<WeaponMount>();
            for (int i = 0; i < sBelly.weaponOptions.Count; i++)
            {
                var opt = sBelly.weaponOptions[i];
                if (opt == null || IsHijackedOrMultiBellyOption(opt)) continue;
                if (opt == bAam2 || opt == bAam4 || opt == bAam3 || opt == bAam1) continue;
                if (!keptExtras.Contains(opt)) keptExtras.Add(opt);
            }

            sBelly.weaponOptions.Clear();
            sBelly.weaponOptions.Add(null); // Empty option
            if (bAam2 != null) sBelly.weaponOptions.Add(bAam2);
            if (bAam4 != null) sBelly.weaponOptions.Add(bAam4);
            if (bAam3 != null) sBelly.weaponOptions.Add(bAam3);
            if (bAam1 != null) sBelly.weaponOptions.Add(bAam1);
            for (int i = 0; i < keptExtras.Count; i++)
                AddMountOptionUnique(sBelly.weaponOptions, keptExtras[i]);

            if (logOnce)
                Log.LogInfo($"[KF21Belly] Isolated {sBelly.weaponOptions.Count - 1} private single-missile belly mounts (immune to other mods mutating AAM*_single_internal).");
        }

        private static void PatchParameters(AircraftParameters kfParams, AircraftParameters krParams, GameObject kfPrefab)
        {
            if (kfParams == null || krParams == null || kfPrefab == null) return;

            CopyField(kfParams, krParams, "StatusDisplay");
            CopyField(kfParams, krParams, "HUDExtras");
            CopyField(kfParams, krParams, "physicalHUDExtras");
            CopyField(kfParams, krParams, "lowFuelThreshold");
            var tmClip = GetField<AudioClip>(kfParams, "takeoffMusic");
            if (tmClip != null)
                Log.LogInfo($"[KF21Music] Native takeoffMusic active: {tmClip.name} ({tmClip.length:F1}s)!");

            var wm = kfPrefab.GetComponentInChildren<WeaponManager>(true);
            if (wm == null || wm.hardpointSets == null || wm.hardpointSets.Length < 6) return;

            var s0 = wm.hardpointSets[0]; // Internal Cannon -> M61A2 20mm Vulcan!
            var s1 = wm.hardpointSets[1]; // Conformal Belly Bay (x4)
            var s2 = wm.hardpointSets[2]; // Wing Root Pylons (1400L Drop Tank + heavy)
            var s3 = wm.hardpointSets[3]; // Mid-Inner Wing Pylons
            var s4 = wm.hardpointSets[4]; // Mid-Outer Wing Pylons
            var s5 = wm.hardpointSets[5]; // Outer Wingtip Pylons
            var s6 = wm.hardpointSets.Length > 6 ? wm.hardpointSets[6] : null; // Optional Tail Hook!

            var srcGun   = PickOption(s0, "gun_20mm");
            var gun      = CreateOrGetM61A2Mount(srcGun) ?? srcGun;
            if (gun != null && s0.weaponOptions != null)
            {
                s0.weaponOptions.Clear();
                s0.weaponOptions.Add(gun);
            }
            EnsureIsolatedBellyMounts(wm, logOnce: false);
            var bellyAam = PickOption(s1, "kf21_belly_aam2", "AAM2", "AAM4", "AAM3", "AAM1");
            var dropTank = PickOption(s2, "kf21_droptank_1400l");
            var rootAam  = PickOption(s2, "AAM2", "AAM4", "AAM3", "AAM1");
            var midInAam = PickOption(s3, "AAM2", "AAM4", "AAM3", "AAM1");
            var midInAgm = PickOption(s3, "AGM", "Bomb", "AShM", "ARM");
            var midOtAam = PickOption(s4, "AAM3", "AAM2", "AAM1");
            var midOtAgm = PickOption(s4, "AGM", "Bomb", "ARM", "AAM3");
            var tipAam   = PickOption(s5, "AAM3", "AAM1", "AAM2");
            var tailHook = s6 != null ? PickOption(s6, "TailHook") : null;

            bool has7 = s6 != null;
            var capLoadout   = has7 ? Make6SlotLoadout(gun, bellyAam, dropTank ?? rootAam, midInAam, midOtAam, tipAam, null)
                                    : Make6SlotLoadout(gun, bellyAam, dropTank ?? rootAam, midInAam, midOtAam, tipAam);
            var aaLoadout    = has7 ? Make6SlotLoadout(gun, bellyAam, rootAam, midInAam, midOtAam, tipAam, null)
                                    : Make6SlotLoadout(gun, bellyAam, rootAam, midInAam, midOtAam, tipAam);
            var agLoadout    = has7 ? Make6SlotLoadout(gun, bellyAam, dropTank ?? rootAam, midInAgm ?? midInAam, midOtAgm ?? midOtAam, tipAam, null)
                                    : Make6SlotLoadout(gun, bellyAam, dropTank ?? rootAam, midInAgm ?? midInAam, midOtAgm ?? midOtAam, tipAam);
            var navalLoadout = has7 ? Make6SlotLoadout(gun, bellyAam, dropTank ?? rootAam, midInAam, midOtAam, tipAam, tailHook)
                                    : capLoadout;

            SetField(kfParams, "DefaultPlayerLoadout", capLoadout);
            SetField(kfParams, "StandardLoadouts", new StandardLoadout[]
            {
                new StandardLoadout { Name = "CAP (Belly x4 + 1400L Tanks)", FuelRatio = 1f, disabled = false, loadout = capLoadout },
                new StandardLoadout { Name = "Air Superiority",              FuelRatio = 1f, disabled = false, loadout = aaLoadout  },
                new StandardLoadout { Name = "Multirole Strike",             FuelRatio = 1f, disabled = false, loadout = agLoadout  },
                new StandardLoadout { Name = "Naval Carrier CAP (Tail Hook)",FuelRatio = 1f, disabled = false, loadout = navalLoadout },
            });
            Log.LogInfo($"[KF21Hardpoints] Configured {(has7 ? 7 : 6)}-slot DefaultPlayerLoadout & 4 StandardLoadouts (optional Tail Hook cleanly toggleable).");
        }

        // =====================================================================
        // OPTIONAL SOFT-DEPENDENCY WEAPON PACK ADAPTER:
        //   1. AryxWeaponsPack (1.1.3+) — Weapons ONLY (Drop Tanks & Pods excluded)
        //   2. ErogeWeaponPack (0.3.6+) — Modern Mainstay + Approved Wingtip BVR
        //      (MICA-EM / Derby / AIM-120C-5 / AIM-120D) & Root Heavy/Nuclear
        //      (Tusko-N 1.5kt, ASN4G, YJ-12, BrahMos, P-270, CM-401, YJ-19).
        // Gracefully skips when either pack is absent; idempotent & late-sync safe.
        // =====================================================================
        private static readonly string[] ForeignAircraftMountTokens =
        {
            "Su33_", "Su34_", "Su35S_", "Su57_", "F15EX_", "F35C_", "MiG31B_",
            "RafaleM_", "A55B_", "B1B_", "J20_", "J35_", "J36_", "PB22",
            "Aryx_F16", "Aryx_F22", "Aryx_Interceptor", "Aryx_KingRaptor",
            "_035_", "_036_", "_Air_", "_Su33_", "_Su34_", "_Su35S_", "_Su57_",
            "_F16_", "_F22_", "_F35_", "_FS20_", "_FS41_", "RapidLoong", "Shahed"
        };

        private static bool IsForeignAircraftSpecificKey(string jk)
        {
            if (string.IsNullOrEmpty(jk)) return false;
            for (int i = 0; i < ForeignAircraftMountTokens.Length; i++)
                if (jk.IndexOf(ForeignAircraftMountTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }

        private static int AddMountOptionUnique(List<WeaponMount> options, WeaponMount mount)
        {
            if (options == null || mount == null) return 0;
            string jk = mount.jsonKey ?? "";
            for (int i = 0; i < options.Count; i++)
            {
                var ex = options[i];
                if (ex == null) continue;
                if (ex == mount) return 0;
                if (!string.IsNullOrEmpty(jk) && string.Equals(ex.jsonKey, jk, StringComparison.OrdinalIgnoreCase))
                    return 0;
            }
            options.Add(mount);
            return 1;
        }

        private static WeaponMount FindExactMount(Dictionary<string, WeaponMount> byKey, params string[] exactKeys)
        {
            if (byKey == null || exactKeys == null) return null;
            for (int i = 0; i < exactKeys.Length; i++)
            {
                if (!string.IsNullOrEmpty(exactKeys[i]) && byKey.TryGetValue(exactKeys[i], out var m) && m != null)
                    return m;
            }
            return null;
        }

        private static WeaponMount FindPackMount(
            Encyclopedia enc,
            Dictionary<string, WeaponMount> byKey,
            string[] exactKeys,
            string keyPrefix,
            string weaponNameMatch,
            int wantedAmmo,
            bool allowInternal = false)
        {
            var exact = FindExactMount(byKey, exactKeys);
            if (exact != null) return exact;
            if (enc == null || enc.weaponMounts == null) return null;

            WeaponMount best = null;
            int bestScore = int.MinValue;
            foreach (var wm in enc.weaponMounts)
            {
                if (wm == null) continue;
                string jk = wm.jsonKey ?? "";
                string mn = wm.mountName ?? "";
                string wn = wm.info != null ? (wm.info.weaponName ?? wm.info.name ?? "") : "";

                if (wantedAmmo > 0 && wm.ammo != wantedAmmo) continue;

                bool isInternal = jk.IndexOf("internal", StringComparison.OrdinalIgnoreCase) >= 0
                               || jk.IndexOf("_Bay", StringComparison.OrdinalIgnoreCase) >= 0
                               || mn.IndexOf("internal", StringComparison.OrdinalIgnoreCase) >= 0
                               || wm.missileBay;
                if (!allowInternal && isInternal) continue;
                if (IsForeignAircraftSpecificKey(jk)) continue;

                bool hit = false;
                if (!string.IsNullOrEmpty(keyPrefix) && jk.StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    // Guard against prefix collisions (e.g. EWP_AIM120 vs EWP_AIM120C5 vs EWP_AIM120D, EWP_GB250 vs EWP_GB6A)
                    if (jk.Length == keyPrefix.Length || jk[keyPrefix.Length] == '_')
                        hit = true;
                }
                if (!hit && !string.IsNullOrEmpty(weaponNameMatch))
                {
                    if (string.Equals(wn, weaponNameMatch, StringComparison.OrdinalIgnoreCase) ||
                        jk.IndexOf(weaponNameMatch, StringComparison.OrdinalIgnoreCase) >= 0)
                        hit = true;
                }
                if (!hit) continue;

                // Score candidates: prefer non-Auto, shorter canonical keys, and exact single/xN suffix
                int score = 0;
                if (jk.IndexOf("_Auto_", StringComparison.OrdinalIgnoreCase) < 0) score += 20;
                if (jk.IndexOf("_Rack_", StringComparison.OrdinalIgnoreCase) < 0) score += 15;
                if (wantedAmmo > 1 && jk.IndexOf($"_x{wantedAmmo}", StringComparison.OrdinalIgnoreCase) >= 0) score += 10;
                if (allowInternal && isInternal) score += 12;
                score -= jk.Length / 8;

                if (score > bestScore)
                {
                    bestScore = score;
                    best = wm;
                }
            }
            return best;
        }

        private static void EnsureThirdPartyWeaponPackMounts(Encyclopedia enc, GameObject targetRoot, bool logSummary)
        {
            if (enc == null || enc.weaponMounts == null || targetRoot == null) return;
            var wm = targetRoot.GetComponentInChildren<WeaponManager>(true);
            if (wm == null)
            {
                var ac = targetRoot.GetComponent<Aircraft>();
                if (ac != null) wm = ac.weaponManager;
            }
            if (wm == null || wm.hardpointSets == null || wm.hardpointSets.Length < 6) return;

            int curEncCount = enc.weaponMounts.Count;
            bool isPrefabPass = logSummary;
            if (isPrefabPass && curEncCount == _lastWeaponPackEncCount && _lastWeaponPackTotalAdded >= 0)
                return;

            var byKey = new Dictionary<string, WeaponMount>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < enc.weaponMounts.Count; i++)
            {
                var m = enc.weaponMounts[i];
                if (m != null && !string.IsNullOrEmpty(m.jsonKey) && !byKey.ContainsKey(m.jsonKey))
                    byKey[m.jsonKey] = m;
            }

            // Quick probe: skip immediately if neither AryxWeaponsPack nor ErogeWeaponPack is loaded yet
            bool hasAryx = byKey.ContainsKey("Aryx_SRIRM1_Single") || byKey.ContainsKey("Aryx_LRIRM1_Single") || byKey.ContainsKey("Aryx_Wep_ARM2_single");
            bool hasEroge = byKey.ContainsKey("PL15_Mount") || byKey.ContainsKey("PL10_Mount") || byKey.ContainsKey("EWP_AIM120D")
                         || byKey.ContainsKey("EWP_IRIST") || byKey.ContainsKey("CM401_Mount") || byKey.ContainsKey("YJ91_Mount");
            if (!hasAryx && !hasEroge) return;

            var sBelly = wm.hardpointSets[1]; // Conformal Belly Bay (x4)
            var sRoot  = wm.hardpointSets[2]; // Wing Root Pylons
            var sMidIn = wm.hardpointSets[3]; // Mid-Inner Wing Pylons
            var sMidOt = wm.hardpointSets[4]; // Mid-Outer Wing Pylons
            var sTip   = wm.hardpointSets[5]; // Outer Wingtip Pylons (Near-Wingtip Under-Wing)

            if (sBelly?.weaponOptions == null || sRoot?.weaponOptions == null ||
                sMidIn?.weaponOptions == null || sMidOt?.weaponOptions == null || sTip?.weaponOptions == null)
                return;

            // Adjust hardpoint envelopes cleanly for approved heavy Root stores & compact Wingtip BVR AAMs
            sRoot.massLimit = Mathf.Max(sRoot.massLimit, 2600f);
            sRoot.dimensions = new Vector3(
                Mathf.Max(sRoot.dimensions.x, 1.8f),
                Mathf.Max(sRoot.dimensions.y, 1.8f),
                Mathf.Max(sRoot.dimensions.z, 6.5f));
            sMidIn.massLimit = Mathf.Max(sMidIn.massLimit, 1600f);
            sMidIn.dimensions = new Vector3(
                Mathf.Max(sMidIn.dimensions.x, 1.5f),
                Mathf.Max(sMidIn.dimensions.y, 1.5f),
                Mathf.Max(sMidIn.dimensions.z, 5.8f));
            sTip.massLimit = Mathf.Max(sTip.massLimit, 300f);
            sTip.dimensions = new Vector3(
                Mathf.Max(sTip.dimensions.x, 0.55f),
                Mathf.Max(sTip.dimensions.y, 0.55f),
                Mathf.Max(sTip.dimensions.z, 4.0f));

            int aBelly = 0, aRoot = 0, aMidIn = 0, aMidOt = 0, aTip = 0;
            int aryxAdded = 0, erogeAdded = 0;

            void AddTo(ref int packCounter, HardpointSet hs, ref int setCounter, WeaponMount m)
            {
                if (m == null) return;
                int c = AddMountOptionUnique(hs.weaponOptions, m);
                setCounter += c;
                packCounter += c;
            }

            // -----------------------------------------------------------------
            // 1. AryxWeaponsPack 1.1.3 (Weapons ONLY — Drop Tanks & Pods skipped!)
            // -----------------------------------------------------------------
            if (hasAryx)
            {
                var aryxSrInt   = FindExactMount(byKey, "Aryx_SRIRM1_Single_Internal", "Aryx_SRIRM1_Single");
                var aryxSr1     = FindExactMount(byKey, "Aryx_SRIRM1_Single");
                var aryxSr2     = FindExactMount(byKey, "Aryx_SRIRM1_Double");
                var aryxLr1     = FindExactMount(byKey, "Aryx_LRIRM1_Single");
                var aryxLr2     = FindExactMount(byKey, "Aryx_LRIRM1_Double");
                var aryxLr3     = FindExactMount(byKey, "Aryx_LRIRM1_Triple");
                var aryxArm1    = FindExactMount(byKey, "Aryx_Wep_ARM2_single");
                var aryxArm2    = FindExactMount(byKey, "Aryx_Wep_ARM2_double");
                var aryxAgm1    = FindExactMount(byKey, "Aryx_FastAGM1_x1");
                var aryxAgm2    = FindExactMount(byKey, "Aryx_FastAGM1_x2");
                var aryxAgm3    = FindExactMount(byKey, "Aryx_FastAGM1_x3");
                var aryxScm1    = FindExactMount(byKey, "Aryx_SmallCruiseMissile1_Single");
                var aryxScm2    = FindExactMount(byKey, "Aryx_SmallCruiseMissile1_Double");
                var aryxScm3    = FindExactMount(byKey, "Aryx_SmallCruiseMissile1_Triple");
                var aryxScm4    = FindExactMount(byKey, "Aryx_SmallCruiseMissile1_Quad");
                var aryxAshm1   = FindExactMount(byKey, "Aryx_FastAShM1_Single");
                var aryxGb400x1 = FindExactMount(byKey, "aryx_glidebomb400_single");
                var aryxGb400x2 = FindExactMount(byKey, "aryx_glidebomb400_double");
                var aryxCbo1    = FindExactMount(byKey, "Aryx_ClusterBomb1_Single");
                var aryxCbo2    = FindExactMount(byKey, "Aryx_ClusterBomb1_Double");
                var aryxAsd16   = FindExactMount(byKey, "aryx_wep_bombletdispenser_single");
                var aryxRkt1    = FindExactMount(byKey, "Aryx_HeavyRocket1_x1");
                var aryxRkt2    = FindExactMount(byKey, "Aryx_HeavyRocket1_x2");
                var aryxRkt3    = FindExactMount(byKey, "Aryx_HeavyRocket1_x3");
                var aryxTuskoN  = FindExactMount(byKey, "Aryx_Wep_TuskoN_Tactical");

                // Set 1: Conformal Belly Bay (x4) — slim single AAMs only
                AddTo(ref aryxAdded, sBelly, ref aBelly, aryxLr1);
                AddTo(ref aryxAdded, sBelly, ref aBelly, aryxSrInt);

                // Set 2: Wing Root Pylons — full A2A/A2G/AShM + Tusko-N (1.5kt)
                foreach (var m in new[] { aryxSr1, aryxSr2, aryxLr1, aryxLr2, aryxLr3,
                    aryxArm1, aryxArm2, aryxAgm1, aryxAgm2, aryxAgm3,
                    aryxScm1, aryxScm2, aryxScm3, aryxScm4, aryxAshm1,
                    aryxGb400x1, aryxGb400x2, aryxCbo1, aryxCbo2, aryxAsd16,
                    aryxRkt1, aryxRkt2, aryxRkt3, aryxTuskoN })
                    AddTo(ref aryxAdded, sRoot, ref aRoot, m);

                // Set 3: Mid-Inner Wing Pylons — medium-heavy A2A/A2G/AShM (no Tusko-N)
                foreach (var m in new[] { aryxSr1, aryxSr2, aryxLr1, aryxLr2, aryxLr3,
                    aryxArm1, aryxArm2, aryxAgm1, aryxAgm2, aryxAgm3,
                    aryxScm1, aryxScm2, aryxScm3, aryxScm4, aryxAshm1,
                    aryxGb400x1, aryxGb400x2, aryxCbo1, aryxCbo2, aryxAsd16,
                    aryxRkt1, aryxRkt2, aryxRkt3 })
                    AddTo(ref aryxAdded, sMidIn, ref aMidIn, m);

                // Set 4: Mid-Outer Wing Pylons — medium A2A & light-medium A2G
                foreach (var m in new[] { aryxSr1, aryxSr2, aryxLr1, aryxLr2,
                    aryxArm1, aryxAgm1, aryxAgm2, aryxScm1, aryxScm2,
                    aryxGb400x1, aryxCbo1, aryxRkt1, aryxRkt2 })
                    AddTo(ref aryxAdded, sMidOt, ref aMidOt, m);

                // Set 5: Outer Wingtip Pylons — single WVR/MR IR AAMs
                AddTo(ref aryxAdded, sTip, ref aTip, aryxSr1);
                AddTo(ref aryxAdded, sTip, ref aTip, aryxLr1);
            }

            // -----------------------------------------------------------------
            // 2. ErogeWeaponPack 0.3.6 (Modern Mainstay + Approved Wingtip BVR & Root Heavy/Nuclear)
            // -----------------------------------------------------------------
            if (hasEroge)
            {
                WeaponMount Ewp1(string prefix, string exact, string nameMatch = null)
                    => FindPackMount(enc, byKey, exact != null ? new[] { exact } : null, prefix, nameMatch, 1, allowInternal: false);
                WeaponMount EwpN(string prefix, int ammo, params string[] exacts)
                    => FindPackMount(enc, byKey, exacts, prefix, null, ammo, allowInternal: false);

                // --- Modern IR AAMs (IRIS-T, AIM-9X, PL-10, AIM-132, Python-5, AAM-3, R-73) ---
                var irist1   = Ewp1("EWP_IRIST", "EWP_IRIST", "IRIS-T");
                var irist2   = EwpN("EWP_IRIST", 2, "EWP_IRIST_x2_Rack_51_61ea05da3e");
                var irist3   = EwpN("EWP_IRIST", 3, "EWP_IRIST_x3_Rack_51_fd9e472c06");
                var aim9x1   = Ewp1("EWP_AIM9X", "EWP_AIM9X", "AIM-9X");
                var aim9x2   = EwpN("EWP_AIM9X", 2, "EWP_AIM9X_x2_Rack_45_77e6bbfe");
                var aim9x3   = EwpN("EWP_AIM9X", 3, "EWP_AIM9X_x3_Rack_45_f1c95657");
                var pl10Int  = FindExactMount(byKey, "PL10_Mount_internal", "PL10_Mount");
                var pl10x1   = FindExactMount(byKey, "PL10_Mount");
                var pl10x2   = FindExactMount(byKey, "PL10_Mount_x2");
                var pl10x3   = FindExactMount(byKey, "PL10_Mount_x3");
                var aim132x1 = Ewp1("EWP_AIM132", "EWP_AIM132", "AIM-132 ASRAAM");
                var aim132x2 = EwpN("EWP_AIM132", 2, "EWP_AIM132_x2_Rack_51_39dc7739be");
                var aim132x3 = EwpN("EWP_AIM132", 3, "EWP_AIM132_x3_Rack_51_73d6aa6eb2");
                var py5x1    = Ewp1("EWP_PYTHON5", "EWP_PYTHON5", "Python-5");
                var py5x2    = EwpN("EWP_PYTHON5", 2, "EWP_PYTHON5_x2_Rack_51_964efe4a12");
                var py5x3    = EwpN("EWP_PYTHON5", 3, "EWP_PYTHON5_x3_Rack_51_baed91dfcc");
                var aam3x1   = Ewp1("EWP_AAM3", "EWP_AAM3", "AAM-3");
                var aam3x2   = EwpN("EWP_AAM3", 2, "EWP_AAM3_x2_Rack_51_5dd1a73a78");
                var aam3x3   = EwpN("EWP_AAM3", 3, "EWP_AAM3_x3_Rack_51_c7884de94d");
                var r73x1    = Ewp1("EWP_R73", "EWP_R73", "R-73");
                var r73x2    = EwpN("EWP_R73", 2, "EWP_R73_x2_Rack_77e6bbfe");
                var r73x3    = EwpN("EWP_R73", 3, "EWP_R73_x3_Rack_f1c95657");

                // --- Modern ARH BVR AAMs ---
                var aim120d1 = Ewp1("EWP_AIM120D", "EWP_AIM120D", "AIM-120D");
                var aim120d2 = EwpN("EWP_AIM120D", 2, "EWP_AIM120D_x2");
                var aim120c1 = Ewp1("EWP_AIM120C5", "EWP_AIM120C5", "AIM-120C-5");
                var aim120c2 = EwpN("EWP_AIM120C5", 2, "EWP_AIM120C5_x2");
                var pl15Int  = FindExactMount(byKey, "PL15_Mount_internal", "PL15_Mount");
                var pl15x1   = FindExactMount(byKey, "PL15_Mount");
                var pl15x2   = FindExactMount(byKey, "PL15_Mount_x2");
                var pl16x1   = FindExactMount(byKey, "PL16_Mount", "PL16_WeaponMount");
                var pl16x2   = FindExactMount(byKey, "PL16_Mount_x2", "PL16_WeaponMount_x2");
                var r771x1   = Ewp1("EWP_R771", "EWP_R771", "R-77-1");
                var r771x2   = EwpN("EWP_R771", 2, "EWP_R771_x2_Rack_d7a7a9e8_652d46a");
                var mica1    = Ewp1("EWP_MICAEM", "EWP_MICAEM", "MICA-EM");
                var mica2    = EwpN("EWP_MICAEM", 2, "EWP_MICAEM_x2_Rack_51_a56bf0617c");
                var derby1   = Ewp1("EWP_DERBY", "EWP_DERBY", "Derby");
                var derby2   = EwpN("EWP_DERBY", 2);
                var aam4x1   = Ewp1("EWP_AAM4", "EWP_AAM4", "AAM-4");
                var aam4x2   = EwpN("EWP_AAM4", 2);
                var pl12a1   = Ewp1("EWP_PL12A", "EWP_PL12A", "PL-12A");
                var pl12a2   = EwpN("EWP_PL12A", 2, "EWP_PL12A_x2_Rack_d7a7a9e8_97ec9e7");

                // --- Ultra-Long-Range AAMs (Wing Root & Mid-Inner ONLY — NEVER Belly!) ---
                var pl17x1    = FindExactMount(byKey, "PL17_Mount");
                var aim174bx1 = FindExactMount(byKey, "AIM174B_Mount");

                // --- SEAD / Anti-Radiation Missiles ---
                var agm88g1   = Ewp1("EWP_AGM88G", "EWP_AGM88G", "AGM-88G AARGM-ER");
                var agm88g2   = EwpN("EWP_AGM88G", 2, "EWP_AGM88G_x2_Rack_51_0a95ea00f2");
                var agm88c1   = Ewp1("EWP_AGM88C", "EWP_AGM88C", "AGM-88C HARM");
                var agm88c2   = EwpN("EWP_AGM88C", 2, "EWP_AGM88C_x2_Rack_51_9b695304c9");
                var yj91x1    = FindExactMount(byKey, "YJ91_Mount", "YJ91");
                var kh31p1    = Ewp1("EWP_KH31P", "EWP_KH31P", "Kh-31P");
                var ld10x1    = Ewp1("EWP_LD10", "EWP_LD10", "LD-10");
                var ld10x2    = EwpN("EWP_LD10", 2, "EWP_LD10_x2_Rack_51_c843d719b2");
                var cm102x1   = Ewp1("EWP_CM102", "EWP_CM102", "CM-102");
                var cm102x2   = EwpN("EWP_CM102", 2, "EWP_CM102_x2_Rack_51_439fde184e");
                var as37x1    = Ewp1("EWP_AS37ARMAT", "EWP_AS37ARMAT", "AS-37 ARMAT");
                var as37x2    = EwpN("EWP_AS37ARMAT", 2, "EWP_AS37ARMAT_x2_Rack_45_7a0f5099");
                var kh58x1    = Ewp1("EWP_KH58USHK", "EWP_KH58USHK", "Kh-58UShK");
                var kh58x2    = EwpN("EWP_KH58USHK", 2, "EWP_KH58USHK_x2_Rack_51_8d70313013");
                var agm122x1  = Ewp1("EWP_AGM122", "EWP_AGM122", "AGM-122 Sidearm");
                var agm122x2  = EwpN("EWP_AGM122", 2, "EWP_AGM122_x2_Rack_51_9f515859e8");

                // --- Mainstay Cruise / AShM / Standoff ---
                var agm158x1  = FindPackMount(enc, byKey, new[] { "EWP_AGM158_Rack_x1_238cae00", "EWP_AGM158_Rack_x1_a38cf402", "EWP_AGM158_Rack_x1_253622a6" }, "EWP_AGM158", "AGM-158 JASSM", 1);
                var agm84hx1  = FindExactMount(byKey, "AGM84H_Mount");
                var stratus1  = FindExactMount(byKey, "STRATUS_AShM1_single", "STRATUS_AShM2_single")
                             ?? FindPackMount(enc, byKey, null, "STRATUS", "Stratus RS", 1);
                var rbs15x1   = FindExactMount(byKey, "RBS15_single");
                var yj15ex1   = FindExactMount(byKey, "YJ15E_AShM1_single", "YJ15E_AShM2_single")
                             ?? FindPackMount(enc, byKey, null, "YJ15E", "YJ-15E", 1);
                var yj18ex1   = FindExactMount(byKey, "YJ18_Mount");
                var asm2x1    = Ewp1("EWP_ASM2", "EWP_ASM2", "ASM-2");
                var asm3x1    = Ewp1("EWP_ASM3", "EWP_ASM3", "ASM-3");
                var kh35u1    = Ewp1("EWP_KH35U", "EWP_KH35U", "Kh-35U");
                var kh59mk2   = Ewp1("EWP_KH59MK2", "EWP_KH59MK2", "Kh-59MK2");
                var kh59x1    = Ewp1("EWP_KH59", "EWP_KH59", "Kh-59");
                var kd88x1    = Ewp1("EWP_KD88", "EWP_KD88", "KD-88");
                var gb6ax1    = Ewp1("EWP_GB6A", "EWP_GB6A", "GB6A Cluster");
                var gb6bx1    = Ewp1("EWP_GB6B", "EWP_GB6B", "GB6B Penetrating Warhead");
                var agm154x1  = Ewp1("EWP_AGM154", "EWP_AGM154", "AGM-154 JSOW");

                // --- User-Approved Heavy Supersonic / Nuclear Root Weapons (Set 2 ONLY) ---
                var asn4gx1   = FindExactMount(byKey, "ASN4G_AShM1_single", "ASN4G_BallisticMissile1_single")
                             ?? FindPackMount(enc, byKey, null, "ASN4G", "ASN4G", 1);
                var yj12x1    = FindExactMount(byKey, "YJ12_Mount");
                var brahmos1  = FindExactMount(byKey, "BRAHMOS_AShM1_single", "BRAHMOS_AShM2_single")
                             ?? FindPackMount(enc, byKey, null, "BRAHMOS", "PJ-10 BrahMos", 1);
                var p270x1    = FindExactMount(byKey, "P270_Mount");
                var cm401x1   = FindExactMount(byKey, "CM401_Mount");
                var yj19x1    = FindExactMount(byKey, "YJ19_Mount");

                // --- Tactical AGMs ---
                var kh38ml1   = Ewp1("EWP_KH38ML", "EWP_KH38ML", "Kh-38ML");
                var kh38mt1   = Ewp1("EWP_KH38MT", "EWP_KH38MT", "Kh-38MT");
                var kh38mt2   = EwpN("EWP_KH38MT", 2, "EWP_KH38MT_x2_Rack_8f8e14da", "EWP_KH38MT_x2_Rack_5f832739");
                var kh38mt3   = EwpN("EWP_KH38MT", 3, "EWP_KH38MT_x3_Rack_aa164b1b");
                var kh29t1    = Ewp1("EWP_KH29T", "EWP_KH29T", "Kh-29T");
                var kh25ml1   = Ewp1("EWP_KH25ML", "EWP_KH25ML", "Kh-25ML");
                var kh25ml2   = EwpN("EWP_KH25ML", 2, "EWP_KH25ML_x2_Rack_b7887dff_ef89673");
                var kh25ml3   = EwpN("EWP_KH25ML", 3, "EWP_KH25ML_x3_Rack_aa164b1b");
                var as30l1    = Ewp1("EWP_AS30L", "EWP_AS30L", "AS-30L");
                var delilah1  = Ewp1("EWP_DELILAH", "EWP_DELILAH", "Delilah");
                var brim3     = EwpN("EWP_BRIMSTONE", 3, "EWP_BRIMSTONE_x3");
                var pgm500x1  = Ewp1("EWP_PGM500", "EWP_PGM500", "PGM 500");
                var pgm2000x1 = Ewp1("EWP_PGM2000", "EWP_PGM2000", "PGM 2000");
                var agm130x1  = Ewp1("EWP_AGM130A12", "EWP_AGM130A12", "AGM-130A-12");
                var agm62x1   = Ewp1("EWP_AGM62AIIERDL", "EWP_AGM62AIIERDL", "AGM-62A Walleye II");

                // --- Small Diameter Glide Bombs (SDB / SDB II / SPICE 250) ---
                var gbu39x1   = Ewp1("EWP_GBU39", "EWP_GBU39", "GBU-39 SDB");
                var gbu39x2   = EwpN("EWP_GBU39", 2, "EWP_GBU39_x2");
                var gbu39x3   = EwpN("EWP_GBU39", 3, "EWP_GBU39_x3");
                var gbu39x4   = EwpN("EWP_GBU39", 4, "EWP_GBU39_x4");
                var gbu53x1   = Ewp1("EWP_GBU53", "EWP_GBU53", "GBU-53/B SDB II");
                var gbu53x2   = EwpN("EWP_GBU53", 2, "EWP_GBU53_x2_Rack_51_5a5eaf6923");
                var gbu53x3   = EwpN("EWP_GBU53", 3, "EWP_GBU53_x3_Rack_51_5212678210");
                var gbu53x4   = EwpN("EWP_GBU53", 4, "EWP_GBU53_x4_Rack_51_be1407d6f9");
                var spice250x1 = Ewp1("EWP_SPICE250", "EWP_SPICE250", "SPICE 250");
                var spice250x2 = EwpN("EWP_SPICE250", 2, "EWP_SPICE250_x2_Rack_45_6ce658e0");
                var spice250x3 = EwpN("EWP_SPICE250", 3, "EWP_SPICE250_x3_Rack_45_f19bd2da");
                var spice250x4 = EwpN("EWP_SPICE250", 4, "EWP_SPICE250_x4_Rack_45_e304e3d3");

                // --- 250kg / 500kg Precision Guided Bombs ---
                var gbu12x1   = Ewp1("EWP_GBU12", "EWP_GBU12", "GBU-12 Paveway II");
                var gbu12x2   = EwpN("EWP_GBU12", 2, "EWP_GBU12_x2_Rack_5f832739");
                var gbu54x1   = Ewp1("EWP_GBU54BUSAF", "EWP_GBU54BUSAF", "GBU-54B LJDAM");
                var gbu54x2   = EwpN("EWP_GBU54BUSAF", 2, "EWP_GBU54BUSAF_x2_Rack_51_e54f8b5ad2");
                var gbu54x3   = EwpN("EWP_GBU54BUSAF", 3, "EWP_GBU54BUSAF_x3_Rack_51_0451f05d6f");
                var gbu62x1   = Ewp1("EWP_GBU62", "EWP_GBU62", "GBU-62 LJDAM-ER");
                var gbu62x2   = EwpN("EWP_GBU62", 2, "EWP_GBU62_x2_Rack_51_2051c475f2");
                var gbu62x3   = EwpN("EWP_GBU62", 3, "EWP_GBU62_x3_Rack_51_e08025969d");
                var aasm1     = Ewp1("EWP_AASM250SBU38", "EWP_AASM250SBU38", "AASM 250 HAMMER");
                var aasm2     = EwpN("EWP_AASM250SBU38", 2, "EWP_AASM250SBU38_x2_Rack_45_5f832739");
                var aasm3     = EwpN("EWP_AASM250SBU38", 3, "EWP_AASM250SBU38_x3_Rack_45_826956b3");
                var ls6250x1  = Ewp1("EWP_LS6250", "EWP_LS6250", "LS-6 250");
                var ls6250x2  = EwpN("EWP_LS6250", 2, "EWP_LS6250_x2_Rack_51_9910a00af1");
                var ls6250x3  = EwpN("EWP_LS6250", 3, "EWP_LS6250_x3_Rack_826956b3");
                var gb250x1   = Ewp1("EWP_GB250", "EWP_GB250", "GB250");
                var ls6500x1  = Ewp1("EWP_LS6500", "EWP_LS6500", "LS-6 500");
                var gb500x1   = Ewp1("EWP_GB500", "EWP_GB500", "GB500");
                var kab500l1  = Ewp1("EWP_KAB500L", "EWP_KAB500L", "KAB-500L");
                var kab500l2  = EwpN("EWP_KAB500L", 2, "EWP_KAB500L_x2_Rack_5f832739_5c646c8");
                var kab500k1  = Ewp1("EWP_KAB500KR", "EWP_KAB500KR", "KAB-500Kr");
                var kab500k2  = EwpN("EWP_KAB500KR", 2, "EWP_KAB500KR_x2_Rack_5f832739_eb454aa");
                var grom2x1   = Ewp1("EWP_GROM2", "EWP_GROM2", "Grom-2");
                var spice1000 = Ewp1("EWP_SPICE1000", "EWP_SPICE1000", "SPICE 1000");

                // --- 1000kg-1500kg Heavy Penetrators ---
                var gbu24x1   = Ewp1("EWP_GBU24", "EWP_GBU24", "GBU-24 Paveway III");
                var gbu64x1   = Ewp1("EWP_GBU64", "EWP_GBU64", "GBU-64 JDAM-ER");
                var kab1500x1 = Ewp1("EWP_KAB1500L", "EWP_KAB1500L", "KAB-1500L");
                var upab1500  = Ewp1("EWP_UPAB1500B", "EWP_UPAB1500B", "UPAB-1500B");
                var spice2000 = Ewp1("EWP_SPICE2000", "EWP_SPICE2000", "SPICE 2000");

                // --- AA Rockets ---
                var agr18x7   = FindExactMount(byKey, "EWP_AGR18AA_x7");
                var agr18x21  = FindExactMount(byKey, "EWP_AGR18AA_x21");
                var agr24x4   = FindExactMount(byKey, "EWP_AGR24AA_x4");
                var agr24x12  = FindExactMount(byKey, "EWP_AGR24AA_x12");

                // ---- Set 1: Conformal Belly Bay (x4) — Slim single AAMs ONLY ----
                foreach (var m in new[] {
                    aim120d1, aim120c1, pl15Int, pl16x1, r771x1, mica1, derby1, aam4x1, pl12a1,
                    irist1, aim9x1, pl10Int, aim132x1, py5x1, aam3x1, r73x1 })
                    AddTo(ref erogeAdded, sBelly, ref aBelly, m);

                // ---- Set 2: Wing Root Pylons — Full Modern + Approved Heavy/Nuclear ----
                foreach (var m in new[] {
                    // IR & ARH & Ultra-Long AAM
                    irist1, irist2, irist3, aim9x1, aim9x2, aim9x3, pl10x1, pl10x2, pl10x3,
                    aim132x1, aim132x2, aim132x3, py5x1, py5x2, py5x3, aam3x1, aam3x2, aam3x3, r73x1, r73x2, r73x3,
                    aim120d1, aim120d2, aim120c1, aim120c2, pl15x1, pl15x2, pl16x1, pl16x2,
                    r771x1, r771x2, mica1, mica2, derby1, derby2, aam4x1, aam4x2, pl12a1, pl12a2,
                    pl17x1, aim174bx1,
                    // SEAD
                    agm88g1, agm88g2, agm88c1, agm88c2, yj91x1, kh31p1, ld10x1, ld10x2,
                    cm102x1, cm102x2, as37x1, as37x2, kh58x1, kh58x2, agm122x1, agm122x2,
                    // Standoff Cruise / AShM
                    agm158x1, agm84hx1, stratus1, rbs15x1, yj15ex1, yj18ex1,
                    asm2x1, asm3x1, kh35u1, kh59mk2, kh59x1, kd88x1, gb6ax1, gb6bx1, agm154x1,
                    // User-Approved Heavy Supersonic / Nuclear Root Weapons!
                    asn4gx1, yj12x1, brahmos1, p270x1, cm401x1, yj19x1,
                    // Tactical AGMs
                    kh38ml1, kh38mt1, kh38mt2, kh38mt3, kh29t1, kh25ml1, kh25ml2, kh25ml3,
                    as30l1, delilah1, brim3, pgm500x1, pgm2000x1, agm130x1, agm62x1,
                    // SDBs & Guided Bombs & Heavy Penetrators
                    gbu39x2, gbu39x3, gbu39x4, gbu53x2, gbu53x3, gbu53x4, spice250x2, spice250x3, spice250x4,
                    gbu12x1, gbu12x2, gbu54x1, gbu54x2, gbu54x3, gbu62x1, gbu62x2, gbu62x3,
                    aasm1, aasm2, aasm3, ls6250x1, ls6250x2, ls6250x3, gb250x1,
                    ls6500x1, gb500x1, kab500l1, kab500l2, kab500k1, kab500k2, grom2x1, spice1000,
                    gbu24x1, gbu64x1, kab1500x1, upab1500, spice2000 })
                    AddTo(ref erogeAdded, sRoot, ref aRoot, m);

                // ---- Set 3: Mid-Inner Wing Pylons — Medium-Heavy Multirole ----
                foreach (var m in new[] {
                    irist1, irist2, irist3, aim9x1, aim9x2, aim9x3, pl10x1, pl10x2, pl10x3,
                    aim132x1, aim132x2, aim132x3, py5x1, py5x2, py5x3, aam3x1, aam3x2, aam3x3, r73x1, r73x2, r73x3,
                    aim120d1, aim120d2, aim120c1, aim120c2, pl15x1, pl15x2, pl16x1, pl16x2,
                    r771x1, r771x2, mica1, mica2, derby1, derby2, aam4x1, aam4x2, pl12a1, pl12a2,
                    pl17x1, aim174bx1,
                    agm88g1, agm88g2, agm88c1, agm88c2, yj91x1, kh31p1, ld10x1, ld10x2,
                    cm102x1, cm102x2, as37x1, as37x2, kh58x1, kh58x2, agm122x1, agm122x2,
                    agm158x1, agm84hx1, stratus1, rbs15x1, yj15ex1, yj18ex1,
                    asm2x1, asm3x1, kh35u1, kh59mk2, kd88x1, gb6ax1, gb6bx1, agm154x1,
                    kh38ml1, kh38mt1, kh38mt2, kh38mt3, kh29t1, kh25ml1, kh25ml2, kh25ml3,
                    as30l1, delilah1, brim3, pgm500x1, pgm2000x1, agm130x1, agm62x1,
                    gbu39x2, gbu39x3, gbu39x4, gbu53x2, gbu53x3, gbu53x4, spice250x2, spice250x3, spice250x4,
                    gbu12x1, gbu12x2, gbu54x1, gbu54x2, gbu54x3, gbu62x1, gbu62x2, gbu62x3,
                    aasm1, aasm2, aasm3, ls6250x1, ls6250x2, ls6250x3, gb250x1,
                    ls6500x1, gb500x1, kab500l1, kab500l2, kab500k1, kab500k2, grom2x1, spice1000,
                    gbu24x1, gbu64x1, agr18x21, agr24x12 })
                    AddTo(ref erogeAdded, sMidIn, ref aMidIn, m);

                // ---- Set 4: Mid-Outer Wing Pylons — Medium A2A + Light-Med A2G ----
                foreach (var m in new[] {
                    irist1, irist2, aim9x1, aim9x2, pl10x1, pl10x2, aim132x1, aim132x2,
                    py5x1, py5x2, aam3x1, aam3x2, r73x1, r73x2,
                    aim120d1, aim120d2, aim120c1, aim120c2, pl15x1, pl15x2, pl16x1, pl16x2,
                    r771x1, r771x2, mica1, mica2, derby1, derby2, aam4x1, aam4x2, pl12a1, pl12a2,
                    agm88g1, agm88c1, ld10x1, cm102x1, agm122x1, agm122x2,
                    delilah1, brim3, kh25ml1, pgm500x1,
                    gbu39x1, gbu39x2, gbu39x3, gbu53x1, gbu53x2, gbu53x3, spice250x1, spice250x2, spice250x3,
                    gbu12x1, gbu12x2, gbu54x1, gbu54x2, gbu62x1, gbu62x2, aasm1, aasm2, ls6250x1, ls6250x2, gb250x1,
                    agr18x7, agr24x4 })
                    AddTo(ref erogeAdded, sMidOt, ref aMidOt, m);

                // ---- Set 5: Outer Wingtip Pylons — Single IR AAMs + Approved Compact BVR (MICA/Derby/120C/D) + Sidearm ----
                foreach (var m in new[] {
                    irist1, aim9x1, pl10x1, aim132x1, py5x1, aam3x1, r73x1,
                    mica1, derby1, aim120c1, aim120d1,
                    agm122x1 })
                    AddTo(ref erogeAdded, sTip, ref aTip, m);
            }

            int totalAdded = aBelly + aRoot + aMidIn + aMidOt + aTip;
            if (isPrefabPass)
            {
                _lastWeaponPackEncCount = curEncCount;
                if (totalAdded > 0 || _lastWeaponPackTotalAdded < 0)
                {
                    _lastWeaponPackTotalAdded = totalAdded;
                    Log.LogInfo(
                        $"[KF21WeaponPacks] Synced (Aryx={(hasAryx ? "ON" : "off")} +{aryxAdded}, Eroge={(hasEroge ? "ON" : "off")} +{erogeAdded}) -> " +
                        $"Belly+{aBelly} ({sBelly.weaponOptions.Count}), Root+{aRoot} ({sRoot.weaponOptions.Count}), " +
                        $"MidIn+{aMidIn} ({sMidIn.weaponOptions.Count}), MidOut+{aMidOt} ({sMidOt.weaponOptions.Count}), " +
                        $"Tip+{aTip} ({sTip.weaponOptions.Count}).");
                }
            }
        }

        private static readonly Dictionary<int, Texture2D> _repairedDmgTexCache = new Dictionary<int, Texture2D>();

        internal static Texture2D RepairDmgTextureAlpha(Texture2D src)
        {
            if (src == null) return null;
            int id = src.GetInstanceID();
            if (_repairedDmgTexCache.TryGetValue(id, out var cached) && cached != null)
                return cached;

            try
            {
                int w = src.width, h = src.height;
                if (w <= 0 || h <= 0) return src;
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var prev = RenderTexture.active;
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: true, linear: false);
                tex.name = src.name + "_AlphaFixed";
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);

                var px = tex.GetPixels32();
                long sumA = 0;
                for (int i = 0; i < px.Length; i++) sumA += px[i].a;
                float meanA = (float)sumA / (px.Length * 255f);

                if (meanA < 0.45f)
                {
                    // Source _Dmg.png had inverted alpha (0.14 intact / 1.00 blast spots).
                    // Invert into authentic vanilla KR-67 polarity: 0.95 solid skin, 0.17..0.28 ONLY on bullet/flak holes!
                    for (int i = 0; i < px.Length; i++)
                    {
                        float oldA = px[i].a / 255f;
                        float newA = Mathf.Clamp(0.95f - Mathf.Max(0f, oldA - 0.14f) * 0.92f, 0.17f, 0.95f);
                        px[i].a = (byte)Mathf.RoundToInt(newA * 255f);
                    }
                    tex.SetPixels32(px);
                    tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
                    _repairedDmgTexCache[id] = tex;
                    Log.LogInfo($"[KF21Skin] Repaired inverted alpha on '{src.name}' (meanA {meanA:F2} -> vanilla KR-67 solid/hole polarity)!");
                    return tex;
                }

                // Already valid high-alpha texture: discard temporary copy and cache original
                UnityEngine.Object.Destroy(tex);
                _repairedDmgTexCache[id] = src;
                return src;
            }
            catch (Exception ex)
            {
                Log.LogWarning($"[KF21Skin] RepairDmgTextureAlpha skipped for '{src.name}': {ex.Message}");
                return src;
            }
        }

        private static void SyncAudioSource(AudioSource dst, AudioSource src)
        {
            if (dst == null || src == null) return;
            bool wasPlaying = dst.isPlaying;
            if (src.clip != null) dst.clip = src.clip;
            dst.outputAudioMixerGroup = src.outputAudioMixerGroup;
            // CRITICAL: Preserve src.playOnAwake! Vanilla KR-67 engine sources rely on playOnAwake=true + volume=0
            // modulated continuously per frame; forcing playOnAwake=false permanently silences them!
            dst.playOnAwake = src.playOnAwake;
            dst.loop = src.loop;
            dst.volume = src.volume;
            dst.pitch = src.pitch;
            dst.priority = src.priority;
            dst.spatialBlend = src.spatialBlend;
            dst.spread = src.spread;
            dst.dopplerLevel = src.dopplerLevel;
            dst.reverbZoneMix = src.reverbZoneMix;
            dst.minDistance = src.minDistance;
            dst.maxDistance = src.maxDistance;
            dst.rolloffMode = src.rolloffMode;
            dst.bypassEffects = src.bypassEffects;
            dst.bypassListenerEffects = src.bypassListenerEffects;
            dst.bypassReverbZones = src.bypassReverbZones;
            dst.mute = src.mute;
            dst.enabled = src.enabled;
            // Only copy CustomRolloff when src genuinely uses a valid custom rolloff curve;
            // NEVER overwrite SpatialBlend/Spread/ReverbZoneMix custom curves (corrupts Unity 6 spatialization)!
            try
            {
                if (src.rolloffMode == AudioRolloffMode.Custom)
                {
                    var rolloff = src.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
                    if (rolloff != null && rolloff.length >= 2)
                        dst.SetCustomCurve(AudioSourceCurveType.CustomRolloff, rolloff);
                }
            }
            catch { }
            if (wasPlaying && dst.clip != null && !dst.isPlaying)
                dst.Play();
        }

        private static AudioSource CloneAudioSource(GameObject target, GameObject srcRoot, AudioSource src, string childName)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(target.transform, false);
            if (srcRoot != null)
                go.transform.localPosition = srcRoot.transform.InverseTransformPoint(src.transform.position);
            else
                go.transform.localPosition = Vector3.zero;
            var dst = go.AddComponent<AudioSource>();
            SyncAudioSource(dst, src);
            return dst;
        }

        internal static T GetField<T>(object obj, string name)
        {
            if (obj == null) return default;
            var t = obj.GetType();
            while (t != null)
            {
                var fi = t.GetField(name, BF);
                if (fi != null)
                {
                    var v = fi.GetValue(obj);
                    if (v is T tv) return tv;
                    return default;
                }
                t = t.BaseType;
            }
            return default;
        }

        internal static void SetField(object obj, string name, object val)
        {
            if (obj == null) return;
            var t = obj.GetType();
            while (t != null)
            {
                var fi = t.GetField(name, BF);
                if (fi != null) { fi.SetValue(obj, val); return; }
                t = t.BaseType;
            }
        }

        private static void CopyField(object dst, object src, string name)
        {
            if (dst == null || src == null) return;
            var t = src.GetType();
            FieldInfo fi = null;
            while (t != null && fi == null) { fi = t.GetField(name, BF); t = t.BaseType; }
            if (fi == null) return;
            SetField(dst, name, fi.GetValue(src));
        }

        // =====================================================================
        // Harmony Patches
        // =====================================================================
        private static class Patches
        {
            [HarmonyPatch(typeof(Encyclopedia), "AfterLoad", new Type[0])]
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void OnEncyclopediaAfterLoad() => EnsurePatched();

            [HarmonyPatch(typeof(AircraftSelectionButton), "Initialize")]
            [HarmonyPrefix]
            private static void OnSelectionButtonInit() => EnsurePatched();

            [HarmonyPatch(typeof(AircraftSelectionMenu), nameof(AircraftSelectionMenu.SetSelectedType))]
            [HarmonyPrefix]
            private static void OnSelectAircraft(AircraftDefinition definition)
            {
                if (definition != null && definition.jsonKey == AircraftKey) EnsurePatched();
            }

            [HarmonyPatch(typeof(LoadoutSelector), nameof(LoadoutSelector.AssignAircraft))]
            [HarmonyPrefix]
            private static void OnLoadoutAssign(Aircraft aircraft)
            {
                if (aircraft != null && aircraft.definition != null && aircraft.definition.jsonKey == AircraftKey)
                    EnsurePatched(aircraft);
            }

            [HarmonyPatch(typeof(CockpitWarningLights), "Update")]
            [HarmonyPrefix]
            private static bool OnCockpitWarningLightsUpdate(CockpitWarningLights __instance)
            {
                if (__instance == null) return false;
                var ac = GetField<Aircraft>(__instance, "aircraft") ?? __instance.GetComponentInParent<Aircraft>();
                if (ac != null && ac.definition != null && ac.definition.jsonKey == AircraftKey)
                {
                    __instance.enabled = false;
                    return false; // Zero NREs/frame on KF-21!
                }
                return true;
            }

            [HarmonyPatch(typeof(PylonIndicator), "OnDestroy")]
            [HarmonyPrefix]
            private static bool OnPylonIndicatorDestroy(PylonIndicator __instance)
            {
                if (__instance == null) return false;
                var attached = GetField<Aircraft>(__instance, "attachedAircraft");
                if (attached == null || attached.weaponManager == null) return false; // Prevents NRE on unparented cockpit / scene unload!
                if (attached.definition != null && attached.definition.jsonKey == AircraftKey)
                    return false;
                var ac = __instance.GetComponentInParent<Aircraft>();
                if (ac != null && ac.definition != null && ac.definition.jsonKey == AircraftKey)
                    return false;
                return true;
            }

            // Optional Naval Arresting TailHook sparks & stowed-state protection:
            // TailHook.FixedUpdate runs Physics.Linecast(hinge -> hookEnd) whenever enabled; if stowed or parked
            // in the hangar, suppress any self-fuselage linecast and immediately disable until actually deployed!
            [HarmonyPatch(typeof(TailHook), "FixedUpdate")]
            [HarmonyPrefix]
            private static bool OnTailHookFixedUpdate(TailHook __instance)
            {
                try
                {
                    if (__instance == null) return true;
                    var ac = GetField<Aircraft>(__instance, "aircraft");
                    if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return true;

                    bool hooked = GetField<bool>(__instance, "hooked");
                    bool deployed = GetField<bool>(__instance, "deployed");
                    float amt = GetField<float>(__instance, "deployedAmount");

                    // Never stay active/sparking while stowed (prevents negative deployedAmount infinite spark loop!)
                    if (!hooked && !deployed && amt <= 0.005f)
                    {
                        SetField(__instance, "deployedAmount", 0f);
                        var hookTr = GetField<Transform>(__instance, "hook");
                        if (hookTr != null)
                            hookTr.localEulerAngles = new Vector3(GetField<float>(__instance, "stowedAngle"), 0f, 0f);
                        __instance.enabled = false;
                        return false;
                    }
                    // Clamp negative deployedAmount if any transient contact occurred
                    if (amt < 0f) SetField(__instance, "deployedAmount", 0f);
                }
                catch { }
                return true;
            }

            [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.ThrowSparks))]
            [HarmonyPrefix]
            private static bool OnAircraftThrowSparks(Aircraft __instance)
            {
                try
                {
                    if (__instance != null && __instance.definition != null && __instance.definition.jsonKey == AircraftKey)
                    {
                        // Block spurious stationary hangar / high-altitude self-collider sparks (keep real landing/deck sparks!)
                        if (__instance.speed < 3.0f || __instance.radarAlt > 12.0f)
                            return false;
                    }
                }
                catch { }
                return true;
            }

            // Built-in/Optional Naval Arresting TailHook reporting for Hyperion (FleetCarrier1) ski-jump carrier ops:
            // Enables carrier landing HUD guidance, AI carrier landings, and arresting cable capture without consuming a weapon slot!
            [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.HasTailHook))]
            [HarmonyPostfix]
            private static void OnHasTailHook(WeaponManager __instance, ref bool __result)
            {
                if (__result || __instance == null) return;
                var ac = GetField<Aircraft>(__instance, "aircraft");
                if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return;
                var dmg = ac.GetComponent<KF21DamageModelSync>();
                if (dmg != null && dmg.TailBroken) return;
                if (ac.GetComponentInChildren<TailHook>(true) != null) { __result = true; return; }
                if (ac.partLookup != null)
                {
                    for (int i = 0; i < ac.partLookup.Count; i++)
                    {
                        var up = ac.partLookup[i];
                        if (up != null && !up.IsDetached() && up.GetComponentInChildren<TailHook>(true) != null)
                        { __result = true; return; }
                    }
                }
            }

            // Carrier Hangar Guard (runs AFTER Blueprinter OpAddAircraftToHangars!):
            // Guarantees KF-21 NEVER spawns on Hyperion's helicopter pad (FleetCarrier1/hangar_F)
            // and ALWAYS matches vanilla KR-67 (Multirole1) fighter bays (hangar_R1/R2/R3)!
            [HarmonyPatch(typeof(Hangar), "Awake")]
            [HarmonyPostfix]
            private static void OnHangarAwake(Hangar __instance)
            {
                try
                {
                    if (__instance == null || __instance.GetComponentInParent<Ship>() == null) return;
                    var enc = Encyclopedia.i;
                    if (enc == null || enc.aircraft == null) return;
                    AircraftDefinition kfDef = null, krDef = null;
                    for (int i = 0; i < enc.aircraft.Count; i++)
                    {
                        var d = enc.aircraft[i];
                        if (d == null) continue;
                        if (d.jsonKey == AircraftKey) kfDef = d;
                        else if (d.jsonKey == "Multirole1") krDef = d;
                    }
                    if (kfDef == null || krDef == null) return;

                    var arr = GetField<AircraftDefinition[]>(__instance, "availableAircraft");
                    if (arr == null) return;
                    var list = new List<AircraftDefinition>(arr);
                    bool allowsKr = list.Contains(krDef);
                    bool hasKf = list.Contains(kfDef);
                    if (allowsKr && !hasKf)
                    {
                        list.Add(kfDef);
                        SetField(__instance, "availableAircraft", list.ToArray());
                        Log.LogInfo($"[KF21Hangar] Runtime Awake: added KF21_Boramae to carrier bay {__instance.gameObject.name}.");
                    }
                    else if (!allowsKr && hasKf)
                    {
                        list.RemoveAll(d => d == kfDef);
                        SetField(__instance, "availableAircraft", list.ToArray());
                        Log.LogInfo($"[KF21Hangar] Runtime Awake: blocked KF21_Boramae from carrier helipad {__instance.gameObject.name}!");
                    }
                }
                catch { }
            }

            [HarmonyPatch(typeof(Hangar), nameof(Hangar.CanSpawnAircraft))]
            [HarmonyPostfix]
            private static void OnHangarCanSpawnAircraft(Hangar __instance, AircraftDefinition definition, ref bool __result)
            {
                if (!__result || __instance == null || definition == null || definition.jsonKey != AircraftKey) return;
                if (__instance.GetComponentInParent<Ship>() == null) return;
                // Hard block any carrier helipad (e.g. FleetCarrier1/hangar_F) where vanilla KR-67 is not allowed!
                var arr = GetField<AircraftDefinition[]>(__instance, "availableAircraft");
                if (arr != null)
                {
                    bool allowsKr = false;
                    for (int i = 0; i < arr.Length; i++)
                        if (arr[i] != null && arr[i].jsonKey == "Multirole1") { allowsKr = true; break; }
                    if (!allowsKr)
                        __result = false;
                }
            }

            [HarmonyPatch(typeof(Hangar), "SpawnAircraft")]
            [HarmonyPrefix]
            private static void OnHangarSpawnAircraft(Hangar __instance, AircraftDefinition definition)
            {
                if (__instance != null && definition != null && definition.jsonKey == AircraftKey)
                {
                    var ship = __instance.GetComponentInParent<Ship>();
                    if (ship != null)
                        Log.LogInfo($"[KF21Hangar] Spawning KF21_Boramae on {ship.gameObject.name}/{__instance.gameObject.name}!");
                }
            }

            [HarmonyPatch(typeof(Aircraft), "Awake")]
            [HarmonyPrefix]
            private static void OnAircraftAwake(Aircraft __instance)
            {
                if (__instance == null || __instance.definition == null || __instance.definition.jsonKey != AircraftKey) return;
                EnsurePatched(__instance);
                if (__instance.GetComponent<KF21VisualAnimSync>() == null)
                    __instance.gameObject.AddComponent<KF21VisualAnimSync>();
                if (__instance.GetComponent<KF21DamageModelSync>() == null)
                    __instance.gameObject.AddComponent<KF21DamageModelSync>();
                if (__instance.GetComponent<KF21AceCombatAirflowFX>() == null)
                    __instance.gameObject.AddComponent<KF21AceCombatAirflowFX>();
                if (__instance.GetComponent<KF21DropTankController>() == null)
                    __instance.gameObject.AddComponent<KF21DropTankController>();
                if (__instance.GetComponent<KF21BellyEjectorController>() == null)
                    __instance.gameObject.AddComponent<KF21BellyEjectorController>();
            }

            // 1. HIGH-AoA STRUCTURAL PROTECTION (PRISTINE FLIGHT ONLY):
            //    Skip false-positive elastic-flex snaps ONLY on untouched pristine parts (hitPoints >= 95).
            //    The moment a part takes ANY missile/gun/blast hit (hitPoints < 95) or is near ground,
            //    100% native Nuclear Option CheckAttachment() breakup runs unrestricted!
            [HarmonyPatch(typeof(AeroPart), "CheckAttachment")]
            [HarmonyPrefix]
            private static bool OnAeroPartCheckAttachment(AeroPart __instance)
            {
                if (__instance == null) return true;
                var ac = __instance.parentUnit as Aircraft;
                if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return true;
                if (ac.disabled || ac.radarAlt <= 5.0f) return true; // Authentic ground crash disintegration!
                if (__instance.hitPoints < 95f) return true;         // ANY combat damage -> 100% authentic missile/gun breakup!
                return false;
            }

            // Keep PhysX solverIterations at 16 (<20 so FixedJoint never flips to HingeJoint)
            // without over-stiffening cockpit.rb into high-altitude 1-frame impulse spikes!
            [HarmonyPatch(typeof(AeroPart), "CreateJoints")]
            [HarmonyPostfix]
            private static void OnAeroPartCreateJoints(AeroPart __instance)
            {
                if (__instance == null || __instance.rb == null) return;
                var ac = __instance.parentUnit as Aircraft;
                if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return;
                if (__instance.rb.solverIterations < 16) __instance.rb.solverIterations = 16;
                if (__instance.rb.solverVelocityIterations < 4) __instance.rb.solverVelocityIterations = 4;
            }

            // 1a. AIRBORNE SELF-COLLISION IMPACT PROTECTION:
            //     Blueprinter's unresolved Metal PhysicsMaterial can cause adjacent flexing wing/gear/pylon
            //     colliders on the same aircraft to trigger AeroPart.OnCollisionEnter impact damage mid-flight!
            //     Block same-aircraft self-collisions while intact & airborne; ground crashes, enemy aircraft
            //     collisions, and all weapon/combat damage remain 100% authentic!
            [HarmonyPatch(typeof(AeroPart), "OnCollisionEnter")]
            [HarmonyPrefix]
            private static bool OnAeroPartCollisionEnter(AeroPart __instance, Collision collision)
            {
                if (__instance == null || collision == null) return true;
                var ac = __instance.parentUnit as Aircraft;
                if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return true;
                if (ac.disabled || ac.radarAlt <= 5.0f) return true;
                var otherCol = collision.collider;
                if (otherCol != null)
                {
                    if (otherCol.transform.root == ac.transform.root) return false;
                    var otherPart = otherCol.GetComponentInParent<UnitPart>();
                    if (otherPart != null && otherPart.parentUnit == ac) return false;
                }
                return true;
            }

            // 1a2. SPEED-SCHEDULED NOSEWHEEL STEERING (NWS HIGH/LOW GAIN):
            //      Prevents 45 deg nosewheel lock at high taxi/takeoff speeds (15-70 m/s) from generating
            //      excessive lateral tire roll torque that tips the 11.8t KF-21 up onto one main wheel!
            [HarmonyPatch(typeof(LandingGear), "FixedUpdate")]
            [HarmonyPrefix]
            private static void OnLandingGearFixedUpdate(LandingGear __instance)
            {
                if (__instance == null) return;
                if (!GetField<bool>(__instance, "steering")) return;
                var ac = GetField<Aircraft>(__instance, "aircraft");
                if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return;
                float gSpd = Mathf.Abs(GetField<float>(__instance, "groundSpeed"));
                float spd = Mathf.Max(gSpd, ac.speed);
                // 0-8 m/s (hangar taxi): 36 deg | 8-22 m/s (fast taxi): 36 -> 11 deg | 22-65 m/s (takeoff roll): 11 -> 3.5 deg
                float targetLock = (spd <= 22f)
                    ? Mathf.Lerp(36.0f, 11.0f, Mathf.InverseLerp(8.0f, 22.0f, spd))
                    : Mathf.Lerp(11.0f, 3.5f,  Mathf.InverseLerp(22.0f, 65.0f, spd));
                SetField(__instance, "steeringLock", targetLock);
                SetField(__instance, "steeringSpeed", 75.0f);
            }

            // 1b. HIGH-ALTITUDE (>10,000m) PHYSX G-SPIKE PILOT INSTANT-DEATH PROTECTION:
            //     Blocks ONLY fake 1-tick thin-air physics G-spikes on an intact, undamaged jet;
            //     allows ALL authentic missile blast shocks (>40G), cockpit hits (<90 HP), and ground crashes!
            [HarmonyPatch(typeof(Pilot), "TakeGForceDamage")]
            [HarmonyPrefix]
            private static bool OnPilotTakeGForceDamage(Pilot __instance, float sqrGForces)
            {
                if (__instance == null) return true;
                var ac = __instance.aircraft;
                if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return true;
                if (ac.disabled || ac.radarAlt <= 8.0f) return true;   // Authentic ground crash kill!
                if (sqrGForces >= 1600f) return true;                   // >=40G real explosion/missile blast shock!
                var up = GetField<UnitPart>(__instance, "unitPart");
                if (up != null && up.hitPoints < 90f) return true;      // Authentic combat cockpit hit!
                return false;
            }

            // 1b-2. Progressive battle-damage skin sync + realistic structural joint weakening under combat hits!
            [HarmonyPatch(typeof(UnitPart), "ApplyDamage")]
            [HarmonyPostfix]
            private static void OnUnitPartApplyDamage(UnitPart __instance)
            {
                if (__instance == null || __instance.parentUnit == null) return;
                var ac = __instance.parentUnit as Aircraft;
                if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return;
                ac.GetComponent<KF21DamageModelSync>()?.SyncPartHitPoints(__instance, __instance.hitPoints);

                // Weaken live PhysX joints to authentic vanilla combat breakup ceiling as soon as a part
                // takes real missile/cannon damage (<92 HP), while keeping undamaged 100 HP heavy-load wings rock-solid!
                if (__instance is AeroPart ap && __instance.hitPoints < 92f)
                {
                    var joints = GetField<PartJoint[]>(ap, "joints");
                    if (joints != null)
                    {
                        float hpFrac = Mathf.Clamp(__instance.hitPoints / 100f, 0.04f, 1.0f);
                        float mult = hpFrac * hpFrac; // quadratic structural weakening under battle damage
                        float combatCap = 480000f * mult; // ~235kN @70HP, 120kN @50HP, 43kN @30HP -> crisp missile breakup!
                        for (int ji = 0; ji < joints.Length; ji++)
                        {
                            object pj = joints[ji];
                            if (pj == null) continue;
                            var uj = GetField<Joint>(pj, "joint");
                            if (uj == null) continue;
                            uj.breakForce  = Mathf.Min(uj.breakForce,  combatCap);
                            uj.breakTorque = Mathf.Min(uj.breakTorque, combatCap);
                        }
                    }
                }
            }

            // 1c. KF-21 DEDICATED DIGITAL FLCS (C* / 10.0G Nz + AoA HYBRID LAW + 1G AUTO-TRIM + POST-STALL ASSIST-OFF):
            //     Replaces vanilla's laggy pure-integrator FlyByWire.Filter cleanly for KF21_Boramae ONLY:
            //     - Flight Assist ON:
            //       * 1G / Zero-Pitch-Rate Hands-Off Auto-Trim (flies dead-straight level, climb, dive, or inverted!)
            //       * True 10.0G (+10G / -3.5G) Nz Closed-Loop Command + 18 G/s G-Onset Rate Limiter (eliminates
            //         15-20G transient spikes & multi-body PhysX FixedJoint shock!)
            //       * All-Speed / All-Altitude AoA Envelope Protection (25 deg subsonic -> 15.5 deg Mach 1.8)
            //       * Dynamic-Pressure (q) Gain-Scheduled PD Feed-Forward + Slow Anti-Windup Trim Integrator
            //       * Mach/AoA-Scheduled Roll Rate + Clean ARI + True-Airmass Departure Damper (ZERO wind drift!)
            //     - Flight Assist OFF:
            //       * Unlocks full Post-Stall / Cobra / High-AoA Aerobatics (no 10G cap, no 25 deg AoA wall!)
            //         with light, crisp aerodynamic rate damping for clean Cobra recovery!
            private sealed class FlcsState
            {
                public bool Initialized;
                public bool WasAssistOn = true;
                public bool OnRunway;
                public bool HasRunwayTrack;
                public float RunwayTrackHdg;
                public Vector3 PrevVelW;
                public float MeasNz = 1.0f;
                public float CmdNz = 1.0f;
                public float PitchTrim;
                public float RollTrim;
                public float FiltPitchRate;
                public float FiltRollRate;
                public float FiltPitchAccel;
                public float FiltRollAccel;
                public float SmoothPitchOut;
                public float SmoothRollOut;
                public float SmoothYawOut;
                public float LastElevCmd;
                public float LastSeenTime;
            }

            private static readonly Dictionary<int, FlcsState> _flcsStates = new Dictionary<int, FlcsState>();

            private static float ShapeStick(float raw, float deadzone)
            {
                float a = Mathf.Abs(raw);
                if (a <= deadzone) return 0f;
                float t = Mathf.Clamp01((a - deadzone) / (1.0f - deadzone));
                return Mathf.Sign(raw) * (0.78f * t + 0.22f * t * t);
            }

            private static bool IsFiniteVec(Vector3 v)
            {
                return !float.IsNaN(v.x) && !float.IsInfinity(v.x)
                    && !float.IsNaN(v.y) && !float.IsInfinity(v.y)
                    && !float.IsNaN(v.z) && !float.IsInfinity(v.z);
            }

            private static void ApplyUniformSpinDamp(Aircraft aircraft, Quaternion rot, Vector3 localW, Vector3 targetLocalW)
            {
                Vector3 deltaWorldW = rot * (targetLocalW - localW);
                if (!IsFiniteVec(deltaWorldW)) return;
                aircraft.rb.angularVelocity += deltaWorldW;
                if (aircraft.partLookup != null)
                {
                    for (int i = 0; i < aircraft.partLookup.Count; i++)
                    {
                        var up = aircraft.partLookup[i];
                        if (up == null || up.rb == null || up.rb == aircraft.rb || up.IsDetached()) continue;
                        if (!IsFiniteVec(up.rb.angularVelocity)) continue;
                        up.rb.angularVelocity += deltaWorldW;
                    }
                }
            }

            [HarmonyPatch(typeof(ControlsFilter.FlyByWire), "Filter")]
            [HarmonyPrefix]
            private static bool OnFlyByWireFilter(
                ControlsFilter.FlyByWire __instance,
                Aircraft aircraft,
                ControlInputs inputs,
                Vector3 localAngularVelocity,
                bool stabilityAssist)
            {
                try
                {
                    if (__instance == null || aircraft == null || inputs == null) return true;
                    if (aircraft.definition == null || aircraft.definition.jsonKey != AircraftKey) return true;
                    if (aircraft.disabled || aircraft.rb == null) return true;
                    // Let AI-controlled KF-21s use native AI-calibrated FBW (already upgraded with balanced PhysThrust,
                    // yawWeathervaning=0, inputSmoothing=0 & 1.18x twin tails) for rock-solid AI carrier ops & dogfighting!
                    bool isPlayerAc = (aircraft.Player != null) || (CombatHUD.i != null && CombatHUD.i.aircraft == aircraft);
                    if (!isPlayerAc) return true;

                    float dt = Mathf.Max(Time.fixedDeltaTime, 0.005f);
                    int acId = aircraft.GetInstanceID();
                    if (!_flcsStates.TryGetValue(acId, out var st))
                    {
                        if (_flcsStates.Count > 24)
                        {
                            float now = Time.time;
                            var stale = new List<int>();
                            foreach (var kv in _flcsStates)
                                if (now - kv.Value.LastSeenTime > 15f) stale.Add(kv.Key);
                            foreach (var k in stale) _flcsStates.Remove(k);
                        }
                        st = new FlcsState();
                        _flcsStates[acId] = st;
                    }
                    st.LastSeenTime = Time.time;

                    // Respect AutoHover (matches vanilla FlyByWire line 002)
                    if (!stabilityAssist && aircraft.IsAutoHoverEnabled())
                        stabilityAssist = true;

                    float lockFactor = GetField<float>(__instance, "lockFactor");
                    float rawPitch = Mathf.Clamp(inputs.pitch, -1f, 1f) * lockFactor;
                    float rawYaw   = Mathf.Clamp(inputs.yaw,   -1f, 1f) * lockFactor;
                    float rawRoll  = Mathf.Clamp(inputs.roll,  -1f, 1f) * lockFactor;
                    SetField(__instance, "rawInputs", new Vector3(rawPitch, rawYaw, rawRoll));

                    // Aviation-sign local rates & kinematics (+X right, +Y up, +Z forward):
                    // Nose-up pitch => localAngularVelocity.x < 0 => pitchRateUp > 0; inputs.pitch < 0 => stickPull > 0
                    // Right roll    => localAngularVelocity.z < 0 => rollRateRight > 0; inputs.roll > 0 => stickRoll > 0
                    // Right yaw     => localAngularVelocity.y > 0 => yawRateRight > 0; inputs.yaw > 0 => stickYaw > 0
                    float stickPull = ShapeStick(-rawPitch, 0.015f);
                    float stickRoll = ShapeStick( rawRoll,  0.015f);
                    float stickYaw  = ShapeStick( rawYaw,   0.020f);

                    float pitchRateUp   = -localAngularVelocity.x;
                    float rollRateRight = -localAngularVelocity.z;
                    float yawRateRight  =  localAngularVelocity.y;

                    Quaternion rot = aircraft.transform.rotation;
                    Vector3 velW = aircraft.rb.linearVelocity;
                    Vector3 windW = GetField<Vector3>(aircraft, "windVelocity");
                    Vector3 airVelW = velW - windW;
                    float airSpd = Mathf.Max(airVelW.magnitude, 1.0f);
                    float rho = Mathf.Max(aircraft.airDensity, 0.08f);
                    float q = 0.5f * rho * airSpd * airSpd;
                    float qRef = 15680f; // 0.5 * 1.225 * 160^2 (corner speed dynamic pressure)
                    // Floor 0.045f (was 0.14f!) keeps dynamic-pressure gain scheduling accurate all the way to
                    // Mach 1.9 at sea level (q ~ 220 kPa -> qScale ~ 0.071), eliminating Mach 1.3 servo flutter!
                    float qScale = Mathf.Clamp(qRef / Mathf.Max(q, 2400f), 0.045f, 1.85f);

                    Vector3 localAirVel = Quaternion.Inverse(rot) * airVelW;
                    float aoaDeg  = Mathf.Atan2(-localAirVel.y, localAirVel.z) * Mathf.Rad2Deg;
                    float betaDeg = Mathf.Atan2( localAirVel.x, Mathf.Max(localAirVel.z, 10.0f)) * Mathf.Rad2Deg;
                    float altM = Mathf.Max(0f, aircraft.transform.position.GlobalY());
                    float sos = Mathf.Max(290.0f, 340.0f - 0.005f * altM);
                    float mach = airSpd / sos;
                    float upY = Mathf.Clamp(aircraft.transform.up.y, -1.0f, 1.0f);

                    // Update smoothed measured felt normal load factor Nz & low-pass filtered rates/accelerations
                    // (eliminates 15-25 Hz PhysX joint / servo-elastic flutter at Mach 1.2-1.8!)
                    bool slowMoOrTinyDt = Time.timeScale < 0.25f || Time.fixedDeltaTime < 0.004f || !IsFiniteVec(velW);
                    if (!st.Initialized || slowMoOrTinyDt)
                    {
                        bool firstInit = !st.Initialized;
                        st.Initialized = true;
                        if (IsFiniteVec(velW)) st.PrevVelW = velW;
                        else velW = Vector3.zero;
                        if (firstInit) { st.MeasNz = upY; st.CmdNz = upY; }
                        else st.MeasNz = Mathf.Clamp(st.MeasNz, -6f, 12f);
                        st.FiltPitchRate = pitchRateUp;
                        st.FiltRollRate  = rollRateRight;
                        st.FiltPitchAccel = 0f;
                        st.FiltRollAccel  = 0f;
                    }
                    else
                    {
                        Vector3 aFelt = (velW - st.PrevVelW) / dt - Physics.gravity;
                        float instNz = Vector3.Dot(aFelt, aircraft.transform.up) / 9.81f;
                        if (!float.IsNaN(instNz) && !float.IsInfinity(instNz))
                            st.MeasNz = Mathf.Lerp(st.MeasNz, Mathf.Clamp(instNz, -12f, 22f), dt / (0.065f + dt));
                        st.PrevVelW = velW;

                        float prevPR = st.FiltPitchRate;
                        float prevRR = st.FiltRollRate;
                        float rAlpha = dt / (0.030f + dt);
                        st.FiltPitchRate = Mathf.Lerp(st.FiltPitchRate, pitchRateUp, rAlpha);
                        st.FiltRollRate  = Mathf.Lerp(st.FiltRollRate,  rollRateRight, rAlpha);
                        float rawPA = Mathf.Clamp((st.FiltPitchRate - prevPR) / dt, -15f, 15f);
                        float rawRA = Mathf.Clamp((st.FiltRollRate  - prevRR) / dt, -25f, 25f);
                        float aAlpha = dt / (0.075f + dt);
                        st.FiltPitchAccel = Mathf.Lerp(st.FiltPitchAccel, rawPA, aAlpha);
                        st.FiltRollAccel  = Mathf.Lerp(st.FiltRollAccel,  rawRA, aAlpha);
                    }

                    // Update vanilla telemetry fields for HUD/debug compatibility
                    float remapFactor = 1.0f / Mathf.Max(q / qRef, 1.0f);
                    SetField(__instance, "remapFactor", remapFactor);
                    SetField(__instance, "pitchAngVel", localAngularVelocity.x);

                    // --- MODE 0: GROUND ROLL / TAKEOFF ROTATION (with clean hysteresis for Hyperion ski-jump & go-arounds!) ---
                    LandingGear noseGear = GetField<LandingGear>(__instance, "noseGear");
                    bool noseOnGround = (noseGear != null && noseGear.WeightOnWheel(0.05f));
                    if (!aircraft.gearDeployed) st.OnRunway = false;
                    else if (noseOnGround || (aircraft.radarAlt < 1.3f && airSpd < 72f)) st.OnRunway = true;
                    else if (!noseOnGround && (aircraft.radarAlt > 2.2f || airSpd > 78f)) st.OnRunway = false;
                    if (st.OnRunway)
                    {
                        float bleed = Mathf.Exp(-3.5f * dt);
                        st.PitchTrim *= bleed;
                        st.RollTrim  *= bleed;
                        st.CmdNz = upY;
                        // Smooth tail-strike-free takeoff rotation
                        float rotCmd = stickPull;
                        if (pitchRateUp > 0.45f && rotCmd > 0f)
                            rotCmd -= (pitchRateUp - 0.45f) * 1.4f;
                        if (noseOnGround && rotCmd < 0f)
                            rotCmd *= 0.25f;
                        // Active wings-level ground roll stabilization keeps BOTH main wheels planted flat during rudder turns!
                        float bankRight = -aircraft.transform.right.y; // > 0 when right wing is lower (banked right)
                        float gndRoll = stickRoll * 0.45f - bankRight * 1.35f - rollRateRight * 0.45f;
                        // Runway Centerline Track Hold: eliminates left/right drift from gun offset, crosswind & carrier deck heave!
                        // Hands-off rudder (>3.5 m/s) locks straight runway heading; touching rudder immediately releases & tracks new heading!
                        float curHdg = Mathf.Repeat(aircraft.transform.eulerAngles.y, 360f);
                        float yawGain = Mathf.Lerp(0.85f, 0.28f, Mathf.InverseLerp(12.0f, 65.0f, airSpd));
                        float gndYaw;
                        if (airSpd < 3.5f || Mathf.Abs(rawYaw) >= 0.03f)
                        {
                            st.RunwayTrackHdg = curHdg;
                            st.HasRunwayTrack = true;
                            gndYaw = rawYaw * yawGain - yawRateRight * 0.55f;
                        }
                        else
                        {
                            if (!st.HasRunwayTrack) { st.RunwayTrackHdg = curHdg; st.HasRunwayTrack = true; }
                            float hdgErrDeg = Mathf.DeltaAngle(curHdg, st.RunwayTrackHdg); // >0 = need right yaw
                            gndYaw = Mathf.Clamp(hdgErrDeg * 0.095f - yawRateRight * 0.90f, -0.48f, 0.48f);
                        }
                        inputs.pitch = Mathf.Clamp(-rotCmd, -1f, 1f);
                        inputs.roll  = Mathf.Clamp(gndRoll, -1f, 1f);
                        inputs.yaw   = Mathf.Clamp(gndYaw, -1f, 1f);
                        st.SmoothPitchOut = inputs.pitch;
                        st.SmoothRollOut  = inputs.roll;
                        st.SmoothYawOut   = inputs.yaw;
                        st.WasAssistOn = stabilityAssist;
                        SetField(__instance, "pitchAdjuster", inputs.pitch);
                        SetField(__instance, "targetPitchAngVel", -stickPull * 0.45f);
                        return false;
                    }
                    st.HasRunwayTrack = false;

                    // --- MODE 1: FLIGHT ASSIST OFF -> POST-STALL / COBRA / HIGH-AoA AEROBATICS! ---
                    if (!stabilityAssist)
                    {
                        st.WasAssistOn = false;
                        st.CmdNz = Mathf.Clamp(st.MeasNz, -2.5f, 8.0f);

                        // Preserve q-normalized neutral pitch balance trim so disengaging Flight Assist NEVER
                        // causes sudden nose-down droop! If spawned directly with Flight Assist OFF, gently
                        // neutralize steady static pitch droop only when stick is centered in normal AoA flight,
                        // and fade trim cleanly out during deep post-stall / Cobra (AoA > 24 deg).
                        float absAoa = Mathf.Abs(aoaDeg);
                        if (Mathf.Abs(stickPull) < 0.02f && absAoa < 16f && airSpd > 85f && Mathf.Abs(st.FiltPitchRate) < 0.35f && Mathf.Abs(st.FiltRollRate) < 0.50f)
                        {
                            // Neutralize static nose-down/up pitch drift without imposing a 1G/AoA lock
                            float neutralErr = -st.FiltPitchRate * 0.45f;
                            if (upY > 0.78f && Mathf.Abs(st.FiltPitchRate) < 0.10f)
                                neutralErr += Mathf.Clamp((upY - st.MeasNz) * 0.14f, -0.14f, 0.14f);
                            st.PitchTrim = Mathf.Clamp(st.PitchTrim + neutralErr * dt, -0.22f, 0.28f);
                        }
                        float stallFade = 1.0f - Mathf.InverseLerp(24f, 40f, absAoa);
                        float trimOut = Mathf.Clamp(st.PitchTrim * qScale, -0.20f, 0.26f) * stallFade;

                        // Full direct authority (NO 10G lock, NO 25 deg AoA wall!) + light rate damping for crisp Cobra recovery
                        float qDamp = Mathf.Clamp(qScale, 0.22f, 1.05f);
                        float elevUpDirect = stickPull + trimOut - pitchRateUp * 0.18f * qDamp;
                        float rollDirect   = stickRoll - rollRateRight * 0.12f * qDamp;
                        float yawDirect    = stickYaw  - yawRateRight  * 0.35f * qDamp;

                        inputs.pitch = Mathf.Clamp(-elevUpDirect, -1f, 1f);
                        inputs.roll  = Mathf.Clamp(rollDirect, -1f, 1f);
                        inputs.yaw   = Mathf.Clamp(yawDirect, -1f, 1f);
                        st.SmoothPitchOut = inputs.pitch;
                        st.SmoothRollOut  = inputs.roll;
                        st.SmoothYawOut   = inputs.yaw;
                        st.LastElevCmd = -inputs.pitch;

                        // Only guard against unrecoverable supersonic Mach > 1.35 numerical yaw-spin blowup
                        if (mach > 1.35f && Mathf.Abs(yawRateRight) > 1.65f)
                        {
                            float damp = Mathf.Exp(-5.0f * dt);
                            Vector3 tgtW = localAngularVelocity;
                            tgtW.y = Mathf.Sign(localAngularVelocity.y) * Mathf.Lerp(1.25f, Mathf.Abs(localAngularVelocity.y), damp);
                            ApplyUniformSpinDamp(aircraft, rot, localAngularVelocity, tgtW);
                        }

                        SetField(__instance, "pitchAdjuster", inputs.pitch);
                        SetField(__instance, "rollTrim", st.RollTrim);
                        SetField(__instance, "targetPitchAngVel", -stickPull * 1.4f);
                        return false;
                    }

                    // Smooth bumpless transfer when re-engaging Flight Assist after a Post-Stall Cobra!
                    if (!st.WasAssistOn)
                    {
                        st.WasAssistOn = true;
                        st.CmdNz = Mathf.Clamp(st.MeasNz, -2.0f, 6.0f);
                        st.PitchTrim = Mathf.Clamp(st.PitchTrim, -0.22f, 0.28f);
                    }

                    // --- MODE 2: FLIGHT ASSIST ON -> KF-21 DIGITAL C* 10.0G Nz + AoA HYBRID FLCS + ZERO-WINDUP 1G AUTO-TRIM! ---
                    bool landingMode = aircraft.gearDeployed && airSpd < 110f && aircraft.radarAlt < 90f;

                    // 2a. Target Nz Command with 1G / Zero-Pitch-Rate Hands-Off Auto-Trim
                    const float maxPosG = 10.0f;
                    const float maxNegG = -3.5f;
                    float rawTargetNz = (stickPull >= 0f)
                        ? Mathf.Lerp(upY, landingMode ? 3.5f : maxPosG, stickPull)
                        : Mathf.Lerp(upY, landingMode ? -1.0f : maxNegG, -stickPull);

                    // Smooth G-Onset Rate Limiter (18 G/s pull-in prevents PhysX shock;
                    // razor-crisp 65 G/s release stops pitch rotation on a dime with ZERO post-turn float!)
                    bool releasingStick = Mathf.Abs(rawTargetNz - upY) < Mathf.Abs(st.CmdNz - upY);
                    float gSlewRate = releasingStick ? 65.0f : 18.0f;
                    st.CmdNz = Mathf.MoveTowards(st.CmdNz, rawTargetNz, gSlewRate * dt);

                    // Convert Nz command to target pitch rate + TRUE closed-loop Nz trim error feedback!
                    // Because L = mg*cos(gamma) <=> Nz = upY guarantees zero flight-path curvature (dGamma/dt = 0),
                    // closing the loop on (CmdNz - MeasNz) automatically trims out cambered-wing high-speed climb
                    // AND low-speed sink across every speed from 350 km/h to Mach 1.9!
                    float vEff = Mathf.Max(airSpd, 110.0f);
                    float targetPitchRate = (st.CmdNz - upY) * 9.81f / vEff;
                    if (!landingMode)
                    {
                        float nzBlend = Mathf.InverseLerp(115f, 190f, airSpd);
                        float nzErr = Mathf.Clamp(st.CmdNz - st.MeasNz, -3.5f, 3.5f);
                        targetPitchRate += (nzErr * 0.42f) * 9.81f / vEff * nzBlend;
                    }

                    // Envelope pitch-rate cap (tight high-speed, agile low-speed)
                    float maxPitchRate = landingMode
                        ? 0.55f
                        : Mathf.Lerp(0.88f, 0.27f, Mathf.InverseLerp(160f, 560f, airSpd));
                    targetPitchRate = Mathf.Clamp(targetPitchRate, -maxPitchRate * 0.52f, maxPitchRate);

                    // Real-time Measured Nz Closed-Loop Limiter (locks steady 10.0G with ZERO 15G overshoot!)
                    bool gLimited = false;
                    if (!landingMode)
                    {
                        if (st.MeasNz > 9.65f && targetPitchRate > 0f)
                        {
                            float gExcess = (st.MeasNz - 9.65f) / 1.15f;
                            targetPitchRate *= Mathf.Clamp(1.0f - gExcess, -0.35f, 1.0f);
                            gLimited = true;
                        }
                        else if (st.MeasNz > 10.35f)
                        {
                            targetPitchRate = Mathf.Min(targetPitchRate, -(st.MeasNz - 10.35f) * 0.25f);
                            gLimited = true;
                        }
                        if (st.MeasNz < -3.25f && targetPitchRate < 0f)
                        {
                            float gExcess = (-3.25f - st.MeasNz) / 0.90f;
                            targetPitchRate *= Mathf.Clamp(1.0f - gExcess, -0.35f, 1.0f);
                            gLimited = true;
                        }
                    }

                    // Full-Envelope AoA Protection (active at ALL speeds & ALL altitudes — fixes vanilla q>=1 bug!)
                    float maxPosAoA = landingMode
                        ? 16.5f
                        : Mathf.Lerp(25.0f, 15.5f, Mathf.InverseLerp(0.92f, 1.78f, mach));
                    float maxNegAoA = landingMode
                        ? 6.0f
                        : Mathf.Lerp(12.0f, 8.0f, Mathf.InverseLerp(0.92f, 1.78f, mach));

                    bool aoaLimited = false;
                    if (aoaDeg > maxPosAoA - 3.0f)
                    {
                        float allowedUp = (maxPosAoA - aoaDeg) * 0.085f;
                        if (targetPitchRate > allowedUp)
                        {
                            targetPitchRate = allowedUp;
                            aoaLimited = true;
                        }
                    }
                    else if (aoaDeg < -(maxNegAoA - 2.5f))
                    {
                        float allowedDown = (-maxNegAoA - aoaDeg) * 0.085f;
                        if (targetPitchRate < allowedDown)
                        {
                            targetPitchRate = allowedDown;
                            aoaLimited = true;
                        }
                    }

                    // Dynamic-Pressure Gain-Scheduled Feed-Forward + PD + ZERO-WINDUP Hands-Off 1G Auto-Trim:
                    // CRITICAL FIX: Previously st.PitchTrim integrated (+0.35/s up to +0.85) DURING active pulls/turns,
                    // then multiplied by a larger qScale as airspeed bled in the turn -> violently pulling the nose UP
                    // after every turn! Now:
                    //  1) Direct pitch-rate feed-forward (targetPitchRate * 0.72f) handles sustained turns with ZERO trim windup.
                    //  2) st.PitchTrim ONLY updates during calm hands-off 1G flight (stick centered, low pitch/roll rates)
                    //     and is tightly clamped to [-0.22, +0.28] -> instant point-and-stop with ZERO post-turn pitch-up!
                    float pitchErr = targetPitchRate - st.FiltPitchRate;
                    bool calmHandsOff = !aoaLimited && !gLimited
                                     && Mathf.Abs(stickPull) < 0.025f
                                     && Mathf.Abs(st.FiltPitchRate) < 0.25f
                                     && Mathf.Abs(st.FiltRollRate) < 0.60f
                                     && Mathf.Abs(st.LastElevCmd) < 0.70f;
                    if (calmHandsOff)
                    {
                        st.PitchTrim = Mathf.Clamp(st.PitchTrim + pitchErr * 0.55f * dt, -0.22f, 0.28f);
                    }
                    else if (aoaLimited)
                    {
                        // Bleed trim smoothly away from stall
                        st.PitchTrim = Mathf.Lerp(st.PitchTrim, 0f, 2.5f * dt);
                    }

                    // Stronger crisp pitch-rate damping (1.25x) when stick is released stops turn inertia immediately!
                    float kpPitch = (Mathf.Abs(stickPull) < 0.025f) ? 1.25f : 1.05f;
                    float elevUpCmd = (st.PitchTrim + targetPitchRate * 0.72f + pitchErr * kpPitch - st.FiltPitchAccel * 0.042f) * qScale;
                    if (aoaDeg > maxPosAoA + 1.5f)
                        elevUpCmd -= (aoaDeg - maxPosAoA) * 0.05f;
                    else if (aoaDeg < -(maxNegAoA + 1.5f))
                        elevUpCmd += (-maxNegAoA - aoaDeg) * 0.05f;

                    float actAlpha = dt / (0.025f + dt);
                    st.SmoothPitchOut = Mathf.Lerp(st.SmoothPitchOut, Mathf.Clamp(-elevUpCmd, -1f, 1f), actAlpha);
                    st.LastElevCmd = -st.SmoothPitchOut;
                    inputs.pitch = st.SmoothPitchOut;

                    // 2b. Mach & AoA-Scheduled Roll Rate Channel (eliminates supersonic roll-pitch inertial coupling!)
                    float maxRollRate = landingMode
                        ? 3.2f
                        : Mathf.Lerp(5.4f, 3.0f, Mathf.Max(
                            Mathf.InverseLerp(1.00f, 1.80f, mach),
                            Mathf.InverseLerp(14.0f, 24.0f, Mathf.Abs(aoaDeg))));
                    float targetRollRate = stickRoll * maxRollRate;
                    float rollErr = targetRollRate - st.FiltRollRate;

                    if (Mathf.Abs(stickRoll) < 0.025f && Mathf.Abs(st.FiltPitchRate) < 0.15f && Mathf.Abs(st.FiltRollRate) < 0.25f)
                        st.RollTrim = Mathf.Clamp(st.RollTrim + rollErr * 0.06f * dt, -0.12f, 0.12f);

                    float rollCmd = st.RollTrim + (rollErr * 0.40f - st.FiltRollAccel * 0.010f) * qScale;
                    st.SmoothRollOut = Mathf.Lerp(st.SmoothRollOut, Mathf.Clamp(rollCmd, -1f, 1f), actAlpha);
                    inputs.roll = st.SmoothRollOut;

                    // 2c. Clean ARI + Pure Yaw Rate Damper + True-Airmass Departure-Only Sideslip Recovery
                    //     (ZERO crosswind drift, ZERO split-drag flap chatter in straight flight!)
                    float targetYawRate = stickYaw * 0.90f;
                    float yawErr = targetYawRate - yawRateRight;
                    float ariYaw = (Mathf.Abs(stickRoll) > 0.05f && Mathf.Abs(aoaDeg) > 6.0f)
                        ? (stickRoll * Mathf.Clamp(aoaDeg / 25.0f, -0.4f, 0.9f) * 0.07f)
                        : 0f;
                    float betaRecover = (Mathf.Abs(betaDeg) > 10.0f)
                        ? Mathf.Clamp((betaDeg - Mathf.Sign(betaDeg) * 10.0f) / 14.0f, -0.70f, 0.70f)
                        : 0f;
                    float yawCmd = yawErr * 0.80f * qScale + ariYaw + betaRecover;
                    if (Mathf.Abs(stickYaw) < 0.01f && Mathf.Abs(yawCmd) < 0.040f)
                        yawCmd = 0f; // Keep KR-67 split-drag flaps 100% flush closed in steady flight!
                    st.SmoothYawOut = Mathf.Lerp(st.SmoothYawOut, Mathf.Clamp(yawCmd, -1f, 1f), actAlpha);
                    inputs.yaw = st.SmoothYawOut;

                    // 2d. Hard Anti-Flat-Spin Safety Floor (ONLY engages on severe uncommanded departure!)
                    bool spinYaw   = Mathf.Abs(yawRateRight)  > 0.72f && Mathf.Abs(stickYaw) < 0.2f;
                    bool spinPitch = Mathf.Abs(pitchRateUp)   > 1.75f;
                    bool spinRoll  = Mathf.Abs(rollRateRight) > 6.20f;
                    if (spinYaw || spinPitch || spinRoll)
                    {
                        float damp = Mathf.Exp(-6.5f * dt);
                        Vector3 tgtW = localAngularVelocity;
                        if (spinPitch) tgtW.x = Mathf.Sign(localAngularVelocity.x) * Mathf.Lerp(1.50f, Mathf.Abs(localAngularVelocity.x), damp);
                        if (spinYaw)   tgtW.y = Mathf.Sign(localAngularVelocity.y) * Mathf.Lerp(0.45f, Mathf.Abs(localAngularVelocity.y), damp);
                        if (spinRoll)  tgtW.z = Mathf.Sign(localAngularVelocity.z) * Mathf.Lerp(5.40f, Mathf.Abs(localAngularVelocity.z), damp);
                        ApplyUniformSpinDamp(aircraft, rot, localAngularVelocity, tgtW);
                    }

                    // Sync telemetry fields cleanly
                    SetField(__instance, "pitchAdjuster", inputs.pitch);
                    SetField(__instance, "rollTrim", st.RollTrim);
                    SetField(__instance, "targetPitchAngVel", -targetPitchRate);
                    return false;
                }
                catch { return true; }
            }

            // 2. WING PYLON MISSILE / HEAVY A2G BOMB & MULTI-RACK SAFE-SEPARATION & SELF-KILL IMMUNITY:
            //    Covers ALL missiles, multi-rack bombs (PAB-250 x3, GPO-500 x2, bomb_125_quad, glide bombs),
            //    and rockets launched from Root / Mid-Inner / Mid-Outer pylons so none clip KR-67 wing MeshColliders!
            private static readonly HashSet<int> _deferredTangibleMissiles = new HashSet<int>();

            private static bool IsKF21OwnedMissile(Missile m, out Aircraft ownerAc)
            {
                ownerAc = null;
                if (m == null) return false;
                ownerAc = m.owner as Aircraft;
                return ownerAc != null && ownerAc.definition != null && ownerAc.definition.jsonKey == AircraftKey;
            }

            private static bool IsUnpoweredBomb(Missile m)
            {
                var motors = GetField<Array>(m, "motors");
                return motors == null || motors.Length == 0;
            }

            [HarmonyPatch(typeof(Missile), "StartMissile")]
            [HarmonyPostfix]
            private static void OnMissileStartMissile(Missile __instance)
            {
                try
                {
                    if (!IsKF21OwnedMissile(__instance, out var ac)) return;
                    if (__instance.rb == null) return;
                    Vector3 rel = ac.transform.InverseTransformPoint(__instance.transform.position);
                    // Under-wing pylon launches (|X| > 1.25m, below wingtop): clean downward BRU-rack ejector separation!
                    // Heavy unpowered bombs & multi-rack clusters get a slightly stronger -4.2 m/s downward kick.
                    if (Mathf.Abs(rel.x) > 1.25f && rel.y < 0.15f)
                    {
                        float kick = IsUnpoweredBomb(__instance) ? 4.2f : 3.4f;
                        __instance.rb.linearVelocity += -ac.transform.up * kick;
                    }
                    // Ignore own-aircraft collider contact during immediate separation window
                    var mCols = __instance.GetComponentsInChildren<Collider>(true);
                    if (mCols != null && mCols.Length > 0 && ac.partLookup != null)
                    {
                        for (int i = 0; i < ac.partLookup.Count; i++)
                        {
                            var up = ac.partLookup[i];
                            if (up == null) continue;
                            var pCols = up.GetComponentsInChildren<Collider>(true);
                            for (int a = 0; a < mCols.Length; a++)
                                for (int b = 0; b < pCols.Length; b++)
                                    if (mCols[a] != null && pCols[b] != null)
                                        Physics.IgnoreCollision(mCols[a], pCols[b], true);
                        }
                    }
                }
                catch { }
            }

            [HarmonyPatch(typeof(Missile), "SetTangible")]
            [HarmonyPrefix]
            private static bool OnMissileSetTangible(Missile __instance, bool tangible)
            {
                if (!tangible) return true;
                if (!IsKF21OwnedMissile(__instance, out var ac)) return true;
                bool isBomb = IsUnpoweredBomb(__instance);
                float maxTime = isBomb ? 0.95f : 0.75f;
                float maxSqrDist = isBomb ? 400f : 256f; // 20m for slower bombs, 16m for missiles
                float sqrDist = (__instance.transform.position - ac.transform.position).sqrMagnitude;
                if (__instance.timeSinceSpawn < maxTime && sqrDist < maxSqrDist)
                {
                    _deferredTangibleMissiles.Add(__instance.GetInstanceID());
                    return false;
                }
                _deferredTangibleMissiles.Remove(__instance.GetInstanceID());
                return true;
            }

            [HarmonyPatch(typeof(Missile), "ServerFixedUpdate")]
            [HarmonyPostfix]
            private static void OnMissileServerFixedUpdate(Missile __instance)
            {
                if (__instance == null || _deferredTangibleMissiles.Count == 0) return;
                int id = __instance.GetInstanceID();
                if (!_deferredTangibleMissiles.Contains(id)) return;
                if (!IsKF21OwnedMissile(__instance, out var ac))
                {
                    _deferredTangibleMissiles.Remove(id);
                    return;
                }
                bool isBomb = IsUnpoweredBomb(__instance);
                float maxTime = isBomb ? 0.95f : 0.75f;
                float maxSqrDist = isBomb ? 400f : 256f;
                float sqrDist = (__instance.transform.position - ac.transform.position).sqrMagnitude;
                if (__instance.timeSinceSpawn >= maxTime || sqrDist >= maxSqrDist)
                {
                    _deferredTangibleMissiles.Remove(id);
                    if (!__instance.IsTangible())
                        __instance.SetTangible(true);
                }
            }

            [HarmonyPatch(typeof(Missile), "Detonate")]
            [HarmonyPrefix]
            private static bool OnMissileDetonate(Missile __instance, bool hitTerrain)
            {
                if (hitTerrain) return true;
                if (!IsKF21OwnedMissile(__instance, out var ac)) return true;
                bool isBomb = IsUnpoweredBomb(__instance);
                float maxTime = isBomb ? 0.90f : 0.70f;
                float maxSqrDist = isBomb ? 324f : 196f;
                float sqrDist = (__instance.transform.position - ac.transform.position).sqrMagnitude;
                if (__instance.timeSinceSpawn < maxTime && sqrDist < maxSqrDist)
                    return false;
                return true;
            }

            [HarmonyPatch(typeof(LiveryBehaviour), "SetLivery")]
            [HarmonyPostfix]
            private static void OnLiverySet(LiveryBehaviour __instance, LiveryData livery)
            {
                try
                {
                    if (__instance == null || livery == null || livery.Texture == null) return;
                    var ac = GetField<Aircraft>(__instance, "aircraft");
                    if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return;
                    var applier = ac.GetComponent<KF21LiveryApplier>() ?? ac.gameObject.AddComponent<KF21LiveryApplier>();
                    applier.ApplyLivery(livery);
                }
                catch (Exception ex) { Log.LogWarning("OnLiverySet error: " + ex.Message); }
            }

            [HarmonyPatch(typeof(StatusDisplay), nameof(StatusDisplay.Initialize))]
            [HarmonyPostfix]
            private static void OnStatusDisplayInit(StatusDisplay __instance, Aircraft aircraft)
            {
                try
                {
                    if (__instance == null || aircraft == null || aircraft.definition == null || aircraft.definition.jsonKey != AircraftKey) return;
                    var wf = GetStatusWireframe();
                    var bg = GetField<UnityEngine.UI.Image>(__instance, "aircraftBackground");
                    if (wf != null && bg != null) { bg.sprite = wf; bg.preserveAspect = true; }

                    // Replace ALL 31 donor KR-67 part sprites with pixel-exact 1:1 KF-21 part masks aligned to aircraftBackground!
                    var partSprites = GetStatusPartSprites();
                    var list = GetField<List<PartStatusDisplay>>(__instance, "statusDisplays");
                    if (list != null && bg != null && partSprites.Count > 0)
                    {
                        var bgRt = bg.rectTransform;
                        int replaced = 0;
                        for (int i = 0; i < list.Count; i++)
                        {
                            var psd = list[i];
                            if (psd == null) continue;
                            var img = GetField<UnityEngine.UI.Image>(psd, "partImage");
                            var up  = GetField<UnitPart>(psd, "unitPart");
                            if (img == null) continue;
                            string key = (up != null && up.gameObject != null) ? up.gameObject.name : img.gameObject.name;
                            if (!partSprites.TryGetValue(key, out var sp) && img.gameObject != null)
                                partSprites.TryGetValue(img.gameObject.name, out sp);
                            if (sp != null)
                            {
                                img.sprite = sp;
                                img.preserveAspect = true;
                                var rt = img.rectTransform;
                                if (rt != null && bgRt != null)
                                {
                                    rt.anchorMin = bgRt.anchorMin;
                                    rt.anchorMax = bgRt.anchorMax;
                                    rt.pivot     = bgRt.pivot;
                                    rt.anchoredPosition = bgRt.anchoredPosition;
                                    rt.sizeDelta        = bgRt.sizeDelta;
                                    rt.localScale       = Vector3.one;
                                    rt.localRotation    = Quaternion.identity;
                                }
                                replaced++;
                            }
                            else
                            {
                                // Hide any leftover unmapped donor KR-67 silhouette piece so zero overhang shows!
                                img.enabled = false;
                            }
                        }
                        // Ensure the crisp white KF-21 wireframe renders cleanly on top of all 31 damage fills!
                        bg.transform.SetAsLastSibling();
                        Log?.LogInfo($"[KF21Status] Replaced {replaced}/{list.Count} StatusDisplay parts with exact 1:1 KF-21 silhouettes!");
                    }
                }
                catch (Exception ex) { Log?.LogWarning("[KF21Status] Init error: " + ex.Message); }
            }

            // Shield sealed KF-21 cockpit from unshadowed IRFlare orange-red PointLight bleed in 1st-person view!
            // (Flares still illuminate the aircraft exterior normally in 3rd-person view!)
            [HarmonyPatch(typeof(IRFlare), "Update")]
            [HarmonyPostfix]
            private static void OnIRFlareUpdate(IRFlare __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var fl = GetField<Light>(__instance, "flareLight");
                    if (fl == null) return;
                    bool inKfCockpit = (CameraStateManager.cameraMode == CameraMode.cockpit)
                                    && CombatHUD.i != null && CombatHUD.i.aircraft != null
                                    && CombatHUD.i.aircraft.definition != null
                                    && CombatHUD.i.aircraft.definition.jsonKey == AircraftKey;
                    if (!inKfCockpit)
                    {
                        if (!fl.enabled) fl.enabled = true;
                        return;
                    }
                    var owner = GetField<Aircraft>(__instance, "aircraft");
                    bool nearOwn = (owner == CombatHUD.i.aircraft)
                                || ((__instance.transform.position - CombatHUD.i.aircraft.transform.position).sqrMagnitude < 400f);
                    if (nearOwn && fl.enabled) fl.enabled = false;
                }
                catch { }
            }

            // Panoramic 3-Zone LAD Cockpit Display Controller
            [HarmonyPatch(typeof(TacScreen), "Initialize")]
            [HarmonyPostfix]
            private static void OnTacScreenInit(TacScreen __instance, Aircraft aircraft, Cockpit cockpit)
            {
                try
                {
                    if (__instance == null || aircraft == null || aircraft.definition == null || aircraft.definition.jsonKey != AircraftKey) return;
                    var ctrl = __instance.gameObject.GetComponent<KF21LadMfdController>() ?? __instance.gameObject.AddComponent<KF21LadMfdController>();
                    ctrl.Setup(aircraft, cockpit, __instance);
                }
                catch (Exception ex) { Log.LogError("KF21LadMfdController setup failed: " + ex); }
            }

            // 1400L Jettisonable Drop Tank + Optional TailHook + 3D Bounds Auto-Aligner + AGM Collider/Camera Guard
            [HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.SpawnMount))]
            [HarmonyPostfix]
            [HarmonyPriority(Priority.Last)]
            private static void OnHardpointSpawnMount(Hardpoint __instance, Aircraft aircraft, GameObject __result)
            {
                try
                {
                    if (__instance == null || __result == null) return;
                    if (aircraft == null || aircraft.definition == null || aircraft.definition.jsonKey != AircraftKey) return;

                    if (__result.name.IndexOf("KF21_DropTank_1400L", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var dtc = aircraft.GetComponent<KF21DropTankController>() ?? aircraft.gameObject.AddComponent<KF21DropTankController>();
                        dtc.NotifyTankSpawned(__instance, __result);
                    }

                    // Optional Naval TailHook mounted via HardpointSet[6]: scale sleekly and keep stowed initially,
                    // while LEAVING th.enabled = true so Unity runs TailHook.Start() (wires aircraft/unitPart &
                    // starts CheckDeployConditions SlowUpdate)! OnTailHookFixedUpdate disables FixedUpdate cleanly
                    // on tick 1 once Start() has initialized, so it NEVER sparks in the hangar AND deploys reliably!
                    var th = __result.GetComponentInChildren<TailHook>(true);
                    if (th != null)
                    {
                        __result.transform.localScale = new Vector3(0.85f, 0.85f, 1.0f);
                        SetField(th, "aircraft", aircraft);
                        var up = __result.GetComponentInParent<UnitPart>();
                        if (up != null) SetField(th, "unitPart", up);
                        SetField(th, "deployed", false);
                        SetField(th, "deployedAmount", 0f);
                        var hookTr = GetField<Transform>(th, "hook");
                        if (hookTr != null)
                            hookTr.localEulerAngles = new Vector3(GetField<float>(th, "stowedAngle"), 0f, 0f);
                        th.enabled = true; // MUST stay true on spawn frame so TailHook.Start() runs!
                        return;
                    }

                    // Identify HardpointSet index (1=Belly, 2=Root, 3=MidIn, 4=MidOut, 5=Wingtip)
                    var wm = aircraft.weaponManager;
                    int setIdx = -1;
                    int hpSlotIdx = -1;
                    string mountKey = "";
                    if (wm != null && wm.hardpointSets != null)
                    {
                        for (int s = 0; s < wm.hardpointSets.Length; s++)
                        {
                            var hs = wm.hardpointSets[s];
                            if (hs == null || hs.hardpoints == null) continue;
                            int idx = hs.hardpoints.IndexOf(__instance);
                            if (idx >= 0)
                            {
                                setIdx = s;
                                hpSlotIdx = idx;
                                var mnt = hs.mount.WeaponMount;
                                if (mnt != null && !string.IsNullOrEmpty(mnt.jsonKey))
                                    mountKey = mnt.jsonKey;
                                break;
                            }
                        }
                    }

                    bool isBellySlot = (setIdx == 1);

                    // Run 3D Bounds Auto-Alignment + Redundant Pylon/Collider/Camera Stripping for 3rd-party mounts!
                    if (setIdx >= 1 && setIdx <= 5 && KF21MountAutoFitter.IsThirdPartyMount(mountKey, __result.name))
                    {
                        var fitter = __result.GetComponent<KF21MountAutoFitter>() ?? __result.AddComponent<KF21MountAutoFitter>();
                        fitter.Initialize(aircraft, __instance, setIdx, mountKey);
                    }
                    else if (setIdx >= 1 && setIdx <= 5)
                    {
                        // Still strip any Eroge borrowed stock pylons if a vanilla-named mount was touched
                        KF21MountAutoFitter.StripBorrowedPylonsOnly(__result, isBellySlot);
                    }

                    // Schedule heavy-load landing gear suspension compensation (prevents heavy KH-38 / AGM loads
                    // from squatting main gear and tilting the cockpit view upward on the runway!)
                    if (setIdx >= 2 && setIdx <= 4)
                    {
                        var glc = aircraft.GetComponent<KF21GearLoadCompensator>() ?? aircraft.gameObject.AddComponent<KF21GearLoadCompensator>();
                        glc.NotifyLoadChanged(aircraft);
                    }

                    // Configure HardpointSet[1] (4x Semi-Recessed Conformal Belly Bay) for authentic pneumatic drop-launch!
                    if (isBellySlot && hpSlotIdx >= 0)
                    {
                        var bec = aircraft.GetComponent<KF21BellyEjectorController>() ?? aircraft.gameObject.AddComponent<KF21BellyEjectorController>();
                        bec.RegisterBellyMount(hpSlotIdx, __instance.transform, __result);
                    }
                }
                catch { }
            }

            // Cockpit Camera Enter Guard: zero out any transient spawn/suspension camRelativePos or viewOffset drift
            // on KF-21 (fixes first-person eye height feeling raised when spawning heavy AGM/KH-38 loadouts!)
            [HarmonyPatch(typeof(CameraCockpitState), "EnterState")]
            [HarmonyPostfix]
            private static void OnCameraCockpitEnterState(CameraCockpitState __instance)
            {
                try
                {
                    if (__instance == null) return;
                    var ac = GetField<Aircraft>(__instance, "aircraft");
                    if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return;
                    SetField(__instance, "camRelativePos", Vector3.zero);
                    SetField(__instance, "camRelativeVel", Vector3.zero);
                    SetField(__instance, "viewOffset", 0f);
                }
                catch { }
            }

            [HarmonyPatch(typeof(MissileLauncher), nameof(MissileLauncher.Fire))]
            [HarmonyPrefix]
            private static void OnBellyMissileFire(MissileLauncher __instance, Unit owner)
            {
                try
                {
                    if (__instance == null || owner == null || owner.definition == null || owner.definition.jsonKey != AircraftKey) return;
                    var bec = owner.GetComponent<KF21BellyEjectorController>();
                    if (bec != null) bec.TryTriggerEject(__instance);
                }
                catch { }
            }

            [HarmonyPatch(typeof(Missile), "StartMissile")]
            [HarmonyPrefix]
            private static void OnBellyMissileStart(Missile __instance)
            {
                try
                {
                    if (__instance == null || __instance.owner == null || __instance.owner.definition == null || __instance.owner.definition.jsonKey != AircraftKey) return;
                    Vector3 lp = __instance.owner.transform.InverseTransformPoint(__instance.transform.position);
                    // Detect missiles ejected from KF-21 conformal belly trough -> delay rocket ignition 0.34s for clean drop arc!
                    if (Mathf.Abs(lp.x) < 0.98f && lp.y < -0.25f && lp.z > -1.4f && lp.z < 2.6f)
                    {
                        var motors = GetField<Array>(__instance, "motors");
                        if (motors != null && motors.Length > 0)
                        {
                            object m0 = motors.GetValue(0);
                            if (m0 != null)
                            {
                                float curDelay = GetField<float>(m0, "delayTimer");
                                if (curDelay < 0.34f) SetField(m0, "delayTimer", 0.34f);
                                motors.SetValue(m0, 0);
                            }
                        }
                    }
                }
                catch { }
            }

            [HarmonyPatch(typeof(WeaponStation), nameof(WeaponStation.Fire))]
            [HarmonyPrefix]
            private static bool OnWeaponStationFire(WeaponStation __instance, Unit owner, Unit target)
            {
                try
                {
                    if (__instance != null && __instance.WeaponInfo != null && __instance.WeaponInfo.weaponName == "1400L Drop Tank")
                    {
                        if (owner is Aircraft ac && ac.definition != null && ac.definition.jsonKey == AircraftKey)
                        {
                            var dtc = ac.GetComponent<KF21DropTankController>() ?? ac.gameObject.AddComponent<KF21DropTankController>();
                            dtc.JettisonAll(__instance, ac.weaponManager);
                        }
                        return false;
                    }
                }
                catch { }
                return true;
            }

            [HarmonyPatch(typeof(WeaponStation), nameof(WeaponStation.GetAmmoReadout))]
            [HarmonyPostfix]
            private static void OnWeaponStationReadout(WeaponStation __instance, ref string __result)
            {
                try
                {
                    if (__instance != null && __instance.WeaponInfo != null && __instance.WeaponInfo.weaponName == "1400L Drop Tank")
                        __result = __instance.Ammo > 0 ? $"JETT x{__instance.Ammo}" : "EMPTY";
                }
                catch { }
            }

            [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.UseFuel))]
            [HarmonyPrefix]
            private static bool OnAircraftUseFuel(Aircraft __instance, ref float fuelDrawn, ref bool __result)
            {
                if (__instance == null || fuelDrawn <= 0f) return true;
                var dtc = __instance.GetComponent<KF21DropTankController>();
                if (dtc != null && dtc.TryConsumeExternalFuel(ref fuelDrawn))
                {
                    __result = true;
                    return false;
                }
                return true;
            }

            [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.Refuel))]
            [HarmonyPostfix]
            private static void OnAircraftRefuel(Aircraft __instance)
            {
                __instance?.GetComponent<KF21DropTankController>()?.RefillAttachedTanks();
            }

            [HarmonyPatch(typeof(JammingPod), "FixedUpdate")]
            [HarmonyPrefix]
            private static bool OnJammingPodFixedUpdate(JammingPod __instance)
            {
                if (__instance != null && __instance.info != null && __instance.info.weaponName == "1400L Drop Tank")
                    return false;
                return true;
            }

            // Physical Damage Model & Shatter Hooks
            [HarmonyPatch(typeof(AeroPart), nameof(AeroPart.SpawnFragments))]
            [HarmonyPostfix]
            private static void OnAeroPartFrag(AeroPart __instance)
            {
                try
                {
                    var u = __instance != null ? __instance.parentUnit : null;
                    if (u == null || u.definition == null || u.definition.jsonKey != AircraftKey) return;
                    u.GetComponent<KF21DamageModelSync>()?.OnNativePartFragmented(__instance);
                }
                catch { }
            }

            [HarmonyPatch(typeof(UnitPart), nameof(UnitPart.SpawnFragments))]
            [HarmonyPostfix]
            private static void OnUnitPartFrag(UnitPart __instance)
            {
                try
                {
                    var u = __instance != null ? __instance.parentUnit : null;
                    if (u == null || u.definition == null || u.definition.jsonKey != AircraftKey) return;
                    u.GetComponent<KF21DamageModelSync>()?.OnNativePartFragmented(__instance);
                }
                catch { }
            }

            [HarmonyPatch(typeof(FlightHud), "Update")]
            [HarmonyPostfix]
            private static void OnFlightHudUpdate(FlightHud __instance)
            {
                try
                {
                    var ac = GetField<Aircraft>(__instance, "aircraft");
                    if (ac == null || ac.definition == null || ac.definition.jsonKey != AircraftKey) return;
                    var hmdObj = GetField<GameObject>(__instance, "HMDCenter")
                              ?? GetField<Transform>(__instance, "HMDCenter")?.gameObject;
                    if (hmdObj == null) return;
                    var cg = hmdObj.GetComponent<CanvasGroup>() ?? hmdObj.AddComponent<CanvasGroup>();
                    var cam = Camera.main;
                    if (cam == null) return;
                    Vector3 localFwd = ac.transform.InverseTransformDirection(cam.transform.forward);
                    float lookDownDeg = -Mathf.Asin(Mathf.Clamp(localFwd.y, -1f, 1f)) * Mathf.Rad2Deg;
                    float targetAlpha = lookDownDeg > 16f ? Mathf.Lerp(1f, 0.07f, Mathf.InverseLerp(16f, 28f, lookDownDeg)) : 1f;
                    cg.alpha = Mathf.MoveTowards(cg.alpha, targetAlpha, Time.unscaledDeltaTime * 8f);
                }
                catch { }
            }
        }
    }

    // =========================================================================
    // 1. Per-Aircraft 4K URP Livery Applier (6x 4K 3D-Projected Seamless Skins!)
    // =========================================================================
    public class KF21LiveryApplier : MonoBehaviour
    {
        private Material _liveryMat;
        public string ActiveLiveryName { get; private set; }

        public void ApplyLivery(LiveryData livery)
        {
            if (livery == null || livery.Texture == null) return;
            ActiveLiveryName = !string.IsNullOrEmpty(livery.Texture.name) ? livery.Texture.name : livery.name;
            var allRends = new HashSet<MeshRenderer>();
            foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
                if (mr != null) allRends.Add(mr);

            // Also scan ALL native UnitParts (wing1_L/R, wing2_L/R, wingtip_L/R, tail_L/R, engine_L/R, nose, pylons!)
            var ac = GetComponent<Aircraft>();
            if (ac != null && ac.partLookup != null)
            {
                foreach (var up in ac.partLookup)
                {
                    if (up == null) continue;
                    foreach (var mr in up.GetComponentsInChildren<MeshRenderer>(true))
                        if (mr != null) allRends.Add(mr);
                }
            }

            // Look up matching 2K battle-damaged texture for this exact livery (01..06) from KF21_DamageMatHolder!
            Texture2D matchedDmgTex = ResolveLiveryDmgTex(ActiveLiveryName);

            // Per-UnitPart independent material instances so native UnitPart.ApplyDamage(_HitPoints 100->0)
            // shows progressive battle damage ONLY on each individually hit segment!
            float baseG = livery.Glossiness > 0.01f ? livery.Glossiness : 0.45f;
            foreach (var mr in allRends)
            {
                if (mr.gameObject.name == "KF21_DamageMatHolder") continue;
                var sm = mr.sharedMaterials;
                bool hasExt = false;
                for (int i = 0; i < sm.Length; i++)
                    if (sm[i] != null && IsIntactExt(sm[i])) { hasExt = true; break; }
                if (!hasExt) continue;

                var instMats = mr.materials; // creates clean per-renderer instance for independent _HitPoints!
                for (int i = 0; i < instMats.Length; i++)
                {
                    var m = instMats[i];
                    if (m == null || !IsIntactExt(m)) continue;
                    if (m.HasProperty("_Livery")) m.SetTexture("_Livery", livery.Texture);
                    if (m.HasProperty("_Basecolor")) m.SetTexture("_Basecolor", livery.Texture);
                    if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", livery.Texture);
                    if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", livery.Texture);
                    if (matchedDmgTex != null && m.HasProperty("_BasecolorDmg"))
                        m.SetTexture("_BasecolorDmg", KF21Compat035Plugin.RepairDmgTextureAlpha(matchedDmgTex));
                    else if (m.HasProperty("_BasecolorDmg"))
                    {
                        var curDmg = m.GetTexture("_BasecolorDmg") as Texture2D;
                        if (curDmg != null)
                            m.SetTexture("_BasecolorDmg", KF21Compat035Plugin.RepairDmgTextureAlpha(curDmg));
                    }
                    if (m.HasProperty("_AO") && m.GetTexture("_AO") == null) m.SetTexture("_AO", Texture2D.whiteTexture);
                    if (m.HasProperty("_HitPoints")) m.SetFloat("_HitPoints", 100f);
                    if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", baseG);
                    if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Clamp(0.62f + (baseG - 0.50f) * 0.6f, 0.42f, 0.88f));
                }
            }

            GetComponent<KF21DamageModelSync>()?.OnLiveryChanged(ActiveLiveryName);
        }

        private Texture2D ResolveLiveryDmgTex(string liveryKey)
        {
            if (string.IsNullOrEmpty(liveryKey)) return null;
            string low = liveryKey.ToLowerInvariant();
            string tag = "01";
            if (low.Contains("02") || low.Contains("pala") || low.Contains("splinter")) tag = "02";
            else if (low.Contains("03") || low.Contains("rokaf") || low.Contains("block1")) tag = "03";
            else if (low.Contains("04") || low.Contains("obsidian") || low.Contains("stealth")) tag = "04";
            else if (low.Contains("05") || low.Contains("arctic") || low.Contains("aggressor")) tag = "05";
            else if (low.Contains("06") || low.Contains("desert") || low.Contains("viper")) tag = "06";

            foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.gameObject.name != "KF21_DamageMatHolder") continue;
                foreach (var m in mr.sharedMaterials)
                {
                    if (m != null && m.name.Contains("_" + tag + "_"))
                    {
                        var t = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") as Texture2D : null;
                        if (t != null) return t;
                    }
                }
            }
            return null;
        }

        private static bool IsIntactExt(Material m)
            => m.name != null
            && m.name.IndexOf("Mat_KF21_Exterior", StringComparison.OrdinalIgnoreCase) >= 0
            && m.name.IndexOf("Damaged", StringComparison.OrdinalIgnoreCase) < 0;

        private void OnDestroy()
        {
            if (_liveryMat != null) { Destroy(_liveryMat); _liveryMat = null; }
        }
    }

    // =========================================================================
    // 2. Full Procedural Visual Sync:
    //    - Control Surfaces synced with live inputs + native KR-67 ControlSurfaces
    //    - Exact sub-millimeter 7-door tilted bone-axis landing gear retraction
    //    - LIVE Twin GE F414 Convergent-Divergent Nozzle Petal Iris Animation!
    //    - Live 3D Cockpit HOTAS Controls
    // =========================================================================
    public class KF21VisualAnimSync : MonoBehaviour
    {
        private Aircraft _ac;
        private Transform _ailL, _ailR, _flapL, _flapR, _elevL, _elevR, _rudL, _rudR;
        private Transform _gearF, _steerF, _wheelF, _gearL, _wheelL, _gearR, _wheelR, _strutL, _strutR;
        private Transform _doorFL, _doorRL1, _doorRL2, _doorRML, _doorRR1, _doorRR2, _doorRMR;
        private sealed class NozzlePetalMorph
        {
            private readonly Mesh _mesh;
            private readonly Vector3[] _baseVerts;
            private readonly Vector3[] _workVerts;
            private readonly float[] _weights;
            private readonly Vector3 _aftDir;
            private readonly Vector3 _axisOrigin;
            private float _appliedScale = 1f;

            public bool IsValid => _mesh != null && _baseVerts != null;

            public NozzlePetalMorph(Transform petalTransform, Transform aircraftRoot)
            {
                if (petalTransform == null || aircraftRoot == null) return;
                var mf = petalTransform.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;

                _mesh = mf.mesh; // Per-aircraft cloned mesh instance
                _mesh.MarkDynamic();
                _baseVerts = _mesh.vertices;
                int n = _baseVerts.Length;
                if (n < 16) { _mesh = null; _baseVerts = null; return; }

                _workVerts = new Vector3[n];
                _weights = new float[n];

                // Auto-detect exact local aft axis (100% immune to FBX import rotations!)
                _aftDir = petalTransform.InverseTransformDirection(-aircraftRoot.forward).normalized;

                float tMin = float.MaxValue, tMax = float.MinValue;
                for (int i = 0; i < n; i++)
                {
                    float t = Vector3.Dot(_baseVerts[i], _aftDir);
                    if (t < tMin) tMin = t;
                    if (t > tMax) tMax = t;
                }
                float span = Mathf.Max(0.05f, tMax - tMin);

                // Compute exact nozzle geometric centerline from the aft exit ring vertices!
                Vector3 ringSum = Vector3.zero;
                int ringCount = 0;
                float ringThresh = tMax - Mathf.Min(0.08f, span * 0.15f);
                for (int i = 0; i < n; i++)
                {
                    if (Vector3.Dot(_baseVerts[i], _aftDir) >= ringThresh)
                    {
                        ringSum += _baseVerts[i];
                        ringCount++;
                    }
                }
                _axisOrigin = ringCount > 0 ? (ringSum / ringCount) : Vector3.zero;

                // Hinge plane at ~19% aft of front root (locks EVERY shroud-seam vertex at w=0 -> 0.000mm gap!)
                float tHinge = tMin + span * 0.19f;
                float invTaper = 1f / Mathf.Max(0.02f, tMax - tHinge);
                for (int i = 0; i < n; i++)
                {
                    float t = Vector3.Dot(_baseVerts[i], _aftDir);
                    _weights[i] = Mathf.Clamp01((t - tHinge) * invTaper);
                    _workVerts[i] = _baseVerts[i];
                }
            }

            public void Apply(float radScale)
            {
                if (!IsValid) return;
                if (Mathf.Abs(radScale - _appliedScale) < 0.0015f) return;
                _appliedScale = radScale;
                float delta = radScale - 1f;
                int n = _baseVerts.Length;
                for (int i = 0; i < n; i++)
                {
                    float w = _weights[i];
                    if (w <= 0f)
                    {
                        _workVerts[i] = _baseVerts[i];
                        continue;
                    }
                    Vector3 b = _baseVerts[i];
                    Vector3 rel = b - _axisOrigin;
                    Vector3 radial = rel - _aftDir * Vector3.Dot(rel, _aftDir);
                    _workVerts[i] = b + radial * (w * delta);
                }
                _mesh.vertices = _workVerts;
            }
        }

        private Transform _nozzleIrisL, _nozzleIrisR;
        private Transform _intakeFanL, _intakeFanR;
        private NozzlePetalMorph _nozzleMorphL, _nozzleMorphR;
        private Transform _stick, _throttle, _gearLever, _pedalL, _pedalR;
        private KF21CockpitDamageFX _dmgFx;

        // Native KR-67 ControlSurface visibleMeshes (via Aircraft.partLookup!)
        private Transform _natElevL, _natElevR, _natAilL, _natAilR, _natFlapL, _natFlapR;
        private Quaternion _natElevLRest = Quaternion.identity, _natElevRRest = Quaternion.identity;
        private Quaternion _natAilLRest  = Quaternion.identity, _natAilRRest  = Quaternion.identity;
        private Quaternion _natFlapLRest = Quaternion.identity, _natFlapRRest = Quaternion.identity;
        private Turbojet[] _turbojets;

        private Vector3 _axElevL, _axElevR, _axAilL, _axAilR, _axFlapL, _axFlapR, _axRudL, _axRudR;
        private Vector3 _axGearF, _axSteerF, _axWheelF, _axGearL, _axWheelL, _axGearR, _axWheelR, _axStrutL, _axStrutR;
        private Vector3 _axDoorFL, _axDoorRL1, _axDoorRL2, _axDoorRML, _axDoorRR1, _axDoorRR2, _axDoorRMR;
        private Vector3 _axStickRight, _axStickFwd, _axThrRight, _axGearLevRight, _axPedalL, _axPedalR;
        private Vector3 _axFanL, _axFanR;
        private LandingGear _natGearF;
        private Vector3 _steerFRestLocalPos;
        private float _wheelFRadius = 0.281f;
        private float _noseOleoOffset;

        public float NozzleRadL => _nozzleRadL;
        public float NozzleRadR => _nozzleRadR;
        public float FlapDeg => _flapDeg;
        public float BrakeS => _brakeS;
        public float AirbrakeS => _airbrakeS;
        public float GearRetractT => _gearRetractT;
        public float ThrottleS => _thrS;

        private float _gearRetractT = 0f;
        private float _flapDeg = 0f;
        private float _airbrakeS = 0f;
        private float _curElevL, _curElevR, _curAilL, _curAilR, _curFlapL, _curFlapR, _curRudL, _curRudR;
        private float _pitchS, _rollS, _yawS, _brakeS, _thrS;
        private ControlSurface _natFlapCSL, _natFlapCSR;
        private UnitPart _partElevL, _partElevR, _partAilL, _partAilR, _partFlapL, _partFlapR, _partTailL, _partTailR, _partEngL, _partEngR;
        private float _nozzleRadL = 1f, _nozzleRadR = 1f;
        private float _fanAngleL = 0f, _fanAngleR = 37f;
        private float _fanRpmDegL = 320f, _fanRpmDegR = 320f;
        private float _wheelSpinF, _wheelSpinM;
        private bool _boundNative;
        private float _spawnTime;

        private Vector3 LocalAxis(Transform hinge, Vector3 rootAxis)
        {
            if (hinge == null || hinge.parent == null) return rootAxis.normalized;
            return hinge.parent.InverseTransformDirection(transform.TransformDirection(rootAxis.normalized)).normalized;
        }

        private static float SignedXDelta(Transform t, Quaternion restRot)
        {
            if (t == null) return 0f;
            Quaternion delta = Quaternion.Inverse(restRot) * t.localRotation;
            delta.ToAngleAxis(out float ang, out Vector3 ax);
            if (ang > 180f) ang -= 360f;
            if (float.IsNaN(ang) || ax.sqrMagnitude < 1e-4f) return 0f;
            return ang * Mathf.Sign(Vector3.Dot(ax, Vector3.right));
        }

        private void BindNativeControlSurfaces()
        {
            if (_ac == null || _ac.partLookup == null) return;
            foreach (var up in _ac.partLookup)
            {
                if (up == null) continue;
                var cs = up.GetComponent<ControlSurface>();
                if (cs == null) continue;
                var vm = KF21Compat035Plugin.GetField<GameObject>(cs, "visibleMesh");
                if (vm == null) continue;
                var vt = vm.transform;
                switch (up.gameObject.name)
                {
                    case "elevator_L": _natElevL = vt; _natElevLRest = vt.localRotation; _partElevL = up; break;
                    case "elevator_R": _natElevR = vt; _natElevRRest = vt.localRotation; _partElevR = up; break;
                    case "aileron_L":  _natAilL  = vt; _natAilLRest  = vt.localRotation; _partAilL  = up; break;
                    case "aileron_R":  _natAilR  = vt; _natAilRRest  = vt.localRotation; _partAilR  = up; break;
                    case "flap_L":     _natFlapL = vt; _natFlapLRest = vt.localRotation; _natFlapCSL = cs; _partFlapL = up; break;
                    case "flap_R":     _natFlapR = vt; _natFlapRRest = vt.localRotation; _natFlapCSR = cs; _partFlapR = up; break;
                }
            }
            if (_ac.partLookup != null)
            {
                foreach (var up in _ac.partLookup)
                {
                    if (up == null) continue;
                    switch (up.gameObject.name)
                    {
                        case "tail_L":   _partTailL = up; break;
                        case "tail_R":   _partTailR = up; break;
                        case "engine_L": _partEngL  = up; break;
                        case "engine_R": _partEngR  = up; break;
                    }
                }
            }
            if (_natElevL != null || _natAilL != null || _natFlapL != null)
                _boundNative = true;
        }

        private void Start()
        {
            _ac = GetComponent<Aircraft>();
            _spawnTime = Time.time;

            // Gather ALL Transforms across root + unparented native UnitParts (true vanilla mounting!)
            var allT = new List<Transform>();
            var tjs = new List<Turbojet>();
            allT.AddRange(GetComponentsInChildren<Transform>(true));
            tjs.AddRange(GetComponentsInChildren<Turbojet>(true));
            if (_ac != null && _ac.partLookup != null)
            {
                foreach (var up in _ac.partLookup)
                {
                    if (up == null) continue;
                    foreach (var ct in up.GetComponentsInChildren<Transform>(true))
                        if (ct != null && !allT.Contains(ct)) allT.Add(ct);
                    foreach (var tj in up.GetComponentsInChildren<Turbojet>(true))
                        if (tj != null && !tjs.Contains(tj)) tjs.Add(tj);
                }
            }
            _turbojets = tjs.ToArray();

            Transform F(string n)
            {
                for (int i = 0; i < allT.Count; i++)
                    if (allT[i] != null && allT[i].name == n) return allT[i];
                return null;
            }

            _ailL = F("KF21_Aileron_L");   _ailR = F("KF21_Aileron_R");
            _flapL = F("KF21_Flap_L");     _flapR = F("KF21_Flap_R");
            _elevL = F("KF21_Elevator_L"); _elevR = F("KF21_Elevator_R");
            _rudL = F("KF21_Rudder_L");    _rudR = F("KF21_Rudder_R");

            _gearF = F("KF21_Gear_F");     _steerF = F("KF21_Gear_F_Steer"); _wheelF = F("KF21_Wheel_F");
            _gearL = F("KF21_Gear_L");     _wheelL = F("KF21_Wheel_L");
            _gearR = F("KF21_Gear_R");     _wheelR = F("KF21_Wheel_R");
            _strutL = F("KF21_GearStrut_L"); _strutR = F("KF21_GearStrut_R");

            _doorFL  = F("KF21_GearDoor_FL");
            _doorRL1 = F("KF21_GearDoor_RL1"); _doorRL2 = F("KF21_GearDoor_RL2"); _doorRML = F("KF21_GearDoor_RML");
            _doorRR1 = F("KF21_GearDoor_RR1"); _doorRR2 = F("KF21_GearDoor_RR2"); _doorRMR = F("KF21_GearDoor_RMR");

            _nozzleIrisL = F("KF21_NozzleIris_L");
            _nozzleIrisR = F("KF21_NozzleIris_R");
            _intakeFanL  = F("KF21_IntakeFan_L");
            _intakeFanR  = F("KF21_IntakeFan_R");
            if (_nozzleIrisL != null) _nozzleIrisL.localScale = Vector3.one;
            if (_nozzleIrisR != null) _nozzleIrisR.localScale = Vector3.one;
            _nozzleMorphL = new NozzlePetalMorph(F("KF21_NozzlePetals_L"), transform);
            _nozzleMorphR = new NozzlePetalMorph(F("KF21_NozzlePetals_R"), transform);

            _stick = F("KF21_Cockpit_Stick");
            _throttle = F("KF21_Cockpit_Throttle");
            _gearLever = F("KF21_Cockpit_GearLever");
            _pedalL = F("KF21_Cockpit_Pedal_L");
            _pedalR = F("KF21_Cockpit_Pedal_R");

            BindNativeControlSurfaces();

            _axElevL  = LocalAxis(_elevL,  Vector3.right);
            _axElevR  = LocalAxis(_elevR,  Vector3.right);
            _axAilL   = LocalAxis(_ailL,   new Vector3(0.99f, 0f, -0.17f));
            _axAilR   = LocalAxis(_ailR,   new Vector3(0.98f, 0f, +0.18f));
            _axFlapL  = LocalAxis(_flapL,  new Vector3(0.99f, 0f, -0.16f));
            _axFlapR  = LocalAxis(_flapR,  new Vector3(0.98f, 0f, +0.18f));
            _axRudL   = LocalAxis(_rudL,   new Vector3(-0.42f, 0.88f, +0.22f));
            _axRudR   = LocalAxis(_rudR,   new Vector3(+0.42f, 0.88f, +0.21f));

            _axGearF  = LocalAxis(_gearF,  Vector3.right);
            _axSteerF = LocalAxis(_steerF, new Vector3(0f, 1.0f, -0.08f));
            _axWheelF = LocalAxis(_wheelF, Vector3.right);
            _axGearL  = LocalAxis(_gearL,  new Vector3(0.96f, 0f, -0.28f));
            _axWheelL = LocalAxis(_wheelL, Vector3.right);
            _axGearR  = LocalAxis(_gearR,  new Vector3(0.96f, 0f, +0.28f));
            _axWheelR = LocalAxis(_wheelR, Vector3.right);
            _axStrutL = LocalAxis(_strutL, Vector3.right);
            _axStrutR = LocalAxis(_strutR, Vector3.right);

            // Exact sub-millimeter tilted bone axes for all 7 flush gear doors!
            _axDoorFL  = LocalAxis(_doorFL,  new Vector3(-0.00744f, +0.04947f, +0.99875f));
            _axDoorRL1 = LocalAxis(_doorRL1, Vector3.forward);
            _axDoorRL2 = LocalAxis(_doorRL2, new Vector3( 0.00000f, +0.03142f, +0.99951f));
            _axDoorRML = LocalAxis(_doorRML, new Vector3(+0.02964f, -0.03851f, +0.99882f));
            _axDoorRR1 = LocalAxis(_doorRR1, Vector3.forward);
            _axDoorRR2 = LocalAxis(_doorRR2, new Vector3( 0.00000f, +0.03142f, +0.99951f));
            _axFanL    = LocalAxis(_intakeFanL, Vector3.forward);
            _axFanR    = LocalAxis(_intakeFanR, Vector3.forward);
            _axDoorRMR = LocalAxis(_doorRMR, new Vector3(-0.02964f, -0.03851f, +0.99882f));

            _axStickRight   = LocalAxis(_stick,     Vector3.right);
            _axStickFwd     = LocalAxis(_stick,     Vector3.forward);
            _axThrRight     = LocalAxis(_throttle,  Vector3.right);
            _axGearLevRight = LocalAxis(_gearLever, Vector3.right);
            _axPedalL       = LocalAxis(_pedalL,    Vector3.right);
            _axPedalR       = LocalAxis(_pedalR,    Vector3.right);

            if (_steerF != null)
                _steerFRestLocalPos = _steerF.localPosition;
            if (_wheelF != null)
            {
                var mfW = _wheelF.GetComponent<MeshFilter>();
                if (mfW != null && mfW.sharedMesh != null)
                {
                    var verts = mfW.sharedMesh.vertices;
                    float maxDrop = 0f;
                    for (int vi = 0; vi < verts.Length; vi++)
                    {
                        Vector3 wp = _wheelF.TransformPoint(verts[vi]);
                        float drop = Vector3.Dot(_wheelF.position - wp, transform.up);
                        if (drop > maxDrop) maxDrop = drop;
                    }
                    if (maxDrop > 0.12f && maxDrop < 0.70f)
                        _wheelFRadius = maxDrop;
                }
            }
            BindNativeFrontGear();

            KF21Compat035Plugin.Log?.LogInfo(
                $"[KF21Anim] Ready: Surfaces=OK, F414PetalMorph=({_nozzleMorphL?.IsValid == true}/{_nozzleMorphR?.IsValid == true}), NativeCS={_boundNative}, WheelFR={_wheelFRadius:F3}m, FrontGear={(_natGearF != null)}");

            bool gearUp = IsGearRetracted();
            _gearRetractT = gearUp ? 1f : 0f;
            ApplyGearPose(_gearRetractT);
        }

        private void BindNativeFrontGear()
        {
            if (_natGearF != null) return;
            var allLg = new List<LandingGear>(GetComponentsInChildren<LandingGear>(true));
            if (_ac != null && _ac.partLookup != null)
            {
                for (int i = 0; i < _ac.partLookup.Count; i++)
                {
                    var up = _ac.partLookup[i];
                    if (up == null) continue;
                    foreach (var clg in up.GetComponentsInChildren<LandingGear>(true))
                        if (clg != null && !allLg.Contains(clg)) allLg.Add(clg);
                }
            }
            for (int i = 0; i < allLg.Count; i++)
            {
                var lg = allLg[i];
                if (lg == null) continue;
                bool isF = lg.gameObject.name.IndexOf("_F", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isF)
                {
                    try { isF = KF21Compat035Plugin.GetField<bool>(lg, "steering"); } catch { }
                }
                if (isF) { _natGearF = lg; break; }
            }
        }

        private bool IsGearRetracted()
        {
            if (_ac == null) return false;
            var gs = _ac.gearState;
            return gs == LandingGear.GearState.LockedRetracted || gs == LandingGear.GearState.Retracting;
        }

        private static float PickStronger(float a, float b) => Mathf.Abs(a) >= Mathf.Abs(b) ? a : b;

        private static float ComputeNozzleIrisRadius(float throttle01)
        {
            // Authentic GE F414-GE-400K hinged turkey-feather petal exit ratio (front shroud ring locked 1.000x!):
            //   0.00 (IDLE)   -> 1.02 (relaxed open exit cone)
            //   0.78 (MIL)    -> 0.78 (tightly converged supersonic throat — 0.000mm shroud seam gap!)
            //   1.00 (MAX AB) -> 1.18 (wide flared afterburner bell — 0.000mm shroud seam gap!)
            if (throttle01 <= 0.78f)
                return Mathf.Lerp(1.02f, 0.78f, Mathf.SmoothStep(0f, 1f, throttle01 / 0.78f));
            return Mathf.Lerp(0.78f, 1.18f, Mathf.SmoothStep(0f, 1f, (throttle01 - 0.78f) / 0.22f));
        }

        private float _nextHookCheck;
        private TailHook _cachedHook;

        private void UpdateCarrierTailHook()
        {
            if (_ac == null || _ac.disabled || Time.time < _nextHookCheck) return;
            _nextHookCheck = Time.time + 0.5f;

            if (_cachedHook == null)
                _cachedHook = _ac.GetComponentInChildren<TailHook>(true);
            if (_cachedHook == null) return;

            if (KF21Compat035Plugin.GetField<Aircraft>(_cachedHook, "aircraft") == null)
                KF21Compat035Plugin.SetField(_cachedHook, "aircraft", _ac);

            bool hooked = KF21Compat035Plugin.GetField<bool>(_cachedHook, "hooked");
            bool deployed = KF21Compat035Plugin.GetField<bool>(_cachedHook, "deployed");
            bool gearDown = !IsGearRetracted();

            // Carrier landing approach window: gear DOWN, 5..160m AGL, 25..118 m/s (~90..425 km/h)
            // Covers low flat Hyperion deck approaches where vanilla's strict radarAlt > 30m misses!
            if (!deployed && gearDown && _ac.radarAlt >= 5.0f && _ac.radarAlt <= 160.0f && _ac.speed > 25.0f && _ac.speed < 118.0f)
            {
                KF21Compat035Plugin.SetField(_cachedHook, "deployed", true);
                _cachedHook.enabled = true;
                if (CombatHUD.i != null && CombatHUD.i.aircraft == _ac)
                    try { SceneSingleton<AircraftActionsReport>.i?.ReportText("Tail Hook Deployed", 4f); } catch { }
            }
            else if (deployed && !hooked && (!gearDown || _ac.speed > 125.0f || (_ac.speed < 2.0f && _ac.radarAlt < 4.0f)))
            {
                KF21Compat035Plugin.SetField(_cachedHook, "deployed", false);
                _cachedHook.enabled = true; // let FixedUpdate retract smoothly to stowedAngle
                if (CombatHUD.i != null && CombatHUD.i.aircraft == _ac)
                    try { SceneSingleton<AircraftActionsReport>.i?.ReportText("Tail Hook Retracted", 4f); } catch { }
            }
        }

        private void LateUpdate()
        {
            if (_ac == null) return;
            if (!_boundNative && Time.time - _spawnTime < 3.0f)
                BindNativeControlSurfaces();
            UpdateCarrierTailHook();
            float dt = Time.deltaTime;
            if (dt <= 0f || dt > 0.25f) return;

            var inp = _ac.GetInputs();
            float rawPitch = inp != null ? Mathf.Clamp(inp.pitch, -1f, 1f) : 0f;
            float rawRoll  = inp != null ? Mathf.Clamp(inp.roll,  -1f, 1f) : 0f;
            float rawYaw   = inp != null ? Mathf.Clamp(inp.yaw,   -1f, 1f) : 0f;
            float rawBrake = inp != null ? Mathf.Clamp01(inp.brake) : 0f;
            float rawThr   = inp != null ? Mathf.Clamp01(inp.throttle) : 0f;

            float k = 1f - Mathf.Exp(-16f * dt);
            _pitchS = Mathf.Lerp(_pitchS, rawPitch, k);
            _rollS  = Mathf.Lerp(_rollS,  rawRoll,  k);
            _yawS   = Mathf.Lerp(_yawS,   rawYaw,   k);
            _brakeS = Mathf.Lerp(_brakeS, rawBrake, k);
            _thrS   = Mathf.Lerp(_thrS,   rawThr,   k);

            float natElevL = SignedXDelta(_natElevL, _natElevLRest);
            float natElevR = SignedXDelta(_natElevR, _natElevRRest);
            float natAilL  = SignedXDelta(_natAilL,  _natAilLRest);
            float natAilR  = SignedXDelta(_natAilR,  _natAilRRest);
            float natFlapL = SignedXDelta(_natFlapL, _natFlapLRest);
            float natFlapR = SignedXDelta(_natFlapR, _natFlapRRest);

            // 1a. Authentic KAI KF-21 / F-22 Stealth Aerodynamic Speedbrake ("Crow" Flaperon/Aileron + Twin-Rudder Toe-In):
            //     Detects Nuclear Option's native airborne airbrake (symmetric ControlSurface.splitAmount when throttle == 0),
            //     airborne idle-cut braking (throttle <= 1.5% & speed > 55 m/s), AND landing-rollout aerodynamic braking (brake > 0 & speed > 20 m/s)!
            float natSplitSym = 0f;
            if (_natFlapCSL != null && _natFlapCSR != null)
            {
                float maxSp = Mathf.Max(1f, KF21Compat035Plugin.GetField<float>(_natFlapCSL, "maxSplit"));
                float spL = KF21Compat035Plugin.GetField<float>(_natFlapCSL, "splitAmount");
                float spR = KF21Compat035Plugin.GetField<float>(_natFlapCSR, "splitAmount");
                natSplitSym = Mathf.Clamp01(Mathf.Min(spL, spR) / maxSp);
            }
            float airIdleBrake = (rawThr <= 0.015f && _ac.speed > 55f && _ac.radarAlt > 2.5f) ? 1.0f : 0f;
            float rolloutBrake = (rawBrake > 0.05f && _ac.speed > 20f) ? rawBrake : 0f;
            float tgtAirbrake = (_ac.speed > 18f) ? Mathf.Clamp01(Mathf.Max(natSplitSym, Mathf.Max(airIdleBrake, rolloutBrake))) : 0f;
            // Smooth hydraulic actuator slew (~0.45s full deploy / retract)
            _airbrakeS = Mathf.MoveTowards(_airbrakeS, tgtAirbrake, 2.2f * dt);

            // 1. Flight Control Surfaces (Differential Stabilators, Crow Ailerons/Flaperons, Canted Twin Rudders)
            float tgtElevL = Mathf.Clamp(PickStronger(-_pitchS * 28f - _rollS * 7f, natElevL), -30f, 30f);
            float tgtElevR = Mathf.Clamp(PickStronger(-_pitchS * 28f + _rollS * 7f, natElevR), -30f, 30f);
            // Crow braking: outer ailerons deflect SYMMETRICALLY UP (+22 deg) while inner flaperons deflect DOWN (-24 deg)!
            float crowAilUp = _airbrakeS * 22f;
            float tgtAilL  = Mathf.Clamp(PickStronger(-_rollS * 26f, natAilL) + crowAilUp, -28f, 32f);
            float tgtAilR  = Mathf.Clamp(PickStronger(+_rollS * 26f, natAilR) + crowAilUp, -28f, 32f);

            float servo = 160f * dt;
            _curElevL = Mathf.MoveTowards(_curElevL, tgtElevL, servo);
            _curElevR = Mathf.MoveTowards(_curElevR, tgtElevR, servo);
            _curAilL  = Mathf.MoveTowards(_curAilL,  tgtAilL,  servo * 1.15f);
            _curAilR  = Mathf.MoveTowards(_curAilR,  tgtAilR,  servo * 1.15f);

            bool liveElevL = _partElevL == null || !_partElevL.IsDetached();
            bool liveElevR = _partElevR == null || !_partElevR.IsDetached();
            bool liveAilL  = _partAilL  == null || !_partAilL.IsDetached();
            bool liveAilR  = _partAilR  == null || !_partAilR.IsDetached();
            bool liveFlapL = _partFlapL == null || !_partFlapL.IsDetached();
            bool liveFlapR = _partFlapR == null || !_partFlapR.IsDetached();
            bool liveTailL = _partTailL == null || !_partTailL.IsDetached();
            bool liveTailR = _partTailR == null || !_partTailR.IsDetached();

            if (_elevL != null && liveElevL) _elevL.localRotation = Quaternion.AngleAxis(_curElevL, _axElevL);
            if (_elevR != null && liveElevR) _elevR.localRotation = Quaternion.AngleAxis(_curElevR, _axElevR);
            if (_ailL  != null && liveAilL)  _ailL.localRotation  = Quaternion.AngleAxis(_curAilL,  _axAilL);
            if (_ailR  != null && liveAilR)  _ailR.localRotation  = Quaternion.AngleAxis(_curAilR,  _axAilR);

            float targetFlap = (!IsGearRetracted() || _ac.speed < 95f) ? 28f : 0f;
            _flapDeg = Mathf.MoveTowards(_flapDeg, targetFlap, 35f * dt);
            float crowFlapDown = _airbrakeS * 24f;
            float tgtFlpL = Mathf.Clamp(-Mathf.Max(_flapDeg, crowFlapDown) + natFlapL * 0.45f, -34f, 16f);
            float tgtFlpR = Mathf.Clamp(-Mathf.Max(_flapDeg, crowFlapDown) + natFlapR * 0.45f, -34f, 16f);
            _curFlapL = Mathf.MoveTowards(_curFlapL, tgtFlpL, servo * 0.85f);
            _curFlapR = Mathf.MoveTowards(_curFlapR, tgtFlpR, servo * 0.85f);
            if (_flapL != null && liveFlapL) _flapL.localRotation = Quaternion.AngleAxis(_curFlapL, _axFlapL);
            if (_flapR != null && liveFlapR) _flapR.localRotation = Quaternion.AngleAxis(_curFlapR, _axFlapR);

            // Twin canted rudders: symmetric INWARD V-wedge Toe-In (+26 deg inward on both fins) while preserving yaw!
            float brakeToe = _airbrakeS * 26f;
            _curRudL = Mathf.MoveTowards(_curRudL, Mathf.Clamp(-_yawS * 26f - brakeToe, -32f, 32f), servo);
            _curRudR = Mathf.MoveTowards(_curRudR, Mathf.Clamp(-_yawS * 26f + brakeToe, -32f, 32f), servo);
            if (_rudL != null && liveTailL) _rudL.localRotation = Quaternion.AngleAxis(_curRudL, _axRudL);
            if (_rudR != null && liveTailR) _rudR.localRotation = Quaternion.AngleAxis(_curRudR, _axRudR);

            // 2. Twin GE F414 Hinged Conical Convergent-Divergent Nozzle Petal Morph (ZERO shroud seam gap!)
            //    Front shroud collar stays 100.0% locked at 1.000x; aft exit lip tapers smoothly 0.78x (MIL) <-> 1.18x (AB)!
            float thrL = _thrS, thrR = _thrS;
            bool engLAlive = (_partEngL == null || !_partEngL.IsDetached());
            bool engRAlive = (_partEngR == null || !_partEngR.IsDetached());
            if (_turbojets != null && _turbojets.Length >= 2)
            {
                if (_turbojets[0] != null && !_turbojets[0].enabled) { thrL = 0f; engLAlive = false; }
                if (_turbojets[1] != null && !_turbojets[1].enabled) { thrR = 0f; engRAlive = false; }
            }
            var dmgSync = GetComponent<KF21DamageModelSync>();
            if (dmgSync != null && dmgSync.TailBroken) { engLAlive = false; engRAlive = false; }

            // 2b. Twin GE F414 First-Stage Compressor Fan Spin Animation (live throttle RPM + spool inertia + windmilling!)
            //     Idle: ~340 deg/s (clearly visible rotating blades on tarmac/ramp);
            //     MIL/AB: ramps smoothly up to ~2,200 deg/s; engine-out: airflow windmilling proportional to airspeed!
            float windmillDeg = Mathf.Clamp(_ac.speed * 1.4f, 0f, 360f);
            float tgtFanDegL = engLAlive ? Mathf.Lerp(340f, 2250f, Mathf.Pow(Mathf.Clamp01(thrL), 0.78f)) : windmillDeg;
            float tgtFanDegR = engRAlive ? Mathf.Lerp(340f, 2250f, Mathf.Pow(Mathf.Clamp01(thrR), 0.78f)) : windmillDeg;
            float spoolK = 1f - Mathf.Exp(-2.8f * dt);
            _fanRpmDegL = Mathf.Lerp(_fanRpmDegL, tgtFanDegL, spoolK);
            _fanRpmDegR = Mathf.Lerp(_fanRpmDegR, tgtFanDegR, spoolK);
            _fanAngleL = (_fanAngleL + _fanRpmDegL * dt) % 360f;
            _fanAngleR = (_fanAngleR - _fanRpmDegR * dt + 360f) % 360f; // symmetric counter-rotation!
            if (_intakeFanL != null) _intakeFanL.localRotation = Quaternion.AngleAxis(_fanAngleL, _axFanL);
            if (_intakeFanR != null) _intakeFanR.localRotation = Quaternion.AngleAxis(_fanAngleR, _axFanR);
            float tgtRadL = ComputeNozzleIrisRadius(thrL);
            float tgtRadR = ComputeNozzleIrisRadius(thrR);
            float nk = 1f - Mathf.Exp(-7.5f * dt);
            _nozzleRadL = Mathf.Lerp(_nozzleRadL, tgtRadL, nk);
            _nozzleRadR = Mathf.Lerp(_nozzleRadR, tgtRadR, nk);
            _nozzleMorphL?.Apply(_nozzleRadL);
            _nozzleMorphR?.Apply(_nozzleRadR);

            // 3. Sequenced Landing Gear & 7 Flush Doors (2.1 mm exact bone-axis seam!)
            float targetGear = IsGearRetracted() ? 1f : 0f;
            _gearRetractT = Mathf.MoveTowards(_gearRetractT, targetGear, dt / 2.2f);
            ApplyGearPose(_gearRetractT);

            // 4. Nose Wheel Steering, Exact 0.0mm Oleo Ground-Lock & Wheel Spin
            if (_gearRetractT < 0.05f)
            {
                if (_steerF != null)
                {
                    _steerF.localRotation = Quaternion.AngleAxis(+_yawS * 28f, _axSteerF);
                    if (_natGearF == null) BindNativeFrontGear();
                    // Live oleo stroke sync: keeps KF21_Wheel_F true mesh bottom 0.0mm flush to tarmac/deck!
                    float targetOleo = 0f;
                    if (_natGearF != null && _wheelF != null)
                    {
                        float comp = KF21Compat035Plugin.GetField<float>(_natGearF, "compressionDistance");
                        if (comp > 0.001f)
                        {
                            var hit = KF21Compat035Plugin.GetField<RaycastHit>(_natGearF, "hit");
                            if (hit.collider != null)
                            {
                                Vector3 curBottomW = _wheelF.position - transform.up * _wheelFRadius;
                                float errUp = Vector3.Dot(hit.point - curBottomW, transform.up);
                                targetOleo = Mathf.Clamp(_noseOleoOffset + errUp, -0.25f, +0.42f);
                            }
                        }
                    }
                    _noseOleoOffset = Mathf.Lerp(_noseOleoOffset, targetOleo, 1f - Mathf.Exp(-24f * dt));
                    Vector3 localOleo = (_steerF.parent != null)
                        ? _steerF.parent.InverseTransformVector(transform.up * _noseOleoOffset)
                        : Vector3.up * _noseOleoOffset;
                    _steerF.localPosition = _steerFRestLocalPos + localOleo;
                }
                if (_ac.radarAlt < 4.5f && _ac.speed > 0.2f)
                {
                    _wheelSpinF = (_wheelSpinF + (_ac.speed / Mathf.Max(0.15f, _wheelFRadius)) * Mathf.Rad2Deg * dt) % 360f;
                    _wheelSpinM = (_wheelSpinM + (_ac.speed / 0.45f) * Mathf.Rad2Deg * dt) % 360f;
                    if (_wheelF != null) _wheelF.localRotation = Quaternion.AngleAxis(+_wheelSpinF, _axWheelF);
                    if (_wheelL != null) _wheelL.localRotation = Quaternion.AngleAxis(+_wheelSpinM, _axWheelL);
                    if (_wheelR != null) _wheelR.localRotation = Quaternion.AngleAxis(+_wheelSpinM, _axWheelR);
                }
            }
            else if (_steerF != null)
            {
                _steerF.localRotation = Quaternion.Slerp(_steerF.localRotation, Quaternion.identity, 10f * dt);
                _noseOleoOffset = Mathf.Lerp(_noseOleoOffset, 0f, 10f * dt);
                Vector3 localOleo = (_steerF.parent != null)
                    ? _steerF.parent.InverseTransformVector(transform.up * _noseOleoOffset)
                    : Vector3.up * _noseOleoOffset;
                _steerF.localPosition = _steerFRestLocalPos + localOleo;
            }

            // 5. Live 3D Cockpit HOTAS & Footwell Rudder Pedals (with Aerodynamic Buffet & Hydraulic-Failure Loss-of-Control!)
            if (_dmgFx == null && _ac != null) _dmgFx = _ac.GetComponent<KF21CockpitDamageFX>();
            float stickShakeP = 0f, stickShakeR = 0f, pedalShake = 0f, thrShake = 0f;
            float hydroBiasR = 0f, hydroBiasP = 0f;
            if (_dmgFx != null)
            {
                float bAmp = _dmgFx.StickBuffetAmp;
                if (bAmp > 0.02f)
                {
                    float t = Time.unscaledTime;
                    stickShakeP = (Mathf.Sin(t * 47.0f) * 0.65f + Mathf.Sin(t * 83.0f) * 0.35f) * bAmp * 4.8f;
                    stickShakeR = (Mathf.Cos(t * 53.0f) * 0.65f + Mathf.Sin(t * 91.0f) * 0.35f) * bAmp * 5.2f;
                    pedalShake  = Mathf.Sin(t * 61.0f) * bAmp * 4.0f;
                }
                hydroBiasR = _dmgFx.HydroFailBias.x * 11.0f; // Asymmetric wing-loss pulls stick toward damaged side!
                hydroBiasP = _dmgFx.HydroFailBias.y * 8.0f;
                if (_dmgFx.ThrottleShudder > 0.02f)
                    thrShake = Mathf.Sin(Time.unscaledTime * 58.0f) * _dmgFx.ThrottleShudder * 2.8f;
            }
            if (_stick != null)
                _stick.localRotation = Quaternion.AngleAxis(+_pitchS * 12f + hydroBiasP + stickShakeP, _axStickRight)
                                     * Quaternion.AngleAxis(-_rollS  * 12f + hydroBiasR + stickShakeR, _axStickFwd);
            if (_throttle != null)
                _throttle.localRotation = Quaternion.AngleAxis(Mathf.Lerp(-16f, +22f, _thrS) + thrShake, _axThrRight);
            if (_gearLever != null)
                _gearLever.localRotation = Quaternion.AngleAxis(Mathf.Lerp(0f, +38f, _gearRetractT), _axGearLevRight);
            if (_pedalL != null)
                _pedalL.localRotation = Quaternion.AngleAxis(-_yawS * 16f + _brakeS * 10f + pedalShake, _axPedalL);
            if (_pedalR != null)
                _pedalR.localRotation = Quaternion.AngleAxis(+_yawS * 16f + _brakeS * 10f - pedalShake, _axPedalR);
        }

        private void ApplyGearPose(float t)
        {
            float gT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.00f, 0.65f, t));
            float dT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.00f, t));

            if (_gearF  != null) _gearF.localRotation  = Quaternion.AngleAxis(-45f * gT, _axGearF);
            if (_gearL  != null) _gearL.localRotation  = Quaternion.AngleAxis(-90f * gT, _axGearL);
            if (_gearR  != null) _gearR.localRotation  = Quaternion.AngleAxis(-90f * gT, _axGearR);
            if (_strutL != null) _strutL.localRotation = Quaternion.AngleAxis(+31f * gT, _axStrutL);
            if (_strutR != null) _strutR.localRotation = Quaternion.AngleAxis(+31f * gT, _axStrutR);

            if (_doorFL  != null) _doorFL.localRotation  = Quaternion.AngleAxis(+100f * dT, _axDoorFL);
            if (_doorRL1 != null) _doorRL1.localRotation = Quaternion.AngleAxis( +45f * dT, _axDoorRL1);
            if (_doorRR1 != null) _doorRR1.localRotation = Quaternion.AngleAxis( -45f * dT, _axDoorRR1);
            if (_doorRL2 != null) _doorRL2.localRotation = Quaternion.AngleAxis( +80f * dT, _axDoorRL2);
            if (_doorRR2 != null) _doorRR2.localRotation = Quaternion.AngleAxis( -80f * dT, _axDoorRR2);
            if (_doorRML != null) _doorRML.localRotation = Quaternion.AngleAxis(-135f * dT, _axDoorRML);
            if (_doorRMR != null) _doorRMR.localRotation = Quaternion.AngleAxis(+135f * dT, _axDoorRMR);
        }
    }
    // Section 3 lives in KF21FullScreenLad.cs


    // =========================================================================
    // 4. ACE COMBAT 7-STYLE SUPERSONIC & HIGH-G AIRFLOW VFX (CALIBRATED TO KF-21)
    //    - Dynamic Transonic Double-Shell Mach Shock Cone (2.85s Mach 1.0 crossing burst!)
    //    - Crossed Dual Volumetric LERX Strake Vortex Ribbons
    //    - Double-Stacked Over-Wing Swept Delta Condensation Clouds
    //    - Crisp Wingtip Vortex Trails
    // =========================================================================
    public class KF21AceCombatAirflowFX : MonoBehaviour
    {
        private Aircraft _aircraft;
        private KF21DamageModelSync _damageSync;
        private Transform _fxRoot;

        private static Texture2D _wispyFlowTex;
        private static Texture2D _softRadialTex;
        private Material _strakeMat, _overWingMat, _coneOuterMat, _coneInnerMat, _tipTrailMat;

        private Transform _strakeL, _strakeR, _overWingL, _overWingR, _coneRoot;
        private MeshRenderer[] _strakeRendsL, _strakeRendsR, _overWingRendsL, _overWingRendsR;
        private MeshRenderer _coneOuterRend, _coneInnerRend;
        private TrailRenderer _tipTrailL, _tipTrailR;

        private float _strakeAlpha, _overWingAlpha, _coneAlpha, _tipAlpha;
        private float _scrollStrake, _scrollWing, _scrollCone;
        private float _smoothAoA, _smoothMach, _prevMach;
        private float _boomBurstElapsed = -1f, _boomCooldownUntil;
        private const float BoomBurstDuration = 2.85f;
        private bool _built;

        private void Start()
        {
            _aircraft = GetComponent<Aircraft>();
            _damageSync = GetComponent<KF21DamageModelSync>();
            BuildEffects();
        }

        private void BuildEffects()
        {
            if (_built) return;
            _built = true;
            EnsureSharedTextures();

            _fxRoot = new GameObject("KF21_AceCombatAirflow").transform;
            _fxRoot.SetParent(transform, false);

            _strakeMat   = CreateAirflowMat(_wispyFlowTex, new Vector2(1.0f, 2.2f));
            _overWingMat = CreateAirflowMat(_wispyFlowTex, new Vector2(1.4f, 1.8f));
            _tipTrailMat = CreateAirflowMat(_softRadialTex, Vector2.one);

            _strakeL   = CreateStrakeSide("KF21_LERX_Vortex_L", -1f, out _strakeRendsL);
            _strakeR   = CreateStrakeSide("KF21_LERX_Vortex_R", +1f, out _strakeRendsR);
            _overWingL = CreateOverWingSide("KF21_OverWing_L",  -1f, out _overWingRendsL);
            _overWingR = CreateOverWingSide("KF21_OverWing_R",  +1f, out _overWingRendsR);

            _coneOuterMat = CreateAirflowMat(_wispyFlowTex, new Vector2(3.0f, 1.5f));
            _coneInnerMat = CreateAirflowMat(_wispyFlowTex, new Vector2(2.4f, 1.2f));
            _coneRoot = new GameObject("KF21_MachShockCone").transform;
            _coneRoot.SetParent(_fxRoot, false);
            _coneRoot.localPosition = new Vector3(0.0f, -0.05f, +0.55f);

            _coneOuterRend = CreateMeshChild(_coneRoot, "ShockCone_Outer", BuildMachCone(0.68f, 4.95f, 5.45f, 44, 16, 0.14f, 0.85f), _coneOuterMat);
            _coneInnerRend = CreateMeshChild(_coneRoot, "ShockCone_Inner", BuildMachCone(0.50f, 2.80f, 3.15f, 36, 12, 0.08f, 0.95f), _coneInnerMat);
            _coneInnerRend.transform.localPosition = new Vector3(0f, 0f, +0.60f);
            _coneOuterRend.enabled = false;
            _coneInnerRend.enabled = false;

            _tipTrailL = CreateWingtipTrail("KF21_TipTrail_L", new Vector3(-5.56f, -0.03f, -2.81f));
            _tipTrailR = CreateWingtipTrail("KF21_TipTrail_R", new Vector3(+5.56f, -0.03f, -2.81f));

            SetVis(_strakeRendsL, false); SetVis(_strakeRendsR, false);
            SetVis(_overWingRendsL, false); SetVis(_overWingRendsR, false);
        }

        private void LateUpdate()
        {
            if (!_built || _aircraft == null) return;
            if (_damageSync == null) _damageSync = GetComponent<KF21DamageModelSync>();
            float dt = Time.deltaTime;
            if (dt <= 0f || dt > 0.25f) dt = 0.016f;

            Vector3 velW = _aircraft.rb != null ? _aircraft.rb.linearVelocity : Vector3.zero;
            float airspeed = Mathf.Max(_aircraft.speed, velW.magnitude);
            float densityNorm = Mathf.Clamp01(Mathf.Clamp(_aircraft.airDensity, 0.08f, 1.30f) / 1.225f);
            float mach = airspeed / Mathf.Max(260f, Mathf.Lerp(295f, 340.3f, Mathf.Pow(densityNorm, 0.35f)));
            float absG = Mathf.Abs(_aircraft.gForce);
            float aoaDeg = airspeed > 30f
                ? Mathf.Atan2(-transform.InverseTransformDirection(velW).y, Mathf.Max(10f, transform.InverseTransformDirection(velW).z)) * Mathf.Rad2Deg
                : 0f;
            float absAoA = Mathf.Abs(aoaDeg);

            _smoothAoA  = Mathf.Lerp(_smoothAoA,  aoaDeg, 1f - Mathf.Exp(-10f * dt));
            _smoothMach = Mathf.Lerp(_smoothMach, mach,   1f - Mathf.Exp(-12f * dt));

            float humidity  = Mathf.SmoothStep(0.18f, 1.0f, Mathf.Clamp01((densityNorm - 0.12f) / 0.65f));
            float speedGate = Mathf.InverseLerp(68f, 140f, airspeed);
            Camera cam = Camera.main;
            bool inCockpit = cam != null && (cam.transform.position - transform.TransformPoint(new Vector3(0f, 0.72f, 6.36f))).sqrMagnitude < 4.5f;
            float cSoft = inCockpit ? 0.50f : 1.0f;

            float targetStrake = Mathf.Clamp01(Mathf.Max(Mathf.Max(Mathf.InverseLerp(2.1f, 6.2f, absG), Mathf.InverseLerp(5.0f, 15.0f, absAoA)),
                Mathf.InverseLerp(0.88f, 1.08f, _smoothMach) * Mathf.InverseLerp(1.6f, 4.2f, absG) * 1.15f)) * speedGate * humidity;
            _strakeAlpha = Mathf.Lerp(_strakeAlpha, targetStrake, 1f - Mathf.Exp((targetStrake > _strakeAlpha ? -11f : -6.5f) * dt));

            float targetWing = Mathf.Clamp01(Mathf.Max(Mathf.Max(Mathf.InverseLerp(2.8f, 7.2f, absG), Mathf.InverseLerp(7.5f, 17.5f, absAoA) * 0.95f),
                Mathf.InverseLerp(0.90f, 1.06f, _smoothMach) * Mathf.InverseLerp(1.8f, 4.8f, absG) * 1.10f)) * speedGate * humidity;
            _overWingAlpha = Mathf.Lerp(_overWingAlpha, targetWing, 1f - Mathf.Exp((targetWing > _overWingAlpha ? -9.5f : -5.5f) * dt));

            // Dynamic Transonic Mach 1.0 Sound-Barrier Burst!
            if (_prevMach > 0.1f && Time.time >= _boomCooldownUntil)
            {
                if ((_prevMach < 0.97f && _smoothMach >= 0.97f) || (_prevMach > 0.99f && _smoothMach <= 0.99f))
                {
                    _boomBurstElapsed = 0f;
                    _boomCooldownUntil = Time.time + 5.5f;
                }
            }
            _prevMach = _smoothMach;

            float boomPhase = 0f, targetCone = 0f;
            if (_boomBurstElapsed >= 0f)
            {
                _boomBurstElapsed += dt;
                if (_boomBurstElapsed >= BoomBurstDuration) _boomBurstElapsed = -1f;
                else
                {
                    boomPhase = _boomBurstElapsed / BoomBurstDuration;
                    targetCone = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(boomPhase / 0.14f))
                               * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((boomPhase - 0.42f) / 0.58f)))
                               * 0.95f * humidity;
                }
            }
            _coneAlpha = Mathf.Lerp(_coneAlpha, targetCone, 1f - Mathf.Exp((targetCone > _coneAlpha ? -18f : -9f) * dt));

            float targetTip = Mathf.Clamp01(Mathf.Max(Mathf.InverseLerp(2.2f, 5.8f, absG), Mathf.InverseLerp(5.5f, 13.5f, absAoA))) * speedGate * humidity;
            _tipAlpha = Mathf.Lerp(_tipAlpha, targetTip, 1f - Mathf.Exp(-10f * dt));

            float flow = Mathf.Clamp(airspeed * 0.017f, 1.2f, 11.5f);
            _scrollStrake = (_scrollStrake + flow * 1.35f * dt) % 100f;
            _scrollWing   = (_scrollWing   + flow * 1.05f * dt) % 100f;
            _scrollCone   = (_scrollCone   + flow * 1.65f * dt) % 100f;
            float flutter = 0.93f + 0.07f * Mathf.Sin(Time.time * 27f) * Mathf.Cos(Time.time * 17.3f);

            bool leftB = _damageSync != null && _damageSync.LeftWingBroken;
            bool rightB = _damageSync != null && _damageSync.RightWingBroken;

            bool showStrake = _strakeAlpha > 0.015f;
            SetVis(_strakeRendsL, showStrake && !leftB);
            SetVis(_strakeRendsR, showStrake && !rightB);
            if (showStrake)
            {
                _strakeMat.SetColor("_BaseColor", new Color(0.97f, 0.99f, 1f, Mathf.Clamp01(_strakeAlpha * 0.72f * flutter * cSoft)));
                _strakeMat.SetTextureOffset("_BaseMap", new Vector2(0f, -_scrollStrake));
                Quaternion sr = Quaternion.Euler(-Mathf.Clamp(_smoothAoA * 0.42f, -3.5f, 10.5f), 0f, 0f);
                Vector3 sc = new Vector3(Mathf.Lerp(0.78f, 1.25f, _strakeAlpha), Mathf.Lerp(0.78f, 1.25f, _strakeAlpha), Mathf.Lerp(0.75f, 1.28f, _strakeAlpha));
                if (_strakeL != null) { _strakeL.localRotation = sr; _strakeL.localScale = sc; }
                if (_strakeR != null) { _strakeR.localRotation = sr; _strakeR.localScale = sc; }
            }

            bool showWing = _overWingAlpha > 0.015f;
            SetVis(_overWingRendsL, showWing && !leftB);
            SetVis(_overWingRendsR, showWing && !rightB);
            if (showWing)
            {
                _overWingMat.SetColor("_BaseColor", new Color(0.96f, 0.98f, 1f, Mathf.Clamp01(_overWingAlpha * 0.62f * flutter * cSoft)));
                _overWingMat.SetTextureOffset("_BaseMap", new Vector2(0f, -_scrollWing));
                Vector3 wsc = new Vector3(Mathf.Lerp(0.85f, 1.08f, _overWingAlpha), Mathf.Lerp(0.85f, 1.30f, _overWingAlpha), Mathf.Lerp(0.85f, 1.18f, _overWingAlpha));
                if (_overWingL != null) _overWingL.localScale = wsc;
                if (_overWingR != null) _overWingR.localScale = wsc;
            }

            bool showCone = _coneAlpha > 0.012f;
            if (_coneOuterRend != null) _coneOuterRend.enabled = showCone;
            if (_coneInnerRend != null) _coneInnerRend.enabled = showCone;
            if (showCone && _coneRoot != null)
            {
                float cCk = inCockpit ? 0.36f : 1.0f;
                _coneOuterMat.SetColor("_BaseColor", new Color(0.98f, 0.99f, 1f, Mathf.Clamp01(_coneAlpha * 0.68f * flutter * cCk)));
                _coneOuterMat.SetTextureOffset("_BaseMap", new Vector2(0.05f * Mathf.Sin(Time.time * 3.5f), -_scrollCone * 1.05f));
                _coneInnerMat.SetColor("_BaseColor", new Color(1f, 1f, 1f, Mathf.Clamp01(_coneAlpha * 0.86f * flutter * cCk)));
                _coneInnerMat.SetTextureOffset("_BaseMap", new Vector2(-0.06f * Mathf.Cos(Time.time * 4.5f), -_scrollCone * 1.35f));

                float sp = Mathf.Clamp01(boomPhase);
                float xy = Mathf.Lerp(0.58f, 1.18f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(sp / 0.35f))) * Mathf.Lerp(1.00f, 1.24f, sp);
                _coneRoot.localScale = new Vector3(xy, xy, Mathf.Lerp(0.75f, 1.35f, sp));
                _coneRoot.localPosition = new Vector3(0.0f, -0.05f, Mathf.Lerp(+2.10f, -1.10f, sp));
            }

            UpdateTip(_tipTrailL, _tipAlpha, leftB);
            UpdateTip(_tipTrailR, _tipAlpha, rightB);
        }

        private void UpdateTip(TrailRenderer tr, float intensity, bool broken)
        {
            if (tr == null) return;
            bool emit = !broken && intensity > 0.05f;
            tr.emitting = emit;
            if (emit)
            {
                tr.widthMultiplier = Mathf.Lerp(0.07f, 0.22f, intensity);
                tr.time = Mathf.Lerp(0.32f, 0.65f, intensity);
                _tipTrailMat.SetColor("_BaseColor", new Color(0.97f, 0.99f, 1f, Mathf.Clamp01(intensity * 0.68f)));
            }
        }

        private static void SetVis(MeshRenderer[] rs, bool v) { if (rs != null) for (int i = 0; i < rs.Length; i++) if (rs[i] != null) rs[i].enabled = v; }

        private Transform CreateStrakeSide(string name, float sgn, out MeshRenderer[] rends)
        {
            var piv = new GameObject(name).transform;
            piv.SetParent(_fxRoot, false);
            piv.localPosition = new Vector3(sgn * 1.12f, -0.05f, +4.45f);
            rends = new[]
            {
                CreateMeshChild(piv, "Ribbon_H", BuildStrakeRibbon(sgn, 0f, 1.0f), _strakeMat),
                CreateMeshChild(piv, "Ribbon_V", BuildStrakeRibbon(sgn, sgn * 62f, 0.78f), _strakeMat)
            };
            return piv;
        }

        private static Mesh BuildStrakeRibbon(float sgn, float tiltDeg, float wMult)
        {
            const int sZ = 24, sW = 6;
            var verts = new Vector3[(sZ + 1) * (sW + 1)];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[sZ * sW * 6];
            Vector3 p0 = Vector3.zero, p1 = new Vector3(sgn * 0.72f, 0.05f, -2.1f), p2 = new Vector3(sgn * 1.15f, 0.16f, -4.8f), p3 = new Vector3(sgn * 1.55f, 0.30f, -8.8f);
            Quaternion q = Quaternion.Euler(0f, 0f, tiltDeg);
            for (int iz = 0; iz <= sZ; iz++)
            {
                float t = iz / (float)sZ; float u1 = 1f - t;
                Vector3 c = u1*u1*u1*p0 + 3*u1*u1*t*p1 + 3*u1*t*t*p2 + t*t*t*p3;
                float hw = Mathf.Lerp(0.10f, 0.98f, Mathf.Pow(t, 0.78f)) * wMult;
                float zf = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.14f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - t) / 0.34f));
                Vector3 rDir = q * new Vector3(sgn, 0.08f, 0f).normalized;
                Vector3 aUp  = q * Vector3.up;
                for (int iw = 0; iw <= sW; iw++)
                {
                    float u = iw / (float)sW; float s = (u - 0.5f) * 2f;
                    int idx = iz * (sW + 1) + iw;
                    verts[idx] = c + rDir * (s * hw) + aUp * ((1f - s * s) * hw * 0.22f);
                    uvs[idx] = new Vector2(u, t);
                    cols[idx] = new Color(1f, 1f, 1f, zf * Mathf.Pow(Mathf.Clamp01(1f - s * s), 1.35f));
                }
            }
            int ti = 0;
            for (int iz = 0; iz < sZ; iz++)
                for (int iw = 0; iw < sW; iw++)
                {
                    int a = iz * (sW + 1) + iw, b = a + 1, c = a + (sW + 1), d = c + 1;
                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b; tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                }
            var m = new Mesh { name = "KF21_StrakeRibbon", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        private Transform CreateOverWingSide(string name, float sgn, out MeshRenderer[] rends)
        {
            var piv = new GameObject(name).transform;
            piv.SetParent(_fxRoot, false);
            piv.localPosition = new Vector3(sgn * 1.65f, +0.06f, +0.25f);
            rends = new[]
            {
                CreateMeshChild(piv, "Cloud_Low",  BuildOverWing(sgn, 0.08f, 0.16f, 1.00f), _overWingMat),
                CreateMeshChild(piv, "Cloud_High", BuildOverWing(sgn, 0.24f, 0.30f, 0.76f), _overWingMat)
            };
            return piv;
        }

        private static Mesh BuildOverWing(float sgn, float yOff, float domeH, float aMult)
        {
            const int sX = 14, sZ = 14;
            var verts = new Vector3[(sX + 1) * (sZ + 1)];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[sX * sZ * 6];
            for (int ix = 0; ix <= sX; ix++)
            {
                float fx = ix / (float)sX;
                float lx = sgn * (fx * 3.65f);
                float zL = Mathf.Lerp(+1.65f, -0.80f, fx);
                float zT = Mathf.Lerp(-2.60f, -2.65f, fx);
                float xf = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fx / 0.20f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - fx) / 0.24f));
                for (int iz = 0; iz <= sZ; iz++)
                {
                    float fz = iz / (float)sZ;
                    float zf = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fz / 0.22f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - fz) / 0.32f));
                    int idx = ix * (sZ + 1) + iz;
                    verts[idx] = new Vector3(lx, yOff + Mathf.Sin(fz * Mathf.PI) * Mathf.Sin(fx * Mathf.PI) * domeH, Mathf.Lerp(zL, zT, fz));
                    uvs[idx] = new Vector2(fx, fz);
                    cols[idx] = new Color(1f, 1f, 1f, xf * zf * aMult);
                }
            }
            int ti = 0;
            for (int ix = 0; ix < sX; ix++)
                for (int iz = 0; iz < sZ; iz++)
                {
                    int a = ix * (sZ + 1) + iz, b = a + 1, c = a + (sZ + 1), d = c + 1;
                    tris[ti++] = a; tris[ti++] = b; tris[ti++] = c; tris[ti++] = b; tris[ti++] = d; tris[ti++] = c;
                }
            var m = new Mesh { name = "KF21_OverWingCloud", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildMachCone(float rF, float rB, float len, int sR, int sL, float rip, float pA)
        {
            var verts = new Vector3[(sL + 1) * (sR + 1)];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[sL * sR * 6];
            for (int il = 0; il <= sL; il++)
            {
                float t = il / (float)sL;
                float rBase = Mathf.Lerp(rF, rB, Mathf.Pow(t, 0.86f));
                float ra = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.18f)) * Mathf.Pow(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - t) / 0.62f)), 1.35f) * pA;
                for (int ir = 0; ir <= sR; ir++)
                {
                    float u = ir / (float)sR; float ang = u * Mathf.PI * 2f;
                    float r = rBase * (1f + rip * t * (0.55f * Mathf.Sin(ang * 5f + t * 4f) + 0.45f * Mathf.Cos(ang * 8f - t * 3f)));
                    int idx = il * (sR + 1) + ir;
                    verts[idx] = new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r, -t * len);
                    uvs[idx] = new Vector2(u, t);
                    cols[idx] = new Color(1f, 1f, 1f, ra);
                }
            }
            int ti = 0;
            for (int il = 0; il < sL; il++)
                for (int ir = 0; ir < sR; ir++)
                {
                    int a = il * (sR + 1) + ir, b = a + 1, c = a + (sR + 1), d = c + 1;
                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b; tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                }
            var m = new Mesh { name = "KF21_MachCone", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        private TrailRenderer CreateWingtipTrail(string name, Vector3 pos)
        {
            var go = new GameObject(name); go.layer = 14;
            go.transform.SetParent(_fxRoot, false); go.transform.localPosition = pos;
            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = _tipTrailMat; tr.time = 0.45f; tr.minVertexDistance = 0.25f; tr.widthMultiplier = 0.14f;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.15f, 1f), new Keyframe(1f, 0.05f));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.92f, 0.96f, 1f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.1f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false; tr.emitting = false;
            return tr;
        }

        private static MeshRenderer CreateMeshChild(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name); go.layer = 14; go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            return mr;
        }

        private static Material CreateAirflowMat(Texture2D tex, Vector2 tiling)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var m = new Material(sh) { name = "Mat_KF21_Vapor" };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0f));
            m.SetTextureScale("_BaseMap", tiling);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3060;
            return m;
        }

        private static void EnsureSharedTextures()
        {
            if (_wispyFlowTex == null)
            {
                const int sz = 256;
                _wispyFlowTex = new Texture2D(sz, sz, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[sz * sz];
                for (int y = 0; y < sz; y++)
                {
                    float v = y / (float)sz;
                    for (int x = 0; x < sz; x++)
                    {
                        float u = x / (float)sz;
                        float n = 0.50f * TNoise(u * 4f, v * 2f, 4, 2, 11) + 0.28f * TNoise(u * 8f, v * 4f, 8, 4, 29) + 0.22f * TNoise(u * 16f, v * 8f, 16, 8, 53);
                        float a = Mathf.Clamp01((n - 0.18f) * 1.48f); a = a * a * (3f - 2f * a);
                        px[y * sz + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Lerp(0.28f, 1f, a) * 255f));
                    }
                }
                _wispyFlowTex.SetPixels32(px); _wispyFlowTex.Apply(true, false);
            }
            if (_softRadialTex == null)
            {
                const int sz = 128;
                _softRadialTex = new Texture2D(sz, sz, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[sz * sz];
                for (int y = 0; y < sz; y++)
                    for (int x = 0; x < sz; x++)
                    {
                        float d = Mathf.Sqrt(Mathf.Pow((x + 0.5f) / sz * 2f - 1f, 2f) + Mathf.Pow((y + 0.5f) / sz * 2f - 1f, 2f));
                        float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                        px[y * sz + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                    }
                _softRadialTex.SetPixels32(px); _softRadialTex.Apply(true, false);
            }
        }

        private static float TNoise(float x, float y, int px, int py, int s)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0; float ux = fx*fx*(3-2*fx), uy = fy*fy*(3-2*fy);
            int ix0 = ((x0 % px) + px) % px, ix1 = (ix0 + 1) % px, iy0 = ((y0 % py) + py) % py, iy1 = (iy0 + 1) % py;
            float H(int a, int b) { unchecked { int h = a * 374761393 + b * 668265263 + s * 1442695041; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; } }
            return Mathf.Lerp(Mathf.Lerp(H(ix0, iy0), H(ix1, iy0), ux), Mathf.Lerp(H(ix0, iy1), H(ix1, iy1), ux), uy);
        }

        private void OnDestroy()
        {
            if (_strakeMat) Destroy(_strakeMat); if (_overWingMat) Destroy(_overWingMat);
            if (_coneOuterMat) Destroy(_coneOuterMat); if (_coneInnerMat) Destroy(_coneInnerMat);
            if (_tipTrailMat) Destroy(_tipTrailMat);
        }
    }

    // =========================================================================
    // 5. WING-ROOT 1400L JETTISONABLE DROP TANK CONTROLLER
    //    (+1,100 kg JP-8 external fuel per tank, safe downward-only mass shedding!)
    // =========================================================================
    public class KF21DropTankController : MonoBehaviour
    {
        private const float FuelKgPerTank = 1100f;
        private const float EmptyTankMassKg = 110f;
        private const float TankDragDelta = 0.006f;

        public float ExternalFuelKg
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < _slots.Count; i++) if (_slots[i].Attached) sum += _slots[i].FuelKg;
                return sum;
            }
        }
        public float MaxExternalFuelKg => Mathf.Max(0f, _slots.Count * FuelKgPerTank);
        public int AttachedTankCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _slots.Count; i++) if (_slots[i].Attached) c++;
                return c;
            }
        }
        public bool HasAnySlot => _slots.Count > 0;
        public bool HasJettisoned => _slots.Count > 0 && AttachedTankCount == 0;

        private Aircraft _aircraft;
        private bool _subscribed;
        private float _lastJettisonTime = -10f;

        private class TankSlot
        {
            public bool IsLeft, Attached;
            public float FuelKg, AccountedFuelKg;
            public Hardpoint Hardpoint;
            public UnitPart WingPart;
            public Transform TankMesh;
        }
        private readonly List<TankSlot> _slots = new List<TankSlot>();

        private static void StripZombieJammingPodVisuals(GameObject spawned, Transform tankMesh)
        {
            if (spawned == null || tankMesh == null) return;
            // Permanently destroy cloned vanilla JammingPod MeshRenderers, MeshFilters & LODGroups
            // outside DropTank_VisualMount/TankMesh so SetCockpitRenderers / LODGroup can NEVER resurrect
            // the tan vanilla jamming pod box over our 1400L Drop Tank!
            foreach (var lod in spawned.GetComponentsInChildren<LODGroup>(true))
                if (lod != null) Destroy(lod);

            var mrs = spawned.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < mrs.Length; i++)
            {
                var mr = mrs[i];
                if (mr == null) continue;
                bool isRealTank = (mr.transform == tankMesh || mr.transform.IsChildOf(tankMesh));
                if (!isRealTank)
                {
                    mr.enabled = false;
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf != null) Destroy(mf);
                    Destroy(mr);
                }
                else
                {
                    mr.enabled = true;
                }
            }
        }

        private void Awake() => _aircraft = GetComponent<Aircraft>();

        private void Start()
        {
            if (_aircraft == null) _aircraft = GetComponent<Aircraft>();
            var wm = _aircraft != null ? (_aircraft.weaponManager ?? _aircraft.GetComponentInChildren<WeaponManager>(true)) : null;
            if (wm != null && !_subscribed)
            {
                wm.OnWeaponsLoaded += RefreshMountedTanks;
                _aircraft.OnRearmUnit += OnAircraftRearm;
                _subscribed = true;
            }
            RefreshMountedTanks();
        }

        private void OnAircraftRearm()
        {
            // Full Rearm reset: restore jettisoned 1400L Drop Tank meshes, fuel, and station ammo cleanly!
            if (_slots.Count == 0) RefreshMountedTanks();
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                if (s.TankMesh == null) continue;
                bool wasDetached = !s.Attached;
                s.Attached = true;
                s.FuelKg = FuelKgPerTank;
                s.AccountedFuelKg = FuelKgPerTank;
                if (wasDetached)
                {
                    foreach (var mr in s.TankMesh.GetComponentsInChildren<MeshRenderer>(true))
                        if (mr != null) mr.enabled = true;
                }
            }
            SyncStationAmmo();
        }

        public void NotifyTankSpawned(Hardpoint hp, GameObject spawned)
        {
            if (_aircraft == null) _aircraft = GetComponent<Aircraft>();
            if (spawned == null) return;
            Transform tankT = null;
            foreach (var tr in spawned.GetComponentsInChildren<Transform>(true))
                if (tr.name == "TankMesh") { tankT = tr; break; }
            if (tankT == null) return;

            // Always strip zombie vanilla JammingPod meshes immediately so switching 1st/3rd camera never resurrects them!
            StripZombieJammingPodVisuals(spawned, tankT);

            // Prune destroyed / stale slots from hangar loadout swaps or re-spawns on the same Hardpoint
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                var ex = _slots[i];
                if (ex.TankMesh == null || ex.TankMesh == tankT || (hp != null && ex.Hardpoint == hp))
                    _slots.RemoveAt(i);
            }

            Vector3 lp = transform.InverseTransformPoint(hp != null && hp.transform != null ? hp.transform.position : spawned.transform.position);
            _slots.Add(new TankSlot { IsLeft = lp.x < 0f, Attached = true, FuelKg = FuelKgPerTank, AccountedFuelKg = FuelKgPerTank, Hardpoint = hp, WingPart = hp != null ? hp.part : null, TankMesh = tankT });
            SyncStationAmmo();
            KF21Compat035Plugin.Log?.LogInfo($"[KF21DropTank] Registered 1400L Drop Tank #{_slots.Count} ({(lp.x < 0f ? "L" : "R")}, +{_slots.Count * FuelKgPerTank:F0} kg JP-8).");
        }

        private void SyncStationAmmo()
        {
            if (_aircraft == null || _aircraft.weaponStations == null) return;
            int active = 0;
            for (int i = 0; i < _slots.Count; i++) if (_slots[i].Attached) active++;
            foreach (var st in _aircraft.weaponStations)
            {
                if (st != null && st.WeaponInfo != null && st.WeaponInfo.weaponName == "1400L Drop Tank")
                {
                    st.Ammo = active;
                    if (st.FullAmmo < active) st.FullAmmo = active;
                    try { KF21Compat035Plugin.GetField<Action>(st, "OnUpdated")?.Invoke(); } catch { }
                }
            }
        }

        public void RefreshMountedTanks()
        {
            if (_aircraft == null) return;
            _slots.Clear();
            var wm = _aircraft.weaponManager ?? _aircraft.GetComponentInChildren<WeaponManager>(true);
            if (wm == null || wm.hardpointSets == null) return;
            foreach (var hs in wm.hardpointSets)
            {
                if (hs == null || hs.hardpoints == null) continue;
                foreach (var hp in hs.hardpoints)
                {
                    if (hp == null) continue;
                    var sp = hp.GetSpawnedPrefab() ?? KF21Compat035Plugin.GetField<GameObject>(hp, "spawnedPrefab");
                    if (sp == null) continue;
                    var jp = sp.GetComponentInChildren<JammingPod>(true);
                    if (jp == null || jp.info == null || jp.info.weaponName != "1400L Drop Tank") continue;
                    NotifyTankSpawned(hp, sp);
                }
            }
        }

        public bool TryConsumeExternalFuel(ref float fuelDrawn)
        {
            if (_slots.Count == 0 || fuelDrawn <= 0f) return false;
            int active = 0;
            for (int i = 0; i < _slots.Count; i++) if (_slots[i].Attached && _slots[i].FuelKg > 0.001f) active++;
            if (active == 0) return false;
            float share = fuelDrawn / active, consumed = 0f;
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                if (!s.Attached || s.FuelKg <= 0.001f) continue;
                float take = Mathf.Min(s.FuelKg, share);
                s.FuelKg -= take; consumed += take;
                float dM = s.AccountedFuelKg - s.FuelKg;
                if (dM >= 10f && s.WingPart != null) { SafeAdjustMassDrag(s.WingPart, -dM, 0f); s.AccountedFuelKg = s.FuelKg; }
            }
            fuelDrawn = Mathf.Max(0f, fuelDrawn - consumed);
            return fuelDrawn <= 0.0001f;
        }

        public void RefillAttachedTanks()
        {
            foreach (var s in _slots)
            {
                if (!s.Attached) continue;
                float add = FuelKgPerTank - s.AccountedFuelKg;
                s.FuelKg = FuelKgPerTank; s.AccountedFuelKg = FuelKgPerTank;
                if (add > 0.5f && s.WingPart != null) SafeAdjustMassDrag(s.WingPart, +add, 0f);
            }
        }

        public void JettisonAll(WeaponStation station, WeaponManager wm)
        {
            if (Time.time - _lastJettisonTime < 0.35f) return;
            _lastJettisonTime = Time.time;
            if (_slots.Count == 0) RefreshMountedTanks();
            int dropped = 0;
            foreach (var s in _slots) if (s.Attached) { ReleaseSlot(s, false); dropped++; }
            if (station != null) { station.Ammo = 0; try { KF21Compat035Plugin.GetField<Action>(station, "OnUpdated")?.Invoke(); } catch { } }
            if (dropped > 0 && wm != null) { try { wm.InvokeOnStationFired(); } catch { } }
        }

        public void OnWingBroken(bool isLeft)
        {
            foreach (var s in _slots) if (s.Attached && s.IsLeft == isLeft) ReleaseSlot(s, true);
        }

        public void ReleaseAllOnDestruction()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                if (s.Attached) ReleaseSlot(s, true);
                else if (s.TankMesh != null)
                {
                    foreach (var mr in s.TankMesh.GetComponentsInChildren<MeshRenderer>(true))
                        if (mr != null) mr.enabled = false;
                }
            }
        }

        private void LateUpdate()
        {
            if (_slots.Count == 0) return;
            bool acDead = (_aircraft == null || _aircraft.disabled);
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                if (!s.Attached) continue;
                bool wingGone = (s.WingPart != null && (s.WingPart.IsDetached() || s.WingPart.hitPoints <= 1f));
                bool hpGone = (s.Hardpoint == null || s.Hardpoint.transform == null || !s.Hardpoint.transform.gameObject.activeInHierarchy);
                if (acDead || wingGone || hpGone)
                    ReleaseSlot(s, true);
            }
        }

        private void ReleaseSlot(TankSlot s, bool fromWingBreak)
        {
            if (!s.Attached) return;
            s.Attached = false;
            if (s.WingPart != null) SafeAdjustMassDrag(s.WingPart, -(s.AccountedFuelKg + EmptyTankMassKg), -TankDragDelta);
            s.FuelKg = 0f; s.AccountedFuelKg = 0f;

            if (s.TankMesh != null)
            {
                try
                {
                    var clone = Instantiate(s.TankMesh.gameObject);
                    clone.name = "KF21_JettisonedTank_1400L";
                    clone.transform.SetParent(null, true);
                    clone.transform.position = s.TankMesh.position;
                    clone.transform.rotation = s.TankMesh.rotation;
                    clone.transform.localScale = s.TankMesh.lossyScale;
                    foreach (var col in clone.GetComponentsInChildren<Collider>(true)) Destroy(col);

                    Vector3 acVel = (_aircraft != null && _aircraft.rb != null) ? _aircraft.rb.linearVelocity : Vector3.zero;
                    float side = s.IsLeft ? -1f : +1f;
                    var piece = clone.AddComponent<KF21GroundWreckagePiece>();
                    piece.IgnoreRoot = transform.root;
                    piece.Velocity = acVel + transform.TransformDirection(fromWingBreak ? new Vector3(side * 4.5f, 1.5f, -3.5f) : new Vector3(side * 1.4f, -3.8f, -1.2f));
                    piece.AngularVelocity = new Vector3(UnityEngine.Random.Range(18f, 38f), side * 14f, side * -12f);
                    piece.RestHeight = 0.34f; piece.Lifetime = 40f;
                    try { DebrisManager.RegisterDebris(clone); } catch { }
                }
                catch { }
                foreach (var mr in s.TankMesh.GetComponentsInChildren<MeshRenderer>(true)) mr.enabled = false;
            }
        }

        // CRITICAL SAFETY: NEVER let external drop-tank fuel burn eat into wing1_L/R's real dry structural mass
        // (294 kg) or internal wing FuelTank mass! Previously clamping at 60 kg crushed wing1_L to 1/8th its
        // neighboring parts' mass while carrying 8.4 m^2 of lift -> caused PhysX 4.1 NaN blowup at 13,000m!
        private static void SafeAdjustMassDrag(UnitPart part, float deltaMass, float deltaDrag)
        {
            if (part == null) return;
            try
            {
                float curWM = KF21Compat035Plugin.GetField<float>(part, "weaponMass");
                KF21Compat035Plugin.SetField(part, "weaponMass", Mathf.Max(0f, curWM + deltaMass));
                if (Mathf.Abs(deltaDrag) > 0.0001f)
                {
                    float curWD = KF21Compat035Plugin.GetField<float>(part, "weaponDrag");
                    KF21Compat035Plugin.SetField(part, "weaponDrag", Mathf.Max(0f, curWD + deltaDrag));
                }
                if (part.rb != null && Mathf.Abs(deltaMass) > 0.1f)
                {
                    float dryMass = Mathf.Max(part.mass, 220f);
                    float internalFuel = 0f;
                    foreach (var ft in part.GetComponents<FuelTank>())
                        if (ft != null) internalFuel += Mathf.Max(0f, KF21Compat035Plugin.GetField<float>(ft, "fuelMass"));
                    float minSafeMass = dryMass + internalFuel;

                    if (deltaMass < 0f)
                    {
                        float nextM = Mathf.Max(minSafeMass, part.rb.mass + deltaMass);
                        if (nextM < part.rb.mass) part.rb.mass = nextM;
                    }
                    else
                    {
                        part.rb.mass = Mathf.Max(minSafeMass, part.rb.mass + deltaMass);
                    }
                }
            }
            catch { }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                if (s.TankMesh != null)
                {
                    foreach (var mr in s.TankMesh.GetComponentsInChildren<MeshRenderer>(true))
                        if (mr != null) mr.enabled = false;
                }
            }
            if (_aircraft != null && _subscribed)
            {
                var wm = _aircraft.weaponManager ?? _aircraft.GetComponentInChildren<WeaponManager>(true);
                if (wm != null) wm.OnWeaponsLoaded -= RefreshMountedTanks;
                _aircraft.OnRearmUnit -= OnAircraftRearm;
            }
        }
    }

    // =========================================================================
    // 6. JF-17 GRADE PHYSICAL DAMAGE MODEL, 17x 3D INTERNAL STRUCTURES,
    // =========================================================================
    // 6. TRUE VANILLA NUCLEAR OPTION DAMAGE & INTERNAL STRUCTURE COORDINATOR
    //    - Every solid bidirectional KF-21 module is mounted DIRECTLY onto its
    //      real native KR-67 UnitPart (wing1/2/tip, nose, engine_L/R, fuselage_R,
    //      tail_L/R, elevator_L/R, aileron_L/R, flap_L/R, nozzle_L/R).
    //    - Detachment, tumbling, ground bounce, water splash, fire, black smoke,
    //      and fragmentation are 100% NATIVE Nuclear Option physics & VFX!
    //    - Skin damage is 100% NATIVE Shader Graphs/AircraftSkin (_HitPoints 100->0)
    //      smoothly morphing each hit segment into its livery-matched 2K damaged PBR!
    //    - ZERO fake C# clone followers, ZERO fake square smoke particles!
    // =========================================================================
    public class KF21DamageModelSync : MonoBehaviour
    {
        public bool LeftWingBroken { get; private set; }
        public bool RightWingBroken { get; private set; }
        public bool LeftOuterBroken { get; private set; }
        public bool RightOuterBroken { get; private set; }
        public bool TailBroken { get; private set; }
        public bool CockpitBroken { get; private set; }
        public int BrokenPartCount => _brokenParts.Count;

        private Aircraft _ac;
        private bool _initialized;
        private float _nextPoll;
        private int _lastCanopyCrack;
        private Material _canopyGlassMatInst;

        private readonly HashSet<string> _brokenParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _reparentedParts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<Transform>> _partVisuals = new Dictionary<string, List<Transform>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, UnitPart> _partsByName = new Dictionary<string, UnitPart>(StringComparer.OrdinalIgnoreCase);
        private readonly List<(UnitPart part, Action<UnitPart> onDet, Action<UnitPart> onJointBrk, Action<UnitPart.OnApplyDamage> onDmg)> _subs
            = new List<(UnitPart, Action<UnitPart>, Action<UnitPart>, Action<UnitPart.OnApplyDamage>)>();

        // 100% 1-to-1 coverage of ALL 34 native KR-67 UnitPart physical RigidBodies!
        private static readonly (string kfObj, string unitPart)[] VisualToPartMap = new (string, string)[]
        {
            ("KF21_Nose",                   "nose"),

            // Cockpit Pod + Full 3D Cockpit Interior + Canopy + Nose Landing Gear!
            ("KF21_CockpitPod",             "cockpit"),
            ("KF21_Chassis_Cockpit",        "cockpit"),
            ("KF21_Cockpit_Trim",           "cockpit"),
            ("KF21_Cockpit_Static",         "cockpit"),
            ("KF21_CockpitViewPoint",       "cockpit"),
            ("KF21_CanopyHinge_Pivot",      "cockpit"),
            ("Cockpit_HUD_Glass",           "cockpit"),
            ("Cockpit_LAD_FullScreen",      "cockpit"),
            ("Cockpit_ISFD_Screen",         "cockpit"),
            ("KF21_Cockpit_Stick_Pivot",    "cockpit"),
            ("KF21_Cockpit_Throttle_Pivot", "cockpit"),
            ("KF21_Cockpit_GearLever_Pivot","cockpit"),
            ("KF21_Cockpit_Pedal_L_Pivot",  "cockpit"),
            ("KF21_Cockpit_Pedal_R_Pivot",  "cockpit"),
            ("KF21_Gear_F_Pivot",           "cockpit"),
            ("KF21_GearDoor_FL_Pivot",      "cockpit"),

            // Forward-Mid Center Dorsal Spine & Avionics Bay
            ("KF21_CenterSpine",            "fuselage_F"),
            ("KF21_Chassis_Fwd",            "fuselage_F"),
            ("KF21_Trim_Spine",             "fuselage_F"),

            // Left & Right Upper LERX Strakes
            ("KF21_LERX_L",                 "wingRoot_L"),
            ("KF21_Trim_LERX_L",            "wingRoot_L"),
            ("KF21_LERX_R",                 "wingRoot_R"),
            ("KF21_Trim_LERX_R",            "wingRoot_R"),

            // Left & Right DSI Intakes + S-Ducts + Spinning Compressor Fans + M61 Gun
            ("KF21_Intake_L",               "intake_L"),
            ("KF21_IntakeDuct_L",           "intake_L"),
            ("KF21_IntakeFan_L_Pivot",      "intake_L"),
            ("KF21_Chassis_IntL",           "intake_L"),
            ("KF21_GunBarrel_Pivot",        "intake_L"),
            ("KF21_Intake_R",               "intake_R"),
            ("KF21_IntakeDuct_R",           "intake_R"),
            ("KF21_IntakeFan_R_Pivot",      "intake_R"),
            ("KF21_Chassis_IntR",           "intake_R"),

            // Left & Right Main Gear Bays + Main Landing Gear + Doors
            ("KF21_GearBay_L",              "gearbay_L"),
            ("KF21_Chassis_GearL",          "gearbay_L"),
            ("KF21_Trim_GearL",             "gearbay_L"),
            ("KF21_Gear_L_Pivot",           "gearbay_L"),
            ("KF21_GearStrut_L_Pivot",      "gearbay_L"),
            ("KF21_GearDoor_RL1_Pivot",     "gearbay_L"),
            ("KF21_GearDoor_RL2_Pivot",     "gearbay_L"),
            ("KF21_GearDoor_RML_Pivot",     "gearbay_L"),
            ("KF21_GearBay_R",              "gearbay_R"),
            ("KF21_Chassis_GearR",          "gearbay_R"),
            ("KF21_Trim_GearR",             "gearbay_R"),
            ("KF21_Gear_R_Pivot",           "gearbay_R"),
            ("KF21_GearStrut_R_Pivot",      "gearbay_R"),
            ("KF21_GearDoor_RR1_Pivot",     "gearbay_R"),
            ("KF21_GearDoor_RR2_Pivot",     "gearbay_R"),
            ("KF21_GearDoor_RMR_Pivot",     "gearbay_R"),

            // 3-Stage Wings + Swept Leading-Edge Sections + Control Surfaces
            ("KF21_WingIn_L",               "wing1_L"),
            ("KF21_WingIn_R",               "wing1_R"),
            ("KF21_WingLE_In_L",            "wing1_FL"),
            ("KF21_WingLE_In_R",            "wing1_FR"),
            ("KF21_WingOut_L",              "wing2_L"),
            ("KF21_WingOut_R",              "wing2_R"),
            ("KF21_WingLE_Out_L",           "wing2_FL"),
            ("KF21_WingLE_Out_R",           "wing2_FR"),
            ("KF21_WingTip_L",              "wingtip_L"),
            ("KF21_WingTip_R",              "wingtip_R"),
            ("KF21_Flap_L_Pivot",           "flap_L"),
            ("KF21_Flap_R_Pivot",           "flap_R"),
            ("KF21_Aileron_L_Pivot",        "aileron_L"),
            ("KF21_Aileron_R_Pivot",        "aileron_R"),

            // Aft Spine, Tail Sting, Twin F414 Engine Nacelles, Vertical Tails, Stabilators & Nozzles
            ("KF21_AftSpine",               "fuselage_R"),
            ("KF21_Chassis_AftC",           "fuselage_R"),
            ("KF21_Tail_Center",            "tail"),
            ("KF21_Chassis_TailC",          "tail"),
            ("KF21_Trim_TailC",             "tail"),
            ("KF21_EngineBay_L",            "engine_L"),
            ("KF21_Chassis_EngL",           "engine_L"),
            ("KF21_Trim_EngL",              "engine_L"),
            ("KF21_EngineBay_R",            "engine_R"),
            ("KF21_Chassis_EngR",           "engine_R"),
            ("KF21_Trim_EngR",              "engine_R"),
            ("KF21_VStab_L",                "tail_L"),
            ("KF21_Rudder_L_Pivot",         "tail_L"),
            ("KF21_VStab_R",                "tail_R"),
            ("KF21_Rudder_R_Pivot",         "tail_R"),
            ("KF21_Elevator_L_Pivot",       "elevator_L"),
            ("KF21_Elevator_R_Pivot",       "elevator_R"),
            ("KF21_Nozzle_L",               "nozzle_L"),
            ("KF21_NozzleIris_L_Pivot",     "nozzle_L"),
            ("KF21_Nozzle_R",               "nozzle_R"),
            ("KF21_NozzleIris_R_Pivot",     "nozzle_R"),

            // Core Belly Keel stays on Root UnitPart (KF21_Boramae)
            ("KF21_BellyKeel",              "KF21_Boramae"),
            ("KF21_Chassis_Belly",          "KF21_Boramae"),
            ("KF21_Trim_Belly",             "KF21_Boramae"),
        };

        private static readonly Dictionary<string, string[]> DetachCascade = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["fuselage_F"] = new[] { "cockpit", "nose", "wingRoot_L", "wingRoot_R" },
            ["cockpit"]    = new[] { "nose" },
            ["gearbay_L"]  = new[] { "intake_L", "wing1_L", "wing1_FL", "wing2_L", "wing2_FL", "wingtip_L", "aileron_L", "flap_L" },
            ["gearbay_R"]  = new[] { "intake_R", "wing1_R", "wing1_FR", "wing2_R", "wing2_FR", "wingtip_R", "aileron_R", "flap_R" },
            ["wing1_L"]    = new[] { "wing1_FL", "wing2_L", "wing2_FL", "wingtip_L", "aileron_L", "flap_L" },
            ["wing1_R"]    = new[] { "wing1_FR", "wing2_R", "wing2_FR", "wingtip_R", "aileron_R", "flap_R" },
            ["wing2_L"]    = new[] { "wing2_FL", "wingtip_L", "aileron_L" },
            ["wing2_R"]    = new[] { "wing2_FR", "wingtip_R", "aileron_R" },
            ["engine_L"]   = new[] { "tail_L", "nozzle_L", "elevator_L" },
            ["engine_R"]   = new[] { "tail_R", "nozzle_R", "elevator_R" },
            ["fuselage_R"] = new[] { "engine_L", "engine_R", "tail_L", "tail_R", "nozzle_L", "nozzle_R", "elevator_L", "elevator_R" },
        };

        private bool _matsIsolated;

        private void Awake() => _ac = GetComponent<Aircraft>();

        private void Start() => EnsureIsolatedExteriorMaterials();

        public void OnLiveryChanged(string liveryKey) { }

        private void EnsureIsolatedExteriorMaterials()
        {
            if (_matsIsolated) return;
            _matsIsolated = true;
            // Isolate per-renderer Mat_KF21_Exterior instances IMMEDIATELY (even on parked/kinematic targets!)
            // and guarantee repaired _BasecolorDmg alpha + pristine _HitPoints = 100f!
            foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.gameObject.name == "KF21_DamageMatHolder") continue;
                var sm = mr.sharedMaterials;
                bool hasExt = false;
                for (int i = 0; i < sm.Length; i++)
                {
                    var m = sm[i];
                    if (m != null && m.HasProperty("_HitPoints") && m.name.IndexOf("KF21_Exterior", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        m.SetFloat("_HitPoints", 100f);
                        hasExt = true;
                    }
                }
                if (hasExt)
                {
                    var inst = mr.materials;
                    for (int i = 0; i < inst.Length; i++)
                    {
                        var m = inst[i];
                        if (m != null && m.HasProperty("_HitPoints") && m.name.IndexOf("KF21_Exterior", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            m.SetFloat("_HitPoints", 100f);
                            if (m.HasProperty("_BasecolorDmg"))
                            {
                                var curDmg = m.GetTexture("_BasecolorDmg") as Texture2D;
                                if (curDmg != null)
                                    m.SetTexture("_BasecolorDmg", KF21Compat035Plugin.RepairDmgTextureAlpha(curDmg));
                            }
                        }
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (_ac == null) return;
            if (!_initialized)
            {
                EnsureIsolatedExteriorMaterials();
                if (_ac.rb == null || _ac.rb.isKinematic) return;
                if (Time.timeSinceLevelLoad < 0.25f) return;
                InitNativeBindings();
                return;
            }
            if (_ac.rb == null || _ac.rb.isKinematic) return;
            if (Time.time < _nextPoll) return;
            _nextPoll = Time.time + 0.20f;

            for (int i = 0; i < _subs.Count; i++)
            {
                var p = _subs[i].part;
                if (p == null) continue;
                bool det = false;
                try { det = p.IsDetached(); } catch { }
                if (det) HandlePartDetached(p);
            }
            UpdateCanopyCrack();
        }

        private void InitNativeBindings()
        {
            _initialized = true;
            var partSet = new HashSet<UnitPart>();
            if (_ac.partLookup != null)
                foreach (var up in _ac.partLookup) if (up != null) partSet.Add(up);
            var aeroParts = KF21Compat035Plugin.GetField<List<AeroPart>>(_ac, "partsWithAero");
            if (aeroParts != null)
                foreach (var ap in aeroParts) if (ap != null) partSet.Add(ap);
            foreach (var up in GetComponentsInChildren<UnitPart>(true))
                if (up != null) partSet.Add(up);

            // Cache transform lookup for intact KF-21 segments (locked under KF21_Visual -> zero PhysX flex!)
            var kfMap = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
            foreach (var tr in GetComponentsInChildren<Transform>(true))
                if (tr != null && !kfMap.ContainsKey(tr.name)) kfMap[tr.name] = tr;

            foreach (var (kfObj, upName) in VisualToPartMap)
            {
                if (!kfMap.TryGetValue(kfObj, out var tr) || tr == null) continue;
                if (!_partVisuals.TryGetValue(upName, out var list))
                {
                    list = new List<Transform>();
                    _partVisuals[upName] = list;
                }
                list.Add(tr);
            }

            EnsureIsolatedExteriorMaterials();

            foreach (var up in partSet)
            {
                if (up == null) continue;
                if (!_partsByName.ContainsKey(up.gameObject.name))
                    _partsByName[up.gameObject.name] = up;
                UnitPart captured = up;
                Action<UnitPart> onDet = (p) => { if (this != null) HandlePartDetached(captured); };
                Action<UnitPart> onJointBrk = (p) => { if (this != null) HandlePartDetached(captured); };
                Action<UnitPart.OnApplyDamage> onDmg = (dmg) =>
                {
                    if (this == null) return;
                    if (dmg.detached) HandlePartDetached(captured);
                    SyncPartHitPoints(captured, dmg.hitPoints);
                };
                try { up.OnDetach += onDet; } catch { }
                try { up.onJointBroken += onJointBrk; } catch { }
                try { up.onApplyDamage += onDmg; } catch { }
                _subs.Add((up, onDet, onJointBrk, onDmg));
            }
            KF21Compat035Plugin.Log.LogInfo($"[KF21Damage] True Vanilla 34-Part Zero-Flex Mode active: linked {_subs.Count} native UnitParts & {_partVisuals.Count} visual break groups!");
        }

        private void ReparentVisualsToPart(string partName)
        {
            // Only the root UnitPart (KF21_Boramae / BellyKeel) stays on root; ALL other 33 UnitParts
            // (including fuselage_F, cockpit, intake_L/R, gearbay_L/R, wingRoot_L/R, etc.) reparent to
            // their real PhysX RigidBody UnitPart on detach so they tumble & bounce identically to vanilla!
            if (string.IsNullOrEmpty(partName)
                || string.Equals(partName, "KF21_Boramae", StringComparison.OrdinalIgnoreCase)
                || (_ac != null && string.Equals(partName, _ac.gameObject.name, StringComparison.OrdinalIgnoreCase)))
                return;
            if (!_reparentedParts.Add(partName)) return;
            if (_partsByName.TryGetValue(partName, out var up) && up != null && _partVisuals.TryGetValue(partName, out var list))
            {
                foreach (var tr in list)
                {
                    if (tr != null && tr.parent != up.transform)
                        tr.SetParent(up.transform, worldPositionStays: true);
                }
            }
            if (DetachCascade.TryGetValue(partName, out var children))
            {
                foreach (var ch in children)
                    ReparentVisualsToPart(ch);
            }
        }

        internal void SyncPartHitPoints(UnitPart part, float hp)
        {
            if (part == null) return;
            EnsureIsolatedExteriorMaterials();
            // Now that _BasecolorDmg.a has authentic vanilla KR-67 polarity (0.95 solid skin, 0.17..0.28 ONLY
            // at real bullet/flak perforation holes), native 100->0 _HitPoints works 100% identically to vanilla!
            float shaderHp = Mathf.Clamp(hp, 0f, 100f);
            void ApplyToTransform(Transform rootT)
            {
                if (rootT == null) return;
                foreach (var mr in rootT.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null || mr.gameObject.name == "KF21_DamageMatHolder") continue;
                    // NEVER mutate mr.sharedMaterials (would poison every other intact part on the aircraft!)
                    var sm = mr.sharedMaterials;
                    bool hasExt = false;
                    for (int i = 0; i < sm.Length; i++)
                        if (sm[i] != null && sm[i].HasProperty("_HitPoints") && sm[i].name.IndexOf("KF21_Exterior", StringComparison.OrdinalIgnoreCase) >= 0)
                        { hasExt = true; break; }
                    if (!hasExt) continue;

                    var mats = mr.materials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m != null && m.HasProperty("_HitPoints") && m.name.IndexOf("KF21_Exterior", StringComparison.OrdinalIgnoreCase) >= 0)
                            m.SetFloat("_HitPoints", shaderHp);
                    }
                }
            }
            ApplyToTransform(part.transform);
            if (_partVisuals.TryGetValue(part.gameObject.name, out var visList))
                foreach (var vt in visList) ApplyToTransform(vt);
        }

        private void HandlePartDetached(UnitPart part)
        {
            if (part == null) return;
            string n = part.gameObject.name;
            ReparentVisualsToPart(n);
            if (!_brokenParts.Add(n)) return;

            switch (n)
            {
                case "wingRoot_L":
                case "wing1_L":
                case "wing1_FL":
                    LeftWingBroken = true; LeftOuterBroken = true;
                    GetComponent<KF21DropTankController>()?.OnWingBroken(isLeft: true);
                    ExtinguishNavLight("navlight_L");
                    break;
                case "wing2_L":
                case "wing2_FL":
                case "wingtip_L":
                    LeftOuterBroken = true;
                    ExtinguishNavLight("navlight_L");
                    break;
                case "wingRoot_R":
                case "wing1_R":
                case "wing1_FR":
                    RightWingBroken = true; RightOuterBroken = true;
                    GetComponent<KF21DropTankController>()?.OnWingBroken(isLeft: false);
                    ExtinguishNavLight("navlight_R");
                    break;
                case "wing2_R":
                case "wing2_FR":
                case "wingtip_R":
                    RightOuterBroken = true;
                    ExtinguishNavLight("navlight_R");
                    break;
                case "nozzle_L":
                case "engine_L":
                    ExtinguishAfterburner(left: true);
                    break;
                case "nozzle_R":
                case "engine_R":
                    ExtinguishAfterburner(left: false);
                    break;
                case "cockpit":
                case "fuselage_F":
                    CockpitBroken = true;
                    break;
                case "fuselage_R":
                case "tail":
                    TailBroken = true;
                    ExtinguishAfterburner(left: true);
                    ExtinguishAfterburner(left: false);
                    break;
            }
        }

        public void OnNativePartFragmented(UnitPart part)
        {
            if (part == null) return;
            HandlePartDetached(part);
            string pn = part.gameObject != null ? part.gameObject.name : "";
            // Plan A (Authentic Vanilla Wreckage): NEVER vanish the cockpit pod or core fuselage hull on destruction!
            // Keep the charred cockpit tub, seat & pilot physically tumbling together; only darken screens & scorch exterior skin!
            if (string.Equals(pn, "cockpit", StringComparison.OrdinalIgnoreCase)
                || string.Equals(pn, "fuselage_F", StringComparison.OrdinalIgnoreCase)
                || string.Equals(pn, "fuselage_R", StringComparison.OrdinalIgnoreCase))
            {
                SyncPartHitPoints(part, 0f);
                foreach (var mr in part.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null) continue;
                    string mn = mr.gameObject.name;
                    if (mn == "Cockpit_LAD_FullScreen" || mn == "Cockpit_ISFD_Screen" || mn == "Cockpit_HUD_Holo")
                        mr.enabled = false;
                }
                return;
            }
            foreach (var mr in part.GetComponentsInChildren<MeshRenderer>(true))
                if (mr != null) mr.enabled = false;
        }

        private void ExtinguishNavLight(string navName)
        {
            foreach (var tr in GetComponentsInChildren<Transform>(true))
            {
                if (tr.name.StartsWith(navName, StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var lt in tr.GetComponentsInChildren<Light>(true)) lt.enabled = false;
                    foreach (var mr in tr.GetComponentsInChildren<MeshRenderer>(true)) mr.enabled = false;
                }
            }
        }

        private void ExtinguishAfterburner(bool left)
        {
            string suffix = left ? "_L" : "_R";
            foreach (var tr in GetComponentsInChildren<Transform>(true))
            {
                string n = tr.name;
                if ((n.Contains("afterburner") || n.Contains("heat_haze")) && n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var r in tr.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                    foreach (var ps in tr.GetComponentsInChildren<ParticleSystem>(true)) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    foreach (var lt in tr.GetComponentsInChildren<Light>(true)) lt.enabled = false;
                }
            }
        }

        private void UpdateCanopyCrack()
        {
            var can = GetComponentInChildren<Canopy>(true);
            if (can == null) return;
            int cracked = KF21Compat035Plugin.GetField<int>(can, "crackedAmount");
            if (cracked == _lastCanopyCrack || cracked <= 0) return;
            _lastCanopyCrack = cracked;
            foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.gameObject.name != "KF21_window_lf") continue;
                var mats = mr.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != null && mats[i].name.IndexOf("CanopyGlass", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _canopyGlassMatInst = mats[i];
                        // Physically-lit low-diffuse optical canopy glass (zero glare even under +9 EV night exposure!)
                        float alpha = Mathf.Clamp(0.038f + cracked * 0.07f, 0.038f, 0.28f);
                        _canopyGlassMatInst.SetColor("_BaseColor", new Color(0.05f, 0.06f, 0.08f, alpha));
                        return;
                    }
                }
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _subs.Count; i++)
            {
                var (p, onDet, onJointBrk, onDmg) = _subs[i];
                if (p == null) continue;
                try { p.OnDetach -= onDet; } catch { }
                try { p.onJointBroken -= onJointBrk; } catch { }
                try { p.onApplyDamage -= onDmg; } catch { }
            }
            if (_canopyGlassMatInst != null) { Destroy(_canopyGlassMatInst); _canopyGlassMatInst = null; }
        }
    }

    // Lightweight terrain-bouncing physics helper used strictly by jettisoned 1400L Drop Tanks
    public class KF21GroundWreckagePiece : MonoBehaviour
    {
        public Vector3 Velocity, AngularVelocity;
        public float RestHeight = 0.25f, Lifetime = 35f;
        public Transform IgnoreRoot;
        private const int GroundMask = ~((1 << 14) | (1 << 3) | (1 << 2));
        private const float MaxBounce = 3.0f;
        private float _age;
        private int _bounces;
        private bool _settled;

        private void Update()
        {
            float dt = Time.deltaTime; _age += dt;
            if (_age >= Lifetime) { Destroy(gameObject); return; }
            if (_settled || dt <= 0f || dt > 0.25f) return;
            Velocity += Physics.gravity * dt;
            Velocity *= Mathf.Max(0f, 1f - 0.08f * dt);
            Vector3 cur = transform.position, step = Velocity * dt;
            float dist = step.magnitude;
            if (dist > 0.001f && Velocity.y <= 1.0f)
            {
                var hits = Physics.RaycastAll(cur, step / dist, dist + RestHeight + 0.14f, GroundMask, QueryTriggerInteraction.Ignore);
                bool found = false; RaycastHit best = default; float bestD = float.MaxValue;
                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i].collider == null) continue;
                    if (IgnoreRoot != null && hits[i].collider.transform.root == IgnoreRoot) continue;
                    if (hits[i].distance < bestD) { bestD = hits[i].distance; best = hits[i]; found = true; }
                }
                if (found)
                {
                    transform.position = best.point + best.normal * RestHeight;
                    Vector3 vn = best.normal * Vector3.Dot(Velocity, best.normal);
                    Velocity = (Velocity - vn) * 0.72f - vn * (_bounces == 0 ? 0.36f : 0.20f);
                    if (Velocity.y > MaxBounce) Velocity.y = MaxBounce;
                    AngularVelocity *= 0.62f; _bounces++;
                    if (Velocity.sqrMagnitude < 1.2f && _bounces >= 2) { _settled = true; Velocity = AngularVelocity = Vector3.zero; }
                    return;
                }
            }
            Vector3 next = cur + step;
            float seaY = next.GlobalY();
            if (seaY <= 0f)
            {
                // Sink smoothly below ocean surface & clean up!
                Velocity *= Mathf.Max(0f, 1f - 5.0f * dt);
                Velocity.y = Mathf.Min(Velocity.y, -2.5f);
                if (seaY < -8f) { Destroy(gameObject); return; }
            }
            else if (Terrain.activeTerrain != null)
            {
                float ty = Terrain.activeTerrain.SampleHeight(next) + Terrain.activeTerrain.transform.position.y;
                if (next.y < ty + RestHeight && Velocity.y < 0f)
                {
                    next.y = ty + RestHeight;
                    Velocity.y = Mathf.Min(MaxBounce, -Velocity.y * (_bounces == 0 ? 0.36f : 0.20f));
                    Velocity.x *= 0.72f; Velocity.z *= 0.72f; AngularVelocity *= 0.62f; _bounces++;
                    if (Velocity.sqrMagnitude < 1.2f && _bounces >= 2) { _settled = true; Velocity = AngularVelocity = Vector3.zero; }
                }
            }
            transform.position = next;
            transform.Rotate(AngularVelocity * dt, Space.Self);
        }
    }

    // =========================================================================
    // 7. CONFORMAL BELLY BAY PNEUMATIC EJECTOR DROP-LAUNCH ANIMATION CONTROLLER
    //    - Converts all 4 semi-recessed belly missiles to downward pneumatic drop-launch
    //      (ejectionVelocity = -8.5 m/s downward, railLength = 0, 0.34s drop ignition delay!)
    //    - Drives 3D twin-piston hydraulic ejector racks punching straight down 0.34m on fire
    //      and smoothly retracting flush inside the stealth belly trough!
    // =========================================================================
    public class KF21BellyEjectorController : MonoBehaviour
    {
        private class BellyRack
        {
            public Transform PistonRoot;
            public Vector3 StowedLocalPos;
            public float Timer = -1f; // < 0 = stowed
        }

        private readonly Dictionary<MissileLauncher, BellyRack> _launcherToRack = new Dictionary<MissileLauncher, BellyRack>();
        private readonly List<BellyRack> _racks = new List<BellyRack>();
        private Material _chromeMat;
        private Material _rackMat;

        private void EnsureMats()
        {
            if (_chromeMat != null) return;
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _chromeMat = new Material(sh) { name = "Mat_KF21_BellyPistonChrome" };
            if (_chromeMat.HasProperty("_BaseColor")) _chromeMat.SetColor("_BaseColor", new Color(0.82f, 0.85f, 0.90f, 1f));
            if (_chromeMat.HasProperty("_Metallic")) _chromeMat.SetFloat("_Metallic", 0.94f);
            if (_chromeMat.HasProperty("_Smoothness")) _chromeMat.SetFloat("_Smoothness", 0.88f);

            _rackMat = new Material(sh) { name = "Mat_KF21_BellyEjectorPad" };
            if (_rackMat.HasProperty("_BaseColor")) _rackMat.SetColor("_BaseColor", new Color(0.18f, 0.20f, 0.23f, 1f));
            if (_rackMat.HasProperty("_Metallic")) _rackMat.SetFloat("_Metallic", 0.65f);
            if (_rackMat.HasProperty("_Smoothness")) _rackMat.SetFloat("_Smoothness", 0.50f);
        }

        public void RegisterBellyMount(int stationIdx, Transform hpTransform, GameObject mountObj)
        {
            if (hpTransform == null || mountObj == null) return;
            EnsureMats();

            var rack = BuildOrGetRack(stationIdx, hpTransform);
            foreach (var ml in mountObj.GetComponentsInChildren<MissileLauncher>(true))
            {
                if (ml == null) continue;
                // Authentic conformal belly pneumatic drop-launch (kicks straight down -8.5 m/s instead of rail-firing!)
                KF21Compat035Plugin.SetField(ml, "railLength", 0f);
                KF21Compat035Plugin.SetField(ml, "railSpeed", 0f);
                KF21Compat035Plugin.SetField(ml, "ejectionVelocity", new Vector3(0f, -8.5f, 0f));
                _launcherToRack[ml] = rack;
            }
        }

        private BellyRack BuildOrGetRack(int stationIdx, Transform hpTransform)
        {
            string rName = $"KF21_BellyEjector_{stationIdx}";
            Transform existing = hpTransform.Find(rName);
            if (existing != null)
            {
                for (int i = 0; i < _racks.Count; i++)
                    if (_racks[i].PistonRoot == existing) return _racks[i];
            }

            var rootGo = new GameObject(rName);
            rootGo.layer = 14;
            rootGo.transform.SetParent(hpTransform, false);
            rootGo.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            rootGo.transform.localRotation = Quaternion.identity;

            // Twin hydraulic chrome ejector pistons (fore & aft) + dark titanium sway-brace ejector saddle bar!
            CreatePrim(rootGo.transform, "Piston_Fwd", PrimitiveType.Cylinder, new Vector3(0f, 0.16f, +0.42f), new Vector3(0.036f, 0.18f, 0.036f), _chromeMat);
            CreatePrim(rootGo.transform, "Piston_Aft", PrimitiveType.Cylinder, new Vector3(0f, 0.16f, -0.42f), new Vector3(0.036f, 0.18f, 0.036f), _chromeMat);
            CreatePrim(rootGo.transform, "SaddleBar",  PrimitiveType.Cube,     new Vector3(0f, 0.00f,  0.00f), new Vector3(0.11f,  0.035f, 1.05f), _rackMat);
            rootGo.SetActive(false); // Completely hidden/stowed flush inside belly recess until fired!

            var rack = new BellyRack
            {
                PistonRoot = rootGo.transform,
                StowedLocalPos = rootGo.transform.localPosition,
                Timer = -1f
            };
            _racks.Add(rack);
            return rack;
        }

        private static void CreatePrim(Transform parent, string name, PrimitiveType type, Vector3 lpos, Vector3 lscale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.layer = 14;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lpos;
            go.transform.localScale = lscale;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null) mr.sharedMaterial = mat;
        }

        public void TryTriggerEject(MissileLauncher ml)
        {
            if (ml == null) return;
            if (_launcherToRack.TryGetValue(ml, out var rack) && rack != null && rack.PistonRoot != null)
            {
                rack.Timer = 0f;
                rack.PistonRoot.gameObject.SetActive(true);
            }
        }

        private void LateUpdate()
        {
            if (_racks.Count == 0) return;
            float dt = Time.deltaTime;
            if (dt <= 0f || dt > 0.2f) return;

            for (int i = 0; i < _racks.Count; i++)
            {
                var r = _racks[i];
                if (r.Timer < 0f || r.PistonRoot == null) continue;
                r.Timer += dt;

                // Phase 1 (0.00->0.075s): explosive downward pneumatic punch (0 -> -0.34m)
                // Phase 2 (0.075->0.22s): brief full-extension hold while missile clears belly
                // Phase 3 (0.22->0.66s): smooth hydraulic retraction back flush into stealth trough!
                float stroke;
                if (r.Timer < 0.075f)
                    stroke = Mathf.SmoothStep(0f, 1f, r.Timer / 0.075f);
                else if (r.Timer < 0.22f)
                    stroke = 1f;
                else if (r.Timer < 0.66f)
                    stroke = 1f - Mathf.SmoothStep(0f, 1f, (r.Timer - 0.22f) / 0.44f);
                else
                {
                    r.Timer = -1f;
                    r.PistonRoot.localPosition = r.StowedLocalPos;
                    r.PistonRoot.gameObject.SetActive(false);
                    continue;
                }
                r.PistonRoot.localPosition = r.StowedLocalPos + new Vector3(0f, -0.34f * stroke, 0f);
            }
        }

        private void OnDestroy()
        {
            if (_chromeMat != null) Destroy(_chromeMat);
            if (_rackMat != null) Destroy(_rackMat);
        }
    }

    // =========================================================================
    // 8. UNIVERSAL 3D BOUNDS AUTO-ALIGNMENT ENGINE FOR 3RD-PARTY WEAPON PACKS
    //    (ErogeWeaponPack 0.3.6 & AryxWeaponsPack 1.1.3)
    //    - Strips borrowed stock pylons, EWP_Suspension shoes, & belly external rails
    //    - Disables any accidental Colliders/Cameras/AudioListeners on mounted shells
    //    - Measures exact 8-corner Renderer.localBounds in hardpoint local space:
    //        * Set 1 (Conformal Belly x4): snaps missile centerline flush half-recessed
    //          at localY = -0.04m, centered X=0, Z=0 (matches vanilla AAM2_single_internal!)
    //        * Set 2-5 (Wing Conformal Pylons): snaps top rail/body 0.0mm flush against
    //          pylon bottom surface (localY = 0.00m) + enforces >= 30cm tarmac clearance!
    //    - Re-verifies once on Frame 1 LateUpdate in case 3rd-party Start() shifts children.
    // =========================================================================
    public class KF21MountAutoFitter : MonoBehaviour
    {
        private Aircraft _aircraft;
        private Hardpoint _hardpoint;
        private int _setIdx;
        private string _mountKey;
        private int _lateVerifyFrames;
        private static readonly HashSet<string> _loggedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] ThirdPartyPrefixes =
        {
            "EWP_", "PL10", "PL15", "PL16", "PL17", "AIM174B", "CM401",
            "YJ12", "YJ15E", "YJ18", "YJ19", "YJ91", "AGM84H", "AGM158",
            "RBS15", "P270", "ASN4G", "STRATUS", "BRAHMOS", "Aryx_"
        };

        public static bool IsThirdPartyMount(string mountKey, string goName)
        {
            for (int i = 0; i < ThirdPartyPrefixes.Length; i++)
            {
                string p = ThirdPartyPrefixes[i];
                if (!string.IsNullOrEmpty(mountKey) && mountKey.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (!string.IsNullOrEmpty(goName) && goName.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static void StripBorrowedPylonsOnly(GameObject root, bool isBelly)
        {
            if (root == null) return;
            var trs = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < trs.Length; i++)
            {
                var tr = trs[i];
                if (tr == null || tr == root.transform) continue;
                string nm = tr.name ?? "";
                bool strip = nm.StartsWith("stock_", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(nm, "EWP_StockPylon", StringComparison.OrdinalIgnoreCase)
                          || string.Equals(nm, "EWP_Suspension", StringComparison.OrdinalIgnoreCase);
                if (!strip && isBelly)
                    strip = nm.IndexOf("pylon", StringComparison.OrdinalIgnoreCase) >= 0
                         || nm.IndexOf("adapter", StringComparison.OrdinalIgnoreCase) >= 0;
                if (strip)
                {
                    foreach (var r in tr.GetComponentsInChildren<Renderer>(true))
                        if (r != null) r.enabled = false;
                }
            }
        }

        public void Initialize(Aircraft aircraft, Hardpoint hardpoint, int setIdx, string mountKey)
        {
            _aircraft = aircraft;
            _hardpoint = hardpoint;
            _setIdx = setIdx;
            _mountKey = string.IsNullOrEmpty(mountKey) ? gameObject.name : mountKey;
            _lateVerifyFrames = 2; // Re-check once after 3rd-party Start()/AttachToHardpoint runs!
            ApplyFit(logOnce: true);
        }

        private void LateUpdate()
        {
            if (_lateVerifyFrames <= 0)
            {
                enabled = false;
                return;
            }
            _lateVerifyFrames--;
            ApplyFit(logOnce: false);
        }

        private void ApplyFit(bool logOnce)
        {
            if (_aircraft == null || _hardpoint == null || _hardpoint.transform == null) return;
            Transform hpTr = _hardpoint.transform;
            bool isBelly = (_setIdx == 1);

            // 1. Neutralize any stray physical Colliders, Cameras, AudioListeners, or Rigidbodies on mounted shells
            //    (prevents mounted AGMs like KH-38 from colliding with tarmac/wing or hijacking camera!)
            foreach (var col in GetComponentsInChildren<Collider>(true))
                if (col != null && col.enabled) col.enabled = false;
            foreach (var cam in GetComponentsInChildren<Camera>(true))
                if (cam != null && cam.enabled) cam.enabled = false;
            foreach (var al in GetComponentsInChildren<AudioListener>(true))
                if (al != null && al.enabled) al.enabled = false;

            // 2. Strip redundant borrowed pylons, suspension shoes, & (on Belly Set 1) external pylon rails!
            StripBorrowedPylonsOnly(gameObject, isBelly);

            var mountedMissiles = GetComponentsInChildren<MountedMissile>(true);
            bool isMultiRack = mountedMissiles != null && mountedMissiles.Length >= 2;

            if (isBelly && mountedMissiles != null && mountedMissiles.Length > 0)
            {
                // Verify at least one enabled MeshRenderer exists INSIDE MountedMissile before hiding non-missile rail meshes
                bool hasMissileMesh = false;
                var allMr = GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < allMr.Length; i++)
                {
                    var mr = allMr[i];
                    if (mr != null && mr.enabled && mr.GetComponentInParent<MountedMissile>() != null)
                    { hasMissileMesh = true; break; }
                }
                if (hasMissileMesh)
                {
                    for (int i = 0; i < allMr.Length; i++)
                    {
                        var mr = allMr[i];
                        if (mr != null && mr.enabled && mr.GetComponentInParent<MountedMissile>() == null)
                            mr.enabled = false; // Hide external pylon/rail body on zero-pylon conformal belly trough!
                    }
                }
            }

            // 3. Measure exact 8-corner bounding box of ALL enabled MeshRenderers in hardpoint local space!
            var renderers = GetComponentsInChildren<MeshRenderer>(true);
            bool hasBounds = false;
            Vector3 bMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 bMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

            for (int i = 0; i < renderers.Length; i++)
            {
                var mr = renderers[i];
                if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds lb = mf.sharedMesh.bounds;
                if (lb.size.sqrMagnitude < 1e-6f) continue;

                Vector3 c = lb.center;
                Vector3 e = lb.extents;
                for (int cx = -1; cx <= 1; cx += 2)
                for (int cy = -1; cy <= 1; cy += 2)
                for (int cz = -1; cz <= 1; cz += 2)
                {
                    Vector3 wp = mr.transform.TransformPoint(new Vector3(c.x + cx * e.x, c.y + cy * e.y, c.z + cz * e.z));
                    Vector3 lp = hpTr.InverseTransformPoint(wp);
                    if (lp.x < bMin.x) bMin.x = lp.x; if (lp.x > bMax.x) bMax.x = lp.x;
                    if (lp.y < bMin.y) bMin.y = lp.y; if (lp.y > bMax.y) bMax.y = lp.y;
                    if (lp.z < bMin.z) bMin.z = lp.z; if (lp.z > bMax.z) bMax.z = lp.z;
                    hasBounds = true;
                }
            }
            if (!hasBounds) return;

            Vector3 bCenter = (bMin + bMax) * 0.5f;
            float dx = 0f, dy = 0f, dz = 0f;

            if (isBelly)
            {
                // Conformal Belly Bay (x4): center horizontally in trough (X=0), tuck half-recessed (centerY=-0.04m),
                // and center longitudinally inside the 4.2m conformal groove (Z=0)!
                dx = Mathf.Clamp(-bCenter.x, -0.45f, 0.45f);
                dy = Mathf.Clamp(-0.04f - bCenter.y, -0.40f, 0.55f);
                dz = Mathf.Clamp(-bCenter.z, -1.25f, 1.25f);
            }
            else
            {
                // Wing Conformal Pylons (Set 2-5): bottom rail surface is at exact localY = 0.000m!
                // Multi-racks seat flat top lug at +0.015m; single missiles/AGMs tuck fin-tip +0.035m for 0mm body contact!
                float targetMaxY = isMultiRack ? 0.015f : 0.035f;
                dx = Mathf.Clamp(-bCenter.x, -0.55f, 0.55f);
                dy = Mathf.Clamp(targetMaxY - bMax.y, -0.55f, 0.65f);
                if (Mathf.Abs(bCenter.z) > 0.50f)
                    dz = Mathf.Clamp(-bCenter.z, -1.10f, 1.10f);

                // Tarmac clearance guard (ground plane is root Y = -2.230m -> enforce >= -1.93m / 30cm clearance!)
                Vector3 lowestWorld = hpTr.TransformPoint(new Vector3(bCenter.x + dx, bMin.y + dy, bCenter.z + dz));
                float lowestRootY = _aircraft.transform.InverseTransformPoint(lowestWorld).y;
                if (lowestRootY < -1.93f)
                {
                    float lift = Mathf.Clamp(-1.93f - lowestRootY, 0f, 0.22f);
                    dy += lift;
                }
            }

            if (Mathf.Abs(dx) > 0.005f || Mathf.Abs(dy) > 0.005f || Mathf.Abs(dz) > 0.005f)
            {
                transform.localPosition += new Vector3(dx, dy, dz);
                if (logOnce)
                {
                    string sig = $"S{_setIdx}:{_mountKey}";
                    if (_loggedKeys.Add(sig))
                        KF21Compat035Plugin.Log?.LogInfo(
                            $"[KF21AutoFit] Set{_setIdx} '{_mountKey}' ({(isMultiRack ? "rack" : "single")}): " +
                            $"shift=({dx:+0.000},{dy:+0.000},{dz:+0.000}) from bounds Y=[{bMin.y:F2}..{bMax.y:F2}] Z=[{bMin.z:F2}..{bMax.z:F2}]");
                }
            }
        }
    }

    // =========================================================================
    // 9. HEAVY-LOAD LANDING GEAR SUSPENSION COMPENSATOR
    //    Keeps KF-21's ground ride height & cockpit eye level steady even when
    //    carrying 3-6 tons of heavy AGMs/AShMs (KH-38MT x3, BrahMos, P-270, etc.)!
    // =========================================================================
    public class KF21GearLoadCompensator : MonoBehaviour
    {
        private Aircraft _aircraft;
        private readonly Dictionary<LandingGear, (float baseSpring, float baseDamp)> _baseRates
            = new Dictionary<LandingGear, (float, float)>();
        private int _pendingFrames;

        public void NotifyLoadChanged(Aircraft ac)
        {
            _aircraft = ac;
            _pendingFrames = 3; // Wait until all hardpoint mounts finish spawning & updating mass
            enabled = true;
        }

        private void LateUpdate()
        {
            if (_pendingFrames > 0) { _pendingFrames--; return; }
            enabled = false;
            if (_aircraft == null) return;

            var gearList = new List<LandingGear>(_aircraft.GetComponentsInChildren<LandingGear>(true));
            if (_aircraft.partLookup != null)
            {
                for (int i = 0; i < _aircraft.partLookup.Count; i++)
                {
                    var up = _aircraft.partLookup[i];
                    if (up == null) continue;
                    foreach (var clg in up.GetComponentsInChildren<LandingGear>(true))
                        if (clg != null && !gearList.Contains(clg)) gearList.Add(clg);
                }
            }
            if (gearList.Count == 0) return;
            var gears = gearList.ToArray();

            // Compute total aircraft mass (dry + fuel + mounted ordnance)
            float totalMass = 0f;
            if (_aircraft.partLookup != null)
            {
                for (int i = 0; i < _aircraft.partLookup.Count; i++)
                {
                    var up = _aircraft.partLookup[i];
                    if (up != null && up.rb != null) totalMass += up.rb.mass;
                }
            }
            if (totalMass < 12000f) totalMass = 17700f;

            // Baseline clean takeoff mass ~17,700 kg; scale springRate smoothly up to 1.65x with matched damping
            // (prevents underdamped bounce or gear twist on moving carrier decks while holding heavy AGM ride height!)
            float scale = Mathf.Clamp(totalMass / 17700f, 1.0f, 1.65f);
            float dampScale = scale;

            for (int i = 0; i < gears.Length; i++)
            {
                var g = gears[i];
                if (g == null) continue;
                if (!_baseRates.TryGetValue(g, out var br))
                {
                    br = (KF21Compat035Plugin.GetField<float>(g, "springRate"),
                          KF21Compat035Plugin.GetField<float>(g, "dampingRate"));
                    if (br.baseSpring <= 1000f) continue;
                    _baseRates[g] = br;
                }
                KF21Compat035Plugin.SetField(g, "springRate", br.baseSpring * scale);
                KF21Compat035Plugin.SetField(g, "dampingRate", br.baseDamp * dampScale);
            }

            // Also reinforce undamaged wing/carry-through PhysX joints proportionally to heavy ordnance mass
            // so hanging 4-6 tons of BrahMos/KH-38/GBU-31 NEVER snaps an intact wing on spawn or during 10G maneuvers!
            if (_aircraft.partLookup != null && scale > 1.05f)
            {
                float wingBoost = Mathf.Clamp(scale * 1.15f, 1.0f, 1.95f);
                for (int i = 0; i < _aircraft.partLookup.Count; i++)
                {
                    var ap = _aircraft.partLookup[i] as AeroPart;
                    if (ap == null || ap.hitPoints < 95f || ap.IsDetached()) continue;
                    string pn = ap.gameObject.name;
                    if (pn != "wing1_L" && pn != "wing1_R" && pn != "wing2_L" && pn != "wing2_R"
                        && pn != "wingtip_L" && pn != "wingtip_R" && pn != "gearbay_L" && pn != "gearbay_R"
                        && pn != "wingRoot_L" && pn != "wingRoot_R")
                        continue;
                    var joints = KF21Compat035Plugin.GetField<PartJoint[]>(ap, "joints");
                    if (joints == null) continue;
                    for (int ji = 0; ji < joints.Length; ji++)
                    {
                        var uj = KF21Compat035Plugin.GetField<Joint>(joints[ji], "joint");
                        if (uj == null) continue;
                        float minHeavy = 2600000f * wingBoost;
                        if (uj.breakForce  < minHeavy) uj.breakForce  = minHeavy;
                        if (uj.breakTorque < minHeavy) uj.breakTorque = minHeavy;
                    }
                }
            }
        }
    }
}
