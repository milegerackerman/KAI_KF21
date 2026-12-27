using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Blueprinter;
using Object = UnityEngine.Object;

public static class KF21ModBuilder
{
    public const string ModName = "KF21Mod";
    public const string ModRoot = "Assets/Blueprinter/Mods/" + ModName;
    public const string OutputDir = @"D:\gemini\KF21_Boramae\build_nobp";
    public const string AircraftKey = "KF21_Boramae";

    // Align KF-21 (tires at Y=-1.992, seat at Z=+4.52, nose at Z=+8.06, nozzles at Z=-5.58)
    // onto KR-67 Ifrit / Multirole1 root (tires at Y=-2.23, pilot/seat at Z=+6.38, nose at Z=+9.40)
    private static readonly Vector3 ModelOffset = new Vector3(0.0f, -0.24f, +1.85f);

    public static void Build()
    {
        try
        {
            BuildInner();
            Debug.Log("[KF21Build] SUCCESS!");
        }
        catch (Exception ex)
        {
            Debug.LogError("[KF21Build] FAILED: " + ex);
            EditorApplication.Exit(1);
        }
    }

    private static void BuildInner()
    {
        EnsureFolder("Assets/Blueprinter/Mods");
        EnsureFolder(ModRoot);
        EnsureFolder(ModRoot + "/Models");
        EnsureFolder(ModRoot + "/Materials");
        EnsureFolder(ModRoot + "/Textures");
        EnsureFolder(ModRoot + "/Textures/Liveries");
        EnsureFolder(ModRoot + "/Icons");
        EnsureFolder(ModRoot + "/Definitions");
        EnsureFolder(ModRoot + "/Prefabs");

        AssetDatabase.Refresh();
        ConfigureTextures();
        ConfigureFbx(ModRoot + "/Models/KF21_Boramae.fbx");
        ConfigureFbx(ModRoot + "/Models/KF21_Pylons.fbx");
        ConfigureFbx(ModRoot + "/Models/KF21_DropTank_1400L.fbx");

        var mats = CreateMaterials();

        // Load vanilla KR-67 Ifrit (Multirole1) donor assets from _donotship (read-only!)
        var baseDef = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
            "Assets/Blueprinter/_donotship/MonoBehaviour/Multirole1_PLACEHOLDER.asset");
        var baseParams = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
            "Assets/Blueprinter/_donotship/MonoBehaviour/Multirole1_parameters_PLACEHOLDER.asset");
        var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Blueprinter/_donotship/GameObject/Multirole1_PLACEHOLDER.prefab");

        if (baseDef == null || baseParams == null || basePrefab == null)
            throw new Exception("Missing Multirole1 (KR-67 Ifrit) base assets in _donotship!");

        // Create ALL 6 high-precision 4K 3D-projected seamless LiveryData assets (replacing old prototype skins!)
        var liveries = new (string displayName, string guid)[]
        {
            ("BDF Low-Vis Ghost",          CreateLiveryAsset("KF21_Livery_01_BDF_Ghost",        LoadTex("Liveries/KF21_Livery_01_BDF_Ghost.png",        maxSize: 4096), 0.60f)),
            ("PALA Maritime Splinter",     CreateLiveryAsset("KF21_Livery_02_PALA_Splinter",    LoadTex("Liveries/KF21_Livery_02_PALA_Splinter.png",    maxSize: 4096), 0.56f)),
            ("ROKAF Operational Block 1",  CreateLiveryAsset("KF21_Livery_03_ROKAF_Block1",     LoadTex("Liveries/KF21_Livery_03_ROKAF_Block1.png",     maxSize: 4096), 0.62f)),
            ("Boramae Obsidian Stealth",   CreateLiveryAsset("KF21_Livery_04_Obsidian_Stealth", LoadTex("Liveries/KF21_Livery_04_Obsidian_Stealth.png", maxSize: 4096), 0.42f)),
            ("Arctic Aggressor (RED 21)",  CreateLiveryAsset("KF21_Livery_05_Arctic_Aggressor", LoadTex("Liveries/KF21_Livery_05_Arctic_Aggressor.png", maxSize: 4096), 0.66f)),
            ("Desert Sand Viper (21-608)", CreateLiveryAsset("KF21_Livery_06_Desert_Viper",     LoadTex("Liveries/KF21_Livery_06_Desert_Viper.png",     maxSize: 4096), 0.50f)),
        };

        // Build custom 1400L Jettisonable Wing-Root Drop Tank WeaponMount!
        var dropTankMount = BuildDropTank1400LMount(mats);

        var kfParams = Object.Instantiate(baseParams);
        kfParams.name = "KF21_Parameters";
        ConfigureParameters(kfParams, liveries, dropTankMount);
        SaveOrReplaceAsset(kfParams, ModRoot + "/Definitions/KF21_Parameters.asset");

        var kfDef = Object.Instantiate(baseDef);
        kfDef.name = "KF21_Boramae_Def";
        ConfigureDefinition(kfDef, kfParams);
        SaveOrReplaceAsset(kfDef, ModRoot + "/Definitions/KF21_Boramae_Def.asset");

        // Build KF-21 Aircraft Prefab cloned from KR-67 Ifrit (Multirole1)
        var kfPrefab = BuildAircraftPrefab(basePrefab, kfDef, mats, dropTankMount);

        var defSo = new SerializedObject(kfDef);
        defSo.FindProperty("unitPrefab").objectReferenceValue = kfPrefab;
        defSo.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(kfDef);
        EditorUtility.SetDirty(kfParams);

        CreateHangarOp();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        var checkDef = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ModRoot + "/Definitions/KF21_Boramae_Def.asset");
        var checkPrefab = new SerializedObject(checkDef).FindProperty("unitPrefab").objectReferenceValue;
        if (checkPrefab == null)
            throw new Exception("KF21_Boramae_Def.unitPrefab is null after SaveAssets!");

        Directory.CreateDirectory(OutputDir);
        foreach (var oldFile in Directory.GetFiles(OutputDir, "*.nobp"))
            File.Delete(oldFile);

        Debug.Log("[KF21Build] Invoking Blueprinter ModBuilder.Build...");
        ModBuilder.Build(ModName, AircraftKey, "1.0.0", OutputDir);

        var builtFiles = Directory.GetFiles(OutputDir, "*.nobp");
        if (builtFiles.Length == 0)
            throw new Exception("ModBuilder.Build did not produce a .nobp file in " + OutputDir);
        foreach (var f in builtFiles)
            Debug.Log("[KF21Build] Built .nobp: " + f + " (" + new FileInfo(f).Length + " bytes)");
    }

    private static void ConfigureTextures()
    {
        string texFolder = ModRoot + "/Textures";
        if (!AssetDatabase.IsValidFolder(texFolder)) return;
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { texFolder }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti == null) continue;
            string fn = Path.GetFileName(p).ToLowerInvariant();
            bool dirty = false;

            if (fn.Contains("_normal"))
            {
                if (ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
            }
            else if (fn.StartsWith("kf21_cockpit_"))
            {
                if (ti.textureCompression != TextureImporterCompression.Uncompressed) { ti.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (ti.anisoLevel != 8) { ti.anisoLevel = 8; dirty = true; }
            }
            else if (fn.StartsWith("kf21_livery_") || fn.Contains("albedo"))
            {
                if (ti.maxTextureSize != 4096) { ti.maxTextureSize = 4096; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
                if (ti.anisoLevel != 8) { ti.anisoLevel = 8; dirty = true; }
            }
            else if (fn.Contains("roughness") || fn.Contains("_spec") || fn.Contains("_metallic") || fn.Contains("metallicgloss"))
            {
                if (ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
                if (ti.alphaSource != TextureImporterAlphaSource.FromInput) { ti.alphaSource = TextureImporterAlphaSource.FromInput; dirty = true; }
                if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; dirty = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
            }
            if (dirty) ti.SaveAndReimport();
        }
    }

    private static void ConfigureFbx(string fbxPath)
    {
        var mi = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (mi == null) throw new Exception("Missing FBX at " + fbxPath);
        mi.globalScale = 1.0f;
        mi.useFileScale = true;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.isReadable = true;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        mi.SaveAndReimport();
    }

    private static Texture2D LoadTex(string relPath, bool isNormal = false, bool isLinear = false, bool crispUi = false, int maxSize = 2048)
    {
        string p = ModRoot + "/Textures/" + relPath;
        var ti = AssetImporter.GetAtPath(p) as TextureImporter;
        if (ti != null)
        {
            bool changed = false;
            if (isNormal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
            if (isLinear && ti.sRGBTexture) { ti.sRGBTexture = false; changed = true; }
            if (crispUi && ti.textureCompression != TextureImporterCompression.Uncompressed) { ti.textureCompression = TextureImporterCompression.Uncompressed; changed = true; }
            if (!crispUi && ti.maxTextureSize < maxSize) { ti.maxTextureSize = maxSize; changed = true; }
            if (changed) ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    private static Material CreateLitMat(Shader sh, string name, Color baseCol, Texture2D albedo, Texture2D normal,
        float metallic, float smoothness, bool doubleSided = false, bool transparent = false,
        Color? emission = null, Texture2D emissionMap = null)
    {
        string path = ModRoot + "/Materials/" + name + ".mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
            AssetDatabase.DeleteAsset(path);

        var m = new Material(sh);
        m.name = name;
        m.SetColor("_BaseColor", baseCol);
        if (albedo != null) { m.SetTexture("_BaseMap", albedo); m.SetTexture("_MainTex", albedo); }
        if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 0.65f); m.EnableKeyword("_NORMALMAP"); }
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Cull", doubleSided ? 0f : 2f);
        if (transparent)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        if (emission.HasValue || emissionMap != null)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", emission ?? Color.white);
            if (emissionMap != null) m.SetTexture("_EmissionMap", emissionMap);
        }
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Material CreateUnlitGlassMat(string name, Color baseCol)
    {
        string path = ModRoot + "/Materials/" + name + ".mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
            AssetDatabase.DeleteAsset(path);
        // Physically-lit URP/Lit Transparent (NOT Unlit!) so night auto-exposure NEVER turns glass into a blinding white wall!
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
        var m = new Material(sh);
        m.name = name;
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetColor("_BaseColor", baseCol);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", 0f);
        m.SetFloat("_Metallic", 0.02f);
        m.SetFloat("_Smoothness", 0.85f);
        m.SetFloat("_SpecularHighlights", 0f);
        m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        m.DisableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", Color.black);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Dictionary<string, Material> CreateMaterials()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
        if (urpLit == null) throw new Exception("URP Lit shader not found!");

        var extTex      = LoadTex("Liveries/KF21_Livery_01_BDF_Ghost.png", maxSize: 4096);
        var extDmg01    = LoadTex("Liveries/KF21_Livery_01_BDF_Ghost_Dmg.png", maxSize: 2048);
        var extNorm     = LoadTex("KF21_Body_Normal_DCS.png", isNormal: true, maxSize: 4096) ?? LoadTex("Fuz_normal.png", isNormal: true, maxSize: 2048);
        var extMetGloss = LoadTex("KF21_Body_MetallicGloss.png", isLinear: true, maxSize: 2048);
        var extAO       = LoadTex("KF21_Body_AO_DCS.png", isLinear: true, maxSize: 2048);
        var dmgNorm     = LoadTex("KF21_Body_Damaged_Normal.png", isNormal: true, maxSize: 2048) ?? extNorm;
        var dmgMetGloss = LoadTex("KF21_Body_Damaged_MetallicGloss.png", isLinear: true, maxSize: 2048) ?? extMetGloss;
        var brkAlb      = LoadTex("KF21_DamageBreak_Albedo.png", maxSize: 1024);
        var brkNorm     = LoadTex("KF21_DamageBreak_Normal.png", isNormal: true, maxSize: 1024);
        var intRibAlb   = LoadTex("KF21_InternalStruct_Albedo.png", maxSize: 1024);
        var intRibNorm  = LoadTex("KF21_InternalStruct_Normal.png", isNormal: true, maxSize: 1024);
        var intRibMet   = LoadTex("KF21_InternalStruct_MetallicGloss.png", isLinear: true, maxSize: 1024);
        var abLinAlb    = LoadTex("KF21_AB_Liner_Albedo.png", maxSize: 1024);
        var abLinNorm   = LoadTex("KF21_AB_Liner_Normal.png", isNormal: true, maxSize: 1024);
        var abLinMet    = LoadTex("KF21_AB_Liner_MetallicGloss.png", isLinear: true, maxSize: 1024);
        var intTex  = LoadTex("Int_albedo.png", maxSize: 4096);
        var intNorm = LoadTex("Int_normal.png", isNormal: true, maxSize: 1024);
        var ckpTex  = LoadTex("Cockpit_albedo.png", maxSize: 4096);
        var posTex  = LoadTex("pos_lights.png", crispUi: true);
        var tankTex = LoadTex("KF21_DropTank_Albedo.png", maxSize: 1024);

        // DCS-Grade v6 Cockpit PBR Maps (Brushed Anodized Metal w/ Wear+Rivets, 2x2 Carbon, Cordura Leather!)
        var ckpMetAlb = LoadTex("KF21_Ckp_Metal_Albedo.png",   maxSize: 1024);
        var ckpMetNrm = LoadTex("KF21_Ckp_Metal_Normal.png",   isNormal: true, maxSize: 1024);
        var ckpMetMap = LoadTex("KF21_Ckp_Metal_Metallic.png", maxSize: 1024);
        var ckpCrbAlb = LoadTex("KF21_Ckp_Carbon_Albedo.png",  maxSize: 512);
        var ckpCrbNrm = LoadTex("KF21_Ckp_Carbon_Normal.png",  isNormal: true, maxSize: 512);
        var ckpFabAlb = LoadTex("KF21_Ckp_Fabric_Albedo.png",  maxSize: 512);
        var ckpFabNrm = LoadTex("KF21_Ckp_Fabric_Normal.png",  isNormal: true, maxSize: 512);

        Material WithMetMap(Material m, Texture2D metTex, float tile = 1f)
        {
            if (m != null && metTex != null && m.HasProperty("_MetallicGlossMap"))
            {
                m.SetTexture("_MetallicGlossMap", metTex);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            if (m != null && Mathf.Abs(tile - 1f) > 0.01f)
            {
                if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", new Vector2(tile, tile));
                if (m.HasProperty("_BumpMap")) m.SetTextureScale("_BumpMap", new Vector2(tile, tile));
            }
            return m;
        }

        // True Vanilla Nuclear Option Shader Graphs/AircraftSkin Material (smooth 100->0 HP progressive skin damage + 2K 3D AO + 4K Normal!)
        Material CreateVanillaAircraftSkinMat(string name, Texture2D livTex, Texture2D dmgTex, Texture2D nrmTex, Texture2D dmgNrmTex, Texture2D metTex, Texture2D aoTex)
        {
            string path = $"{ModRoot}/Materials/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
            var srcSkin = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blueprinter/_donotship/Material/Multirole1_skin_PLACEHOLDER.mat");
            Material m = srcSkin != null ? new Material(srcSkin) : new Material(urpLit);
            m.name = name;
            if (m.HasProperty("_Livery") && livTex != null) m.SetTexture("_Livery", livTex);
            if (m.HasProperty("_Basecolor") && livTex != null) m.SetTexture("_Basecolor", livTex);
            if (m.HasProperty("_BasecolorDmg") && dmgTex != null) m.SetTexture("_BasecolorDmg", dmgTex);
            if (m.HasProperty("_Normal") && nrmTex != null) m.SetTexture("_Normal", nrmTex);
            if (m.HasProperty("_NormalDmg") && dmgNrmTex != null) m.SetTexture("_NormalDmg", dmgNrmTex);
            if (m.HasProperty("_Metallic") && metTex != null) m.SetTexture("_Metallic", metTex);
            if (m.HasProperty("_AO")) m.SetTexture("_AO", aoTex); // Real 2K Cycles 3D Structural + Panel/Rivet Crevice AO!
            if (m.HasProperty("_HitPoints")) m.SetFloat("_HitPoints", 100f);
            if (m.HasProperty("_Damage")) m.SetFloat("_Damage", 0f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.60f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.66f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        var extVanillaMat = CreateVanillaAircraftSkinMat("Mat_KF21_Exterior", extTex, extDmg01 ?? extTex, extNorm, dmgNorm, extMetGloss, extAO);
        var dmg01 = WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Exterior_Damaged_01_BDF_Ghost",      Color.white, extDmg01 ?? extTex, dmgNorm, 1.0f, 0.84f, doubleSided: true), dmgMetGloss);
        var dmg02 = WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Exterior_Damaged_02_PALA_Splinter",  Color.white, LoadTex("Liveries/KF21_Livery_02_PALA_Splinter_Dmg.png",  maxSize: 2048) ?? extTex, dmgNorm, 1.0f, 0.84f, doubleSided: true), dmgMetGloss);
        var dmg03 = WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Exterior_Damaged_03_ROKAF_Block1",   Color.white, LoadTex("Liveries/KF21_Livery_03_ROKAF_Block1_Dmg.png",   maxSize: 2048) ?? extTex, dmgNorm, 1.0f, 0.84f, doubleSided: true), dmgMetGloss);
        var dmg04 = WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Exterior_Damaged_04_Obsidian_Stealth", Color.white, LoadTex("Liveries/KF21_Livery_04_Obsidian_Stealth_Dmg.png", maxSize: 2048) ?? extTex, dmgNorm, 1.0f, 0.84f, doubleSided: true), dmgMetGloss);
        var dmg05 = WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Exterior_Damaged_05_Arctic_Aggressor", Color.white, LoadTex("Liveries/KF21_Livery_05_Arctic_Aggressor_Dmg.png", maxSize: 2048) ?? extTex, dmgNorm, 1.0f, 0.84f, doubleSided: true), dmgMetGloss);
        var dmg06 = WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Exterior_Damaged_06_Desert_Viper",   Color.white, LoadTex("Liveries/KF21_Livery_06_Desert_Viper_Dmg.png",   maxSize: 2048) ?? extTex, dmgNorm, 1.0f, 0.84f, doubleSided: true), dmgMetGloss);

        Material AntiGlarePanel(Material m)
        {
            if (m == null) return m;
            if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
            if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            return m;
        }

        // Disables Unity's outdoor skybox cubemap reflection inside the cockpit (prevents fake bright
        // sky-blue patches on stick, knob caps, throttle rails & anodized cockpit housings!), while
        // preserving realistic direct-sun specular highlights!
        Material CockpitNoSkyRefl(Material m)
        {
            if (m == null) return m;
            if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            return m;
        }

        var dict = new Dictionary<string, Material>
        {
            ["Mat_KF21_Exterior"]                        = extVanillaMat,
            ["Mat_KF21_Exterior_Damaged"]                = dmg01,
            ["Mat_KF21_Exterior_Damaged_01_BDF_Ghost"]   = dmg01,
            ["Mat_KF21_Exterior_Damaged_02_PALA_Splinter"] = dmg02,
            ["Mat_KF21_Exterior_Damaged_03_ROKAF_Block1"] = dmg03,
            ["Mat_KF21_Exterior_Damaged_04_Obsidian_Stealth"] = dmg04,
            ["Mat_KF21_Exterior_Damaged_05_Arctic_Aggressor"] = dmg05,
            ["Mat_KF21_Exterior_Damaged_06_Desert_Viper"] = dmg06,
            ["Mat_KF21_DamageBreak"]                     = CreateLitMat(urpLit, "Mat_KF21_DamageBreak",      Color.white, brkAlb, brkNorm, 0.34f, 0.26f, doubleSided: true),
            ["Mat_KF21_IntakeLiner"]                     = AntiGlarePanel(CreateLitMat(urpLit, "Mat_KF21_IntakeLiner",      new Color(0.024f, 0.027f, 0.032f, 1f), null, null, 0.06f, 0.14f, doubleSided: true)),
            ["Mat_KF21_AB_Liner"]                        = WithMetMap(CreateLitMat(urpLit, "Mat_KF21_AB_Liner",           Color.white, abLinAlb, abLinNorm, 1.0f, 0.65f, doubleSided: true), abLinMet),
            ["Mat_KF21_AB_Inconel"]                      = CreateLitMat(urpLit, "Mat_KF21_AB_Inconel",                    new Color(0.24f, 0.22f, 0.21f, 1f), null, null, 0.78f, 0.52f, doubleSided: true),
            ["Mat_KF21_AB_HeatTint"]                     = CreateLitMat(urpLit, "Mat_KF21_AB_HeatTint",                   new Color(0.42f, 0.32f, 0.22f, 1f), null, null, 0.84f, 0.58f, doubleSided: true),
            ["Mat_KF21_DropTank"]         = CreateLitMat(urpLit, "Mat_KF21_DropTank",         Color.white, tankTex, null, 0.28f, 0.44f, doubleSided: false),
            ["Mat_KF21_Metal"]            = CreateLitMat(urpLit, "Mat_KF21_Metal",            Color.white, intTex, intNorm, 0.46f, 0.58f, doubleSided: true),
            ["Mat_KF21_Tire"]             = CreateLitMat(urpLit, "Mat_KF21_Tire",             Color.white, intTex, intNorm, 0.05f, 0.18f, doubleSided: true),
            ["Mat_KF21_Interior"]                        = CockpitNoSkyRefl(WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Interior",         new Color(0.56f, 0.59f, 0.63f, 1f), ckpMetAlb, ckpMetNrm, 0.24f, 0.34f, doubleSided: true), ckpMetMap)),
            ["Mat_KF21_CanopyGlass"]      = CreateUnlitGlassMat("Mat_KF21_CanopyGlass",       new Color(1.00f, 1.00f, 1.00f, 0.015f)),
            ["Mat_KF21_HUD_Glass"]        = CreateUnlitGlassMat("Mat_KF21_HUD_Glass",         new Color(0.85f, 1.00f, 0.90f, 0.06f)),
            ["Mat_KF21_DarkGlass"]        = CreateLitMat(urpLit, "Mat_KF21_DarkGlass",        new Color(0.03f, 0.05f, 0.08f, 1f), null, null, 0.15f, 0.88f),
            ["Mat_KF21_HeadlightGlass"]   = CreateLitMat(urpLit, "Mat_KF21_HeadlightGlass",   new Color(0.95f, 0.98f, 1f, 0.6f), null, null, 0.05f, 0.90f, transparent: true, emission: new Color(1.2f, 1.3f, 1.4f)),
            ["Mat_KF21_PosLight"]         = CreateLitMat(urpLit, "Mat_KF21_PosLight",         Color.white, posTex, null, 0.10f, 0.85f, emission: new Color(1.4f, 0.4f, 0.2f)),

            // Single Edge-to-Edge 20"x8" Seamless LAD Touchscreen (subtle cyan anti-glare sheen!)
            ["Mat_KF21_LAD_Full"]         = CreateLitMat(urpLit, "Mat_KF21_LAD_Full",         new Color(0.010f, 0.020f, 0.030f, 1f), null, null, 0.08f, 0.94f),

            // DCS-Grade v6 3D Cockpit PBR & Backlit Materials (ALL cockpit parts shielded from outdoor skybox cubemap glare!)
            ["Mat_KF21_Ckp_MatteBlack"]   = CockpitNoSkyRefl(WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Ckp_MatteBlack",   new Color(0.72f, 0.75f, 0.79f, 1f), ckpMetAlb, ckpMetNrm, 0.22f, 0.34f), ckpMetMap)),
            ["Mat_KF21_Ckp_Coaming"]      = CockpitNoSkyRefl(WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Ckp_Coaming",      new Color(0.82f, 0.85f, 0.89f, 1f), ckpMetAlb, ckpMetNrm, 0.24f, 0.36f), ckpMetMap)),
            ["Mat_KF21_Ckp_Anodized"]     = CockpitNoSkyRefl(WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Ckp_Anodized",     new Color(0.88f, 0.91f, 0.95f, 1f), ckpMetAlb, ckpMetNrm, 0.38f, 0.44f), ckpMetMap)),
            ["Mat_KF21_Ckp_LightAlum"]    = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_KF21_Ckp_LightAlum",    new Color(0.46f, 0.48f, 0.52f, 1f), null, ckpMetNrm, 0.36f, 0.42f)),
            ["Mat_KF21_Ckp_DarkBronze"]   = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_KF21_Ckp_DarkBronze",   new Color(0.18f, 0.095f, 0.088f, 1f), null, ckpMetNrm, 0.34f, 0.44f)),
            ["Mat_KF21_Ckp_Carbon"]       = CockpitNoSkyRefl(WithMetMap(CreateLitMat(urpLit, "Mat_KF21_Ckp_Carbon",       Color.white, ckpCrbAlb, ckpCrbNrm, 0.20f, 0.50f), null, tile: 2.0f)),
            ["Mat_KF21_Ckp_Metal"]        = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_KF21_Ckp_Metal",        new Color(0.46f, 0.49f, 0.53f, 1f), null, null, 0.58f, 0.52f)),
            ["Mat_KF21_Ckp_Chrome"]       = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_KF21_Ckp_Chrome",       new Color(0.72f, 0.75f, 0.79f, 1f), null, null, 0.66f, 0.64f)),
            ["Mat_KF21_Ckp_Mirror"]       = CreateLitMat(urpLit, "Mat_KF21_Ckp_Mirror",       new Color(0.80f, 0.86f, 0.92f, 1f), null, null, 0.28f, 0.92f, emission: new Color(0.16f, 0.22f, 0.28f)),
            ["Mat_KF21_Ckp_Button"]       = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_KF21_Ckp_Button",       new Color(0.16f, 0.17f, 0.19f, 1f), null, null, 0.12f, 0.36f)),
            ["Mat_KF21_Ckp_Keycap"]       = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_KF21_Ckp_Keycap",       new Color(0.38f, 0.41f, 0.44f, 1f), null, null, 0.16f, 0.38f)),
            ["Mat_KF21_Ckp_GripRubber"]   = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_KF21_Ckp_GripRubber",   new Color(0.32f, 0.34f, 0.37f, 1f), ckpFabAlb, ckpFabNrm, 0.04f, 0.20f)),
            ["Mat_KF21_Ckp_LeatherPad"]   = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_KF21_Ckp_LeatherPad",   new Color(0.82f, 0.84f, 0.86f, 1f), ckpFabAlb, ckpFabNrm, 0.04f, 0.28f)),
            ["Mat_KF21_Ckp_LedGreen"]     = CreateLitMat(urpLit, "Mat_KF21_Ckp_LedGreen",     new Color(0.08f, 0.72f, 0.26f, 1f), null, null, 0.08f, 0.45f, emission: new Color(0.06f, 0.58f, 0.20f)),
            ["Mat_KF21_Ckp_LedAmber"]     = CreateLitMat(urpLit, "Mat_KF21_Ckp_LedAmber",     new Color(0.96f, 0.58f, 0.08f, 1f), null, null, 0.10f, 0.55f, emission: new Color(1.15f, 0.56f, 0.06f)),
            ["Mat_KF21_Ckp_LedRed"]       = CreateLitMat(urpLit, "Mat_KF21_Ckp_LedRed",       new Color(0.90f, 0.10f, 0.08f, 1f), null, null, 0.10f, 0.55f, emission: new Color(1.25f, 0.10f, 0.06f)),
            ["Mat_KF21_Ckp_RedGuard"]     = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_KF21_Ckp_RedGuard",     new Color(0.78f, 0.11f, 0.09f, 1f), null, null, 0.16f, 0.46f)),
            ["Mat_KF21_Ckp_Yellow"]       = CockpitNoSkyRefl(CreateLitMat(urpLit, "Mat_KF21_Ckp_Yellow",       new Color(0.92f, 0.74f, 0.08f, 1f), null, null, 0.12f, 0.46f)),
            ["Mat_KF21_Ckp_HudLens"]      = CreateLitMat(urpLit, "Mat_KF21_Ckp_HudLens",      new Color(0.06f, 0.08f, 0.04f, 1f), null, null, 0.35f, 0.94f, emission: new Color(0.75f, 0.48f, 0.10f)),
            // Anti-glare matte-anodized backlit instrument panels (ZERO sky-cubemap milky washout!)
            ["Mat_KF21_Ckp_LeftAux"]      = AntiGlarePanel(CreateLitMat(urpLit, "Mat_KF21_Ckp_LeftAux",      new Color(0.72f, 0.75f, 0.78f, 1f), LoadTex("KF21_Cockpit_LeftAux_Albedo.png", crispUi: true), null, 0.04f, 0.14f, doubleSided: true, emission: new Color(0.85f, 0.90f, 0.95f), emissionMap: LoadTex("KF21_Cockpit_LeftAux_Emission.png", crispUi: true))),
            ["Mat_KF21_Ckp_LeftGear"]     = AntiGlarePanel(CreateLitMat(urpLit, "Mat_KF21_Ckp_LeftGear",     new Color(0.72f, 0.75f, 0.78f, 1f), LoadTex("KF21_Cockpit_LeftGear_Albedo.png", crispUi: true), null, 0.04f, 0.14f, doubleSided: true, emission: new Color(0.85f, 0.90f, 0.95f), emissionMap: LoadTex("KF21_Cockpit_LeftGear_Emission.png", crispUi: true))),
            ["Mat_KF21_Ckp_ISFD"]         = AntiGlarePanel(CreateLitMat(urpLit, "Mat_KF21_Ckp_ISFD",         Color.white, LoadTex("KF21_Cockpit_ISFD_Albedo.png", crispUi: true), null, 0.04f, 0.18f, doubleSided: true, emission: new Color(1.1f, 1.1f, 1.1f), emissionMap: LoadTex("KF21_Cockpit_ISFD_Emission.png", crispUi: true))),
            ["Mat_KF21_Ckp_Pedestal"]     = AntiGlarePanel(CreateLitMat(urpLit, "Mat_KF21_Ckp_Pedestal",     new Color(0.72f, 0.75f, 0.78f, 1f), LoadTex("KF21_Cockpit_Pedestal_Albedo.png", crispUi: true), null, 0.04f, 0.14f, doubleSided: true, emission: new Color(0.85f, 0.90f, 0.95f), emissionMap: LoadTex("KF21_Cockpit_Pedestal_Emission.png", crispUi: true))),
            ["Mat_KF21_Ckp_ConsoleL"]     = AntiGlarePanel(CreateLitMat(urpLit, "Mat_KF21_Ckp_ConsoleL",     new Color(0.72f, 0.75f, 0.78f, 1f), LoadTex("KF21_Cockpit_ConsoleL_Albedo.png", crispUi: true), null, 0.04f, 0.14f, doubleSided: true, emission: new Color(0.85f, 0.90f, 0.95f), emissionMap: LoadTex("KF21_Cockpit_ConsoleL_Emission.png", crispUi: true))),
            ["Mat_KF21_Ckp_ConsoleR"]     = AntiGlarePanel(CreateLitMat(urpLit, "Mat_KF21_Ckp_ConsoleR",     new Color(0.72f, 0.75f, 0.78f, 1f), LoadTex("KF21_Cockpit_ConsoleR_Albedo.png", crispUi: true), null, 0.04f, 0.14f, doubleSided: true, emission: new Color(0.85f, 0.90f, 0.95f), emissionMap: LoadTex("KF21_Cockpit_ConsoleR_Emission.png", crispUi: true))),
            ["Mat_KF21_Ckp_RBF"]          = CreateLitMat(urpLit, "Mat_KF21_Ckp_RBF",          Color.white, LoadTex("KF21_Cockpit_RBF_Albedo.png", crispUi: true), null, 0.04f, 0.22f, doubleSided: true),

            // 3D Internal Aerospace Structure Materials (1K lightening-hole bulkhead/rib PBR!)
            ["Mat_KF21_InnerPrimer"]      = WithMetMap(CreateLitMat(urpLit, "Mat_KF21_InnerPrimer",      Color.white, intRibAlb, intRibNorm, 1.0f, 0.72f, doubleSided: true), intRibMet),
            ["Mat_KF21_InnerTitanium"]    = CreateLitMat(urpLit, "Mat_KF21_InnerTitanium",    new Color(0.56f, 0.58f, 0.62f, 1f), null, null, 0.86f, 0.66f, doubleSided: true),
            ["Mat_KF21_InnerRadarAESA"]   = CreateLitMat(urpLit, "Mat_KF21_InnerRadarAESA",   new Color(0.76f, 0.56f, 0.22f, 1f), null, null, 0.78f, 0.70f),
            ["Mat_KF21_InnerAvionics"]    = CreateLitMat(urpLit, "Mat_KF21_InnerAvionics",    new Color(0.14f, 0.16f, 0.20f, 1f), null, null, 0.42f, 0.52f),
            ["Mat_KF21_InnerDark"]        = CreateLitMat(urpLit, "Mat_KF21_InnerDark",        new Color(0.10f, 0.11f, 0.14f, 1f), null, null, 0.38f, 0.48f),
            ["Mat_KF21_InnerPipeRed"]     = CreateLitMat(urpLit, "Mat_KF21_InnerPipeRed",     new Color(0.76f, 0.15f, 0.11f, 1f), null, null, 0.65f, 0.64f),
            ["Mat_KF21_PipeRed"]          = CreateLitMat(urpLit, "Mat_KF21_PipeRed",          new Color(0.76f, 0.15f, 0.11f, 1f), null, null, 0.65f, 0.64f),
            ["Mat_KF21_InnerPipeYellow"]  = CreateLitMat(urpLit, "Mat_KF21_InnerPipeYellow",  new Color(0.86f, 0.68f, 0.16f, 1f), null, null, 0.62f, 0.64f),
            ["Mat_KF21_PipeYellow"]       = CreateLitMat(urpLit, "Mat_KF21_PipeYellow",       new Color(0.86f, 0.68f, 0.16f, 1f), null, null, 0.62f, 0.64f),
            ["Mat_KF21_InnerFuelCell"]    = CreateLitMat(urpLit, "Mat_KF21_InnerFuelCell",    new Color(0.19f, 0.22f, 0.17f, 1f), null, null, 0.20f, 0.36f),
        };

        AssetDatabase.SaveAssets();
        return dict;
    }

    private static string CreateLiveryAsset(string assetName, Texture2D tex, float glossiness)
    {
        if (tex == null) throw new Exception("Missing livery texture for " + assetName);
        string liveryPath = ModRoot + "/Definitions/" + assetName + ".asset";
        var liv = ScriptableObject.CreateInstance("LiveryData");
        if (liv == null) throw new Exception("Failed to instantiate LiveryData for " + assetName);
        liv.name = assetName;
        var so = new SerializedObject(liv);
        var pTex = so.FindProperty("Texture");
        if (pTex != null) pTex.objectReferenceValue = tex;
        var pGloss = so.FindProperty("Glossiness");
        if (pGloss != null) pGloss.floatValue = glossiness;
        so.ApplyModifiedPropertiesWithoutUndo();
        SaveOrReplaceAsset(liv, liveryPath);
        string guid = AssetDatabase.AssetPathToGUID(liveryPath);
        Debug.Log("[KF21Build] Created LiveryData " + assetName + " (" + tex.width + "x" + tex.height + ") GUID=" + guid);
        return guid;
    }

    private static ScriptableObject BuildDropTank1400LMount(Dictionary<string, Material> mats)
    {
        var tankFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModRoot + "/Models/KF21_DropTank_1400L.fbx");
        var baseJamPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Blueprinter/_donotship/GameObject/JammingPod1_PLACEHOLDER.prefab");
        var baseJamInfo = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
            "Assets/Blueprinter/_donotship/MonoBehaviour/JammingPod1_PLACEHOLDER.asset");
        var baseMountTemplate = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
            "Assets/Blueprinter/_donotship/MonoBehaviour/gun_20mm_internal_PLACEHOLDER.asset");

        if (tankFbx == null || baseJamPrefab == null || baseJamInfo == null || baseMountTemplate == null)
            throw new Exception("Missing KF21_DropTank_1400L.fbx or placeholder assets!");

        var tankInfo = Object.Instantiate(baseJamInfo);
        tankInfo.name = "KF21_DropTank_1400L_WeaponInfo";
        {
            var so = new SerializedObject(tankInfo);
            SetStr(so, "weaponName", "1400L Drop Tank");
            SetStr(so, "shortName", "1400L TANK");
            SetStr(so, "description", "Supersonic 1400L external wing-root fuel tank (+1,100 kg JP-8 fuel per tank, +2,200 kg pair). Burns external fuel first; select and press Fire in flight to jettison both tanks for air combat.");
            SetBool(so, "useWeaponDoors", false);
            SetBool(so, "energy", false);
            SetBool(so, "jammer", false);
            SetFloat(so, "costPerRound", 0f);
            var req = so.FindProperty("targetRequirements");
            if (req != null)
            {
                var pLos = req.FindPropertyRelative("lineOfSight");
                if (pLos != null) pLos.boolValue = false;
                SetRelFloat(req, "maxRange", 0f);
                SetRelFloat(req, "minRadar", 0f);
                SetRelFloat(req, "minAlignment", 360f);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        SaveOrReplaceAsset(tankInfo, ModRoot + "/Definitions/KF21_DropTank_1400L_WeaponInfo.asset");

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(baseJamPrefab);
        inst.name = "KF21_DropTank_1400L";
        PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        // Destroy vanilla JammingPod LODGroups, MeshRenderers & MeshFilters permanently so camera/LOD swaps never resurrect them!
        foreach (var lod in inst.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(lod);
        foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true)) Object.DestroyImmediate(mr);
        foreach (var mf in inst.GetComponentsInChildren<MeshFilter>(true)) Object.DestroyImmediate(mf);
        foreach (var col in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);

        var mountWrap = new GameObject("DropTank_VisualMount");
        mountWrap.layer = 14;
        mountWrap.transform.SetParent(inst.transform, false);

        var vis = (GameObject)PrefabUtility.InstantiatePrefab(tankFbx);
        vis.name = "TankMesh";
        Quaternion impRot = vis.transform.localRotation;
        Vector3 impScale = vis.transform.localScale;
        vis.transform.SetParent(mountWrap.transform, false);
        vis.transform.localPosition = Vector3.zero;
        vis.transform.localRotation = impRot;
        vis.transform.localScale = impScale;
        PrefabUtility.UnpackPrefabInstance(vis, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        foreach (var tr in vis.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = 14;
        bool fixedRot = false;
        foreach (var mr in vis.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (mats.TryGetValue("Mat_KF21_DropTank", out var tm))
                mr.sharedMaterials = new[] { tm };
            mr.enabled = true;
            mr.shadowCastingMode = ShadowCastingMode.On;
            if (!fixedRot)
            {
                if (mr.bounds.size.y > mr.bounds.size.z)
                    mountWrap.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                fixedRot = true;
                Debug.Log("[KF21Build] 1400L DropTank bounds size=" + mr.bounds.size + " min=" + mr.bounds.min + " max=" + mr.bounds.max);
            }
        }

        foreach (var jp in FindCompsByTypeName(inst, "JammingPod"))
        {
            var so = new SerializedObject(jp);
            var pInfo = so.FindProperty("info");
            if (pInfo != null) pInfo.objectReferenceValue = tankInfo;
            SetFloat(so, "power", 0f);
            SetFloat(so, "effectiveness", 0f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);

        string prefabPath = ModRoot + "/Prefabs/KF21_DropTank_1400L.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
            AssetDatabase.DeleteAsset(prefabPath);
        bool saved;
        var savedPrefab = PrefabUtility.SaveAsPrefabAsset(inst, prefabPath, out saved);
        Object.DestroyImmediate(inst);
        if (!saved || savedPrefab == null) throw new Exception("Failed to save " + prefabPath);

        {
            var so = new SerializedObject(tankInfo);
            var wp = so.FindProperty("weaponPrefab");
            if (wp != null) wp.objectReferenceValue = savedPrefab;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(tankInfo);
        }

        var mount = Object.Instantiate(baseMountTemplate);
        mount.name = "KF21_DropTank_1400L_Mount";
        {
            var so = new SerializedObject(mount);
            var pp = so.FindProperty("prefab");
            if (pp != null) pp.objectReferenceValue = savedPrefab;
            var pi = so.FindProperty("info");
            if (pi != null) pi.objectReferenceValue = tankInfo;
            SetStr(so, "jsonKey", "kf21_droptank_1400l");
            SetStr(so, "mountName", "1400L Drop Tank");
            SetInt(so, "ammo", 1);
            SetBool(so, "countermeasure", false);
            SetBool(so, "sortWeapons", true);
            SetBool(so, "GearSafety", false);
            SetBool(so, "GroundSafety", false);
            SetFloat(so, "emptyCost", 0.5f);
            SetFloat(so, "emptyMass", 110f);
            SetFloat(so, "mass", 1210f);
            SetFloat(so, "drag", 0.018f);
            SetFloat(so, "emptyDrag", 0.004f);
            SetFloat(so, "RCS", 0.05f);
            SetFloat(so, "emptyRCS", 0.01f);
            SetBool(so, "disabled", false);
            SetBool(so, "dontAutomaticallyAddToEncyclopedia", false);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        SaveOrReplaceAsset(mount, ModRoot + "/Definitions/KF21_DropTank_1400L_Mount.asset");
        Debug.Log("[KF21Build] Created 1400L Drop Tank WeaponMount.");
        return mount;
    }

    private static void ConfigureParameters(ScriptableObject parameters, (string displayName, string guid)[] livs, ScriptableObject dropTankMount)
    {
        var so = new SerializedObject(parameters);
        SetStr(so, "aircraftName", "KF-21 Boramae");
        var rank = so.FindProperty("rankRequired");
        if (rank != null) rank.intValue = 3;
        SetFloat(so, "aircraftGLimit", 9.2f);
        SetFloat(so, "maxSpeed", 660f);
        SetFloat(so, "takeoffSpeed", 68f);
        SetFloat(so, "takeoffDistance", 750f);
        SetFloat(so, "cornerSpeed", 190f);

        // Wire custom KF-21 Takeoff Music (Aoharu Band Arrange -> native AircraftParameters.takeoffMusic!)
        string musicPath = ModRoot + "/Audio/KF21_TakeoffMusic_Aoharu.ogg";
        var ai = AssetImporter.GetAtPath(musicPath) as AudioImporter;
        if (ai != null)
        {
            var ss = ai.defaultSampleSettings;
            ss.loadType = AudioClipLoadType.CompressedInMemory;
            ss.compressionFormat = AudioCompressionFormat.Vorbis;
            ss.quality = 0.78f;
            ai.defaultSampleSettings = ss;
            ai.SaveAndReimport();
        }
        var takeoffClip = AssetDatabase.LoadAssetAtPath<AudioClip>(musicPath);
        if (takeoffClip != null)
        {
            var tm = so.FindProperty("takeoffMusic");
            if (tm != null) tm.objectReferenceValue = takeoffClip;
            Debug.Log($"[KF21Build] Wired native takeoffMusic: {takeoffClip.name} ({takeoffClip.length:F1}s)!");
        }

        // Register ALL 6 high-quality 4K liveries (slots 0/1 = BDF/PALA defaults; slots 2..7 = faction=null so BOTH factions & Editor can select all 6!)
        var liveries = so.FindProperty("liveries");
        if (liveries != null && liveries.isArray && liveries.arraySize >= 2)
        {
            Object bdfFaction = liveries.GetArrayElementAtIndex(0).FindPropertyRelative("faction")?.objectReferenceValue;
            Object palaFaction = liveries.GetArrayElementAtIndex(liveries.arraySize - 1).FindPropertyRelative("faction")?.objectReferenceValue;

            liveries.arraySize = 8;
            SetLiverySlot(liveries.GetArrayElementAtIndex(0), livs[0].displayName, bdfFaction,  livs[0].guid);
            SetLiverySlot(liveries.GetArrayElementAtIndex(1), livs[1].displayName, palaFaction, livs[1].guid);
            for (int i = 0; i < livs.Length; i++)
                SetLiverySlot(liveries.GetArrayElementAtIndex(2 + i), livs[i].displayName, null, livs[i].guid);
        }

        // Update preset loadouts to cleanly match our 6-set HardpointSet layout (0=Cannon, 1=Bellyx4, 2=WingRoot, 3=MidInner, 4=MidOuter, 5=Wingtip)!
        var gunMount   = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/gun_20mm_internal_PLACEHOLDER.asset");
        var aam2Int    = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM2_single_internal_PLACEHOLDER.asset");
        var aam2Single = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM2_single_PLACEHOLDER.asset");
        var aam3Single = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM3_single_PLACEHOLDER.asset");
        var loadoutsProp = so.FindProperty("loadouts");
        if (loadoutsProp != null && loadoutsProp.isArray && loadoutsProp.arraySize > 0)
        {
            // Keep first 2 loadouts clean & valid for our 6 HardpointSets (eliminates PatchRunner warnings!)
            loadoutsProp.arraySize = 2;
            SetLoadoutWeapons(loadoutsProp.GetArrayElementAtIndex(0),
                new Object[] { gunMount, aam2Int, dropTankMount, aam2Single, aam3Single, aam3Single });
            SetLoadoutWeapons(loadoutsProp.GetArrayElementAtIndex(1),
                new Object[] { gunMount, aam2Int, aam2Single, aam2Single, aam3Single, aam3Single });
        }

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetLoadoutWeapons(SerializedProperty loadoutElem, Object[] mounts)
    {
        if (loadoutElem == null) return;
        var w = loadoutElem.FindPropertyRelative("weapons");
        if (w == null || !w.isArray) return;
        w.arraySize = mounts.Length;
        for (int i = 0; i < mounts.Length; i++)
            w.GetArrayElementAtIndex(i).objectReferenceValue = mounts[i];
    }

    private static void SetLiverySlot(SerializedProperty elem, string displayName, Object faction, string guid)
    {
        var pn = elem.FindPropertyRelative("name");
        if (pn != null) pn.stringValue = displayName;
        var pf = elem.FindPropertyRelative("faction");
        if (pf != null) pf.objectReferenceValue = faction;
        var ar = elem.FindPropertyRelative("assetReference");
        if (ar != null)
        {
            var g = ar.FindPropertyRelative("m_AssetGUID");
            if (g != null) g.stringValue = guid;
            var sn = ar.FindPropertyRelative("m_SubObjectName");
            if (sn != null) sn.stringValue = "";
            var st = ar.FindPropertyRelative("m_SubObjectType");
            if (st != null) st.stringValue = "";
        }
    }

    private static void ConfigureDefinition(ScriptableObject def, ScriptableObject parameters)
    {
        var so = new SerializedObject(def);
        SetStr(so, "jsonKey", AircraftKey);
        SetStr(so, "unitName", "KF-21 Boramae");
        SetStr(so, "code", "KF-21");
        SetStr(so, "bogeyName", "KF-21");
        SetStr(so, "WorkshopTag", string.Empty);
        SetStr(so, "description", "KAI KF-21 Boramae (Block 1) twin-engine 4.5+ generation low-observable multirole fighter (RCS 0.10). Twin GE F414-GE-400K turbofans, M61A2 20mm Vulcan (6,000 RPM / 480 rds), 70-deg 90 km Hanwha AESA radar, 4x conformal belly AAM stations, 8x wing stations (incl. 1400L drop tanks), panoramic 20x8 LAD cockpit & 6 layered 4K DCS PBR liveries.");
        SetFloat(so, "length", 16.9f);
        SetFloat(so, "width", 11.2f);
        SetFloat(so, "height", 4.7f);
        SetFloat(so, "value", 88f);
        SetFloat(so, "mass", 11800f);
        SetFloat(so, "radarSize", 0.10f);
        SetVec3(so, "spawnOffset", new Vector3(0.0f, 2.30f, -1.40f));
        SetVec3(so, "restRotation", new Vector3(-0.6f, 0.0f, 0.0f));
        SetBool(so, "disabled", false);
        SetBool(so, "dontAutomaticallyAddToEncyclopedia", false);

        var pParam = so.FindProperty("aircraftParameters");
        if (pParam != null) pParam.objectReferenceValue = parameters;

        string iconPath = ModRoot + "/Icons/KF21_MapIcon.png";
        var iconTi = AssetImporter.GetAtPath(iconPath) as TextureImporter;
        if (iconTi != null)
        {
            iconTi.textureType = TextureImporterType.Sprite;
            iconTi.spriteImportMode = SpriteImportMode.Single;
            iconTi.alphaIsTransparency = true;
            iconTi.SaveAndReimport();
            var iconSprite = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
            var pMapIcon = so.FindProperty("mapIcon");
            if (pMapIcon != null && iconSprite != null) pMapIcon.objectReferenceValue = iconSprite;
        }

        var pInfo = so.FindProperty("aircraftInfo");
        if (pInfo != null)
        {
            SetRelFloat(pInfo, "emptyWeight", 11850f);
            SetRelFloat(pInfo, "maxWeight", 25600f);
            SetRelFloat(pInfo, "maxSpeed", 2375f);
            SetRelFloat(pInfo, "stallSpeed", 215f);
            SetRelFloat(pInfo, "maneuverability", 9.5f);
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static GameObject BuildAircraftPrefab(GameObject basePrefab, ScriptableObject kfDef, Dictionary<string, Material> mats, ScriptableObject dropTankMount)
    {
        var root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
        root.name = AircraftKey;
        PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        // 1. Hide vanilla KR-67 visual MeshRenderers (KEEP pilot, EjectionSeat, afterburner, chocks, ladder, native pylons!)
        foreach (var lod in root.GetComponentsInChildren<LODGroup>(true))
            lod.enabled = false;

        foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            string n = mr.gameObject.name.ToLowerInvariant();
            if (n.Contains("afterburner") || n.Contains("ejectionseat") || n.Contains("chocks") || n.Contains("ladder"))
                continue;
            // Hide ALL borrowed KR-67 donor pylons too — replaced by custom conformal KF-21 stealth pylons!
            mr.enabled = false;
        }

        // Disable floating KR-67 formation slime lights, and position tailHook_attachment cleanly
        // inside KF-21's aft ventral centerline keel as an OPTIONAL selectable HardpointSet[6] ("Tail Hook")!
        // NOTE: TailHook_Multirole1_PLACEHOLDER.prefab already has a built-in +9.77 deg stowed pitch
        // (hinge 180 + stowedAngle 189.77 = +9.77 deg), so parent rotation MUST be 0 deg (identity) —
        // adding extra +9 deg previously stabbed hookEnd into fuselage_R and caused nonstop hangar sparks!
        Transform tailHookAttach = null;
        foreach (var tr in root.GetComponentsInChildren<Transform>(true))
        {
            if (tr.name.IndexOf("slimelight", StringComparison.OrdinalIgnoreCase) >= 0)
                tr.gameObject.SetActive(false);
            else if (tr.name.Equals("tailHook_attachment", StringComparison.OrdinalIgnoreCase))
            {
                tr.gameObject.SetActive(true);
                tailHookAttach = tr;
            }
        }
        if (tailHookAttach != null)
        {
            // Destroy any pre-existing built-in tailhook children so Tail Hook is 100% optional via Set 6 loadout!
            for (int c = tailHookAttach.childCount - 1; c >= 0; c--)
                Object.DestroyImmediate(tailHookAttach.GetChild(c).gameObject);
            // Shift forward to Z = -2.50 (Y = -0.76) so the stowed hook tip sits cleanly between the twin
            // engine bays well ahead of the exhaust nozzle collars, with 0 deg parent pitch (zero sparks!).
            tailHookAttach.position = root.transform.TransformPoint(new Vector3(0.0f, -0.76f, -2.50f));
            tailHookAttach.rotation = root.transform.rotation;
            tailHookAttach.localScale = Vector3.one;
            Debug.Log("[KF21Build] Positioned optional Tail Hook hardpoint at (0.00, -0.78, -3.10, 0deg) -> stowed tip outside fuselage & 56cm ahead of nozzles!");
        }

        // 2. Mount KF21_Boramae.fbx under KF21_Mount -> KF21_Visual (PURE VISUAL HIERARCHY, ZERO COLLIDERS!)
        var fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModRoot + "/Models/KF21_Boramae.fbx");
        if (fbxAsset == null) throw new Exception("Failed to load KF21_Boramae.fbx!");

        var kfMount = new GameObject("KF21_Mount");
        kfMount.transform.SetParent(root.transform, false);
        kfMount.transform.localPosition = ModelOffset;
        kfMount.transform.localRotation = Quaternion.identity;
        kfMount.transform.localScale = Vector3.one;

        var kfVisual = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
        kfVisual.name = "KF21_Visual";
        Quaternion importedRot = kfVisual.transform.localRotation;
        Vector3 importedScale = kfVisual.transform.localScale;
        kfVisual.transform.SetParent(kfMount.transform, false);
        kfVisual.transform.localPosition = Vector3.zero;
        kfVisual.transform.localRotation = importedRot;
        kfVisual.transform.localScale = importedScale;
        PrefabUtility.UnpackPrefabInstance(kfVisual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        MeshRenderer fuseMr = null;
        foreach (var mr in kfVisual.GetComponentsInChildren<MeshRenderer>(true))
            if (mr.gameObject.name == "KF21_CenterSpine" || mr.gameObject.name == "KF21_BellyKeel" || mr.gameObject.name == "KF21_Fuselage")
            { fuseMr = mr; break; }
        if (fuseMr != null)
        {
            var b = fuseMr.bounds;
            if (b.size.y > b.size.z)
                kfMount.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        }

        foreach (var col in kfVisual.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(col);
        foreach (var tr in kfVisual.GetComponentsInChildren<Transform>(true))
            tr.gameObject.layer = 14;

        foreach (var mr in kfVisual.GetComponentsInChildren<MeshRenderer>(true))
        {
            var shared = mr.sharedMaterials;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] == null) continue;
                string key = shared[i].name.Replace(" (Instance)", "");
                // Permanently strip Blender duplicate material suffixes (.001, .002, ...) so NO cockpit/mechanical part
                // can EVER accidentally miss lookup and fall back to the 4K exterior aircraft camouflage livery!
                int dotIdx = key.LastIndexOf('.');
                if (dotIdx > 0 && dotIdx == key.Length - 4
                    && char.IsDigit(key[dotIdx + 1]) && char.IsDigit(key[dotIdx + 2]) && char.IsDigit(key[dotIdx + 3]))
                    key = key.Substring(0, dotIdx);
                if (mats.TryGetValue(key, out var mat))
                    shared[i] = mat;
                else
                {
                    Debug.LogWarning($"[KF21Build] Unmapped material '{shared[i].name}' on {mr.gameObject.name} -> fallback MatteBlack/Exterior");
                    bool isCkp = mr.gameObject.name.IndexOf("cockpit", StringComparison.OrdinalIgnoreCase) >= 0
                              || mr.gameObject.name.IndexOf("stick", StringComparison.OrdinalIgnoreCase) >= 0
                              || mr.gameObject.name.IndexOf("throttle", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isCkp && mats.TryGetValue("Mat_KF21_Ckp_MatteBlack", out var fbCkp)) shared[i] = fbCkp;
                    else if (mats.TryGetValue("Mat_KF21_Exterior", out var fb)) shared[i] = fb;
                }
            }
            mr.sharedMaterials = shared;
            if (mr.gameObject.name.StartsWith("KF21_Inner_") || mr.gameObject.name.StartsWith("KF21_BreakCap_"))
            {
                mr.enabled = false;
                mr.shadowCastingMode = mr.gameObject.name.StartsWith("KF21_Inner_") ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            else
            {
                mr.enabled = true;
                mr.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        // Bundle ALL 6 livery-matched 2K battle-damaged PBR materials + charred BreakCap material into the .nobp!
        var dmgHolderMats = new List<Material>();
        foreach (var k in new[] {
            "Mat_KF21_Exterior_Damaged_01_BDF_Ghost",
            "Mat_KF21_Exterior_Damaged_02_PALA_Splinter",
            "Mat_KF21_Exterior_Damaged_03_ROKAF_Block1",
            "Mat_KF21_Exterior_Damaged_04_Obsidian_Stealth",
            "Mat_KF21_Exterior_Damaged_05_Arctic_Aggressor",
            "Mat_KF21_Exterior_Damaged_06_Desert_Viper",
            "Mat_KF21_DamageBreak"
        })
        {
            if (mats.TryGetValue(k, out var dm) && dm != null) dmgHolderMats.Add(dm);
        }
        if (dmgHolderMats.Count > 0)
        {
            var holderGo = new GameObject("KF21_DamageMatHolder");
            holderGo.layer = 14;
            holderGo.transform.SetParent(kfVisual.transform, false);
            var hmr = holderGo.AddComponent<MeshRenderer>();
            hmr.sharedMaterials = dmgHolderMats.ToArray();
            hmr.enabled = false;
            hmr.shadowCastingMode = ShadowCastingMode.Off;
            Debug.Log($"[KF21Build] Embedded KF21_DamageMatHolder with {dmgHolderMats.Count} livery-matched DCS battle-damage PBR materials!");
        }

        Transform FindKF(string name)
        {
            foreach (var t in kfVisual.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            Debug.LogWarning("[KF21Build] KF-21 transform not found: " + name);
            return null;
        }

        Transform FindRoot(string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        Transform WrapPivot(Transform hinge)
        {
            if (hinge == null) return null;
            var pivotGo = new GameObject(hinge.name + "_Pivot");
            var pivotT = pivotGo.transform;
            pivotGo.layer = hinge.gameObject.layer;
            pivotT.SetParent(hinge.parent, false);
            pivotT.localPosition = hinge.localPosition;
            pivotT.localRotation = hinge.localRotation;
            pivotT.localScale = hinge.localScale;
            hinge.SetParent(pivotT, false);
            hinge.localPosition = Vector3.zero;
            hinge.localRotation = Quaternion.identity;
            hinge.localScale = Vector3.one;
            return hinge;
        }

        foreach (var sn in new[] { "Cockpit_HUD_Glass", "Cockpit_LAD_FullScreen" })
        {
            var st = FindKF(sn);
            if (st != null) st.gameObject.layer = 3;
        }

        // Wrap ALL animated hinges + Twin F414 Nozzle pivots + HOTAS + Rudder Pedals!
        foreach (var hn in new[] {
            "KF21_CanopyHinge",
            "KF21_Aileron_L", "KF21_Aileron_R", "KF21_Flap_L", "KF21_Flap_R",
            "KF21_Elevator_L", "KF21_Elevator_R", "KF21_Rudder_L", "KF21_Rudder_R",
            "KF21_Gear_F", "KF21_Gear_F_Steer", "KF21_Wheel_F",
            "KF21_Gear_L", "KF21_Wheel_L", "KF21_Gear_R", "KF21_Wheel_R",
            "KF21_GearStrut_L", "KF21_GearStrut_R",
            "KF21_GearDoor_FL", "KF21_GearDoor_RL1", "KF21_GearDoor_RL2", "KF21_GearDoor_RML",
            "KF21_GearDoor_RR1", "KF21_GearDoor_RR2", "KF21_GearDoor_RMR",
            "KF21_NozzleIris_L", "KF21_NozzleIris_R",
            "KF21_IntakeFan_L", "KF21_IntakeFan_R",
            "KF21_GunBarrel",
            "KF21_Cockpit_Stick", "KF21_Cockpit_Throttle", "KF21_Cockpit_GearLever",
            "KF21_Cockpit_Pedal_L", "KF21_Cockpit_Pedal_R"
        })
        {
            WrapPivot(FindKF(hn));
        }

        // =========================================================================
        // 2b. TRUE VANILLA NUCLEAR OPTION 34-PART ULTRA-GRANULAR ARCHITECTURE:
        //     Map ALL 34 solid KF-21 breakable modules (with bidirectional internal
        //     bulkheads, ribs & spars built inside!) 1:1 onto ALL 34 native KR-67
        //     UnitParts and register every exterior MeshRenderer in UnitPart.damageMaterial!
        // =========================================================================
        var nativePartMounts = new (string kfObj, string unitPart)[]
        {
            ("KF21_Nose",               "nose"),
            ("KF21_CockpitPod",         "cockpit"),
            ("KF21_Chassis_Cockpit",    "cockpit"),
            ("KF21_Cockpit_Trim",       "cockpit"),
            ("KF21_CanopyHinge_Pivot",  "cockpit"),
            ("KF21_GearDoor_FL_Pivot",  "cockpit"),
            ("KF21_CenterSpine",        "fuselage_F"),
            ("KF21_Chassis_Fwd",        "fuselage_F"),
            ("KF21_Trim_Spine",         "fuselage_F"),
            ("KF21_LERX_L",             "wingRoot_L"),
            ("KF21_Trim_LERX_L",        "wingRoot_L"),
            ("KF21_LERX_R",             "wingRoot_R"),
            ("KF21_Trim_LERX_R",        "wingRoot_R"),
            ("KF21_Intake_L",           "intake_L"),
            ("KF21_IntakeDuct_L",       "intake_L"),
            ("KF21_Chassis_IntL",       "intake_L"),
            ("KF21_GunBarrel_Pivot",    "intake_L"),
            ("KF21_Intake_R",           "intake_R"),
            ("KF21_IntakeDuct_R",       "intake_R"),
            ("KF21_Chassis_IntR",       "intake_R"),
            ("KF21_GearBay_L",          "gearbay_L"),
            ("KF21_Chassis_GearL",      "gearbay_L"),
            ("KF21_Trim_GearL",         "gearbay_L"),
            ("KF21_GearDoor_RL1_Pivot", "gearbay_L"),
            ("KF21_GearDoor_RL2_Pivot", "gearbay_L"),
            ("KF21_GearDoor_RML_Pivot", "gearbay_L"),
            ("KF21_GearBay_R",          "gearbay_R"),
            ("KF21_Chassis_GearR",      "gearbay_R"),
            ("KF21_Trim_GearR",         "gearbay_R"),
            ("KF21_GearDoor_RR1_Pivot", "gearbay_R"),
            ("KF21_GearDoor_RR2_Pivot", "gearbay_R"),
            ("KF21_GearDoor_RMR_Pivot", "gearbay_R"),
            ("KF21_WingIn_L",           "wing1_L"),
            ("KF21_WingIn_R",           "wing1_R"),
            ("KF21_WingLE_In_L",        "wing1_FL"),
            ("KF21_WingLE_In_R",        "wing1_FR"),
            ("KF21_WingOut_L",          "wing2_L"),
            ("KF21_WingOut_R",          "wing2_R"),
            ("KF21_WingLE_Out_L",       "wing2_FL"),
            ("KF21_WingLE_Out_R",       "wing2_FR"),
            ("KF21_WingTip_L",          "wingtip_L"),
            ("KF21_WingTip_R",          "wingtip_R"),
            ("KF21_Flap_L_Pivot",       "flap_L"),
            ("KF21_Flap_R_Pivot",       "flap_R"),
            ("KF21_Aileron_L_Pivot",    "aileron_L"),
            ("KF21_Aileron_R_Pivot",    "aileron_R"),
            ("KF21_EngineBay_L",        "engine_L"),
            ("KF21_Chassis_EngL",       "engine_L"),
            ("KF21_Trim_EngL",          "engine_L"),
            ("KF21_EngineBay_R",        "engine_R"),
            ("KF21_Chassis_EngR",       "engine_R"),
            ("KF21_Trim_EngR",          "engine_R"),
            ("KF21_AftSpine",           "fuselage_R"),
            ("KF21_Chassis_AftC",       "fuselage_R"),
            ("KF21_Tail_Center",        "tail"),
            ("KF21_Chassis_TailC",      "tail"),
            ("KF21_Trim_TailC",         "tail"),
            ("KF21_VStab_L",            "tail_L"),
            ("KF21_Rudder_L_Pivot",     "tail_L"),
            ("KF21_VStab_R",            "tail_R"),
            ("KF21_Rudder_R_Pivot",     "tail_R"),
            ("KF21_Elevator_L_Pivot",   "elevator_L"),
            ("KF21_Elevator_R_Pivot",   "elevator_R"),
            ("KF21_Nozzle_L",           "nozzle_L"),
            ("KF21_NozzleIris_L_Pivot", "nozzle_L"),
            ("KF21_Nozzle_R",           "nozzle_R"),
            ("KF21_NozzleIris_R_Pivot", "nozzle_R"),
        };

        int mountedToNative = 0;
        var unitPartKfRends = new Dictionary<Transform, List<(Renderer r, int slot)>>();

        void CollectExtSlots(Transform t, Transform upT)
        {
            if (t == null || upT == null) return;
            if (!unitPartKfRends.TryGetValue(upT, out var list))
            {
                list = new List<(Renderer, int)>();
                unitPartKfRends[upT] = list;
            }
            foreach (var mr in t.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || mr.gameObject.name == "KF21_DamageMatHolder") continue;
                var sm = mr.sharedMaterials;
                for (int si = 0; si < sm.Length; si++)
                {
                    if (sm[si] != null && sm[si].name.StartsWith("Mat_KF21_Exterior", StringComparison.OrdinalIgnoreCase) && !sm[si].name.Contains("Damaged"))
                    {
                        list.Add((mr, si));
                        break;
                    }
                }
            }
        }

        foreach (var (kfObjName, upName) in nativePartMounts)
        {
            var kfT = FindKF(kfObjName);
            var upT = FindRoot(upName);
            if (kfT != null && upT != null)
            {
                // Keep intact segments locked under KF21_Visual so PhysX multi-joint flex
                // (e.g. root -> fuselage_F -> cockpit -> nose) NEVER tears open a gap under the nose/wings in flight!
                // KF21DamageModelSync reparents each segment onto its detached UnitPart at the exact instant OnDetach fires!
                CollectExtSlots(kfT, upT);
                mountedToNative++;
            }
            else
            {
                Debug.LogWarning($"[KF21Build] Native UnitPart damage link skipped: {kfObjName} -> {upName} (kf={kfT != null}, up={upT != null})");
            }
        }

        // Also register core belly keel exterior MeshRenderers on ROOT UnitPart (KF21_Boramae) for native skin damage!
        var kfBellyT = FindKF("KF21_BellyKeel");
        if (kfBellyT != null) CollectExtSlots(kfBellyT, root.transform);
        var kfBellyTrim = FindKF("KF21_Trim_Belly");
        if (kfBellyTrim != null) CollectExtSlots(kfBellyTrim, root.transform);

        // Register all KF-21 exterior renderers into each UnitPart.damageMaterial so Nuclear Option's
        // native ApplyDamage(_HitPoints 100->0) & SetLivery(_Livery) drive EVERY segment automatically!
        int wiredDmgParts = 0;
        foreach (var upComp in FindCompsByTypeName(root, "UnitPart"))
        {
            var upSo = new SerializedObject(upComp);
            var dmProp = upSo.FindProperty("damageMaterial");
            if (dmProp == null) continue;
            var rProp = dmProp.FindPropertyRelative("renderers");
            var iProp = dmProp.FindPropertyRelative("indices");
            if (rProp == null || iProp == null) continue;

            if (unitPartKfRends.TryGetValue(upComp.transform, out var list) && list.Count > 0)
            {
                rProp.arraySize = list.Count;
                iProp.arraySize = list.Count;
                for (int ri = 0; ri < list.Count; ri++)
                {
                    rProp.GetArrayElementAtIndex(ri).objectReferenceValue = list[ri].r;
                    iProp.GetArrayElementAtIndex(ri).intValue = list[ri].slot;
                }
                wiredDmgParts++;
            }
            else
            {
                // Clear hidden donor KR-67 meshes so SetLivery/ApplyDamage never wastes work on hidden geometry
                rProp.arraySize = 0;
                iProp.arraySize = 0;
            }
            upSo.ApplyModifiedPropertiesWithoutUndo();
        }
        Debug.Log($"[KF21Build] TRUE VANILLA MOUNT: Parented {mountedToNative} solid bidirectional KF-21 modules directly onto KR-67 UnitParts & wired {wiredDmgParts} native DamageMaterials!");

        Transform cockpitPartT = FindRoot("cockpit");
        Vector3 eyeRootPos = new Vector3(0.0f, 0.72f, 6.37f);
        var hudT = FindKF("Cockpit_HUD_Glass");
        if (hudT != null)
        {
            Vector3 hp = root.transform.InverseTransformPoint(hudT.position);
            eyeRootPos = new Vector3(0.0f, hp.y - 0.02f, hp.z - 0.72f);
        }
        var viewPointGo = new GameObject("KF21_CockpitViewPoint");
        viewPointGo.layer = 14;
        viewPointGo.transform.SetParent(cockpitPartT != null ? cockpitPartT : root.transform, false);
        viewPointGo.transform.position = root.transform.TransformPoint(eyeRootPos);
        viewPointGo.transform.rotation = root.transform.rotation;

        // 3. Wire Aircraft definition & cockpitViewPoint
        foreach (var ac in FindCompsByTypeName(root, "Aircraft"))
        {
            var so = new SerializedObject(ac);
            so.FindProperty("definition").objectReferenceValue = kfDef;
            var vp = so.FindProperty("cockpitViewPoint");
            if (vp != null) vp.objectReferenceValue = viewPointGo.transform;
            var cRends = so.FindProperty("cockpitRenderers");
            if (cRends != null) cRends.arraySize = 0;
            var eRends = so.FindProperty("exteriorRenderers");
            if (eRends != null) eRends.arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 4. Wire Canopy hinge + Native Explosive Canopy Jettison Animation on Ejection!
        var kfCanopy = FindKF("KF21_CanopyHinge");
        var kfMirrors = FindKF("KF21_Canopy_Mirrors");
        if (kfCanopy != null && kfMirrors != null)
            kfMirrors.SetParent(kfCanopy, true); // 3 canopy rearview mirrors fly off WITH the jettisoned canopy!

        BoxCollider canopyEjectCol = null;
        if (kfCanopy != null)
        {
            canopyEjectCol = kfCanopy.gameObject.GetComponent<BoxCollider>();
            if (canopyEjectCol == null) canopyEjectCol = kfCanopy.gameObject.AddComponent<BoxCollider>();
            canopyEjectCol.center = new Vector3(0.0f, 0.20f, 0.95f);
            canopyEjectCol.size   = new Vector3(0.92f, 0.56f, 2.30f);
            canopyEjectCol.enabled = false; // Enabled automatically by Canopy.EjectionSequence() upon ejection!
        }

        foreach (var can in FindCompsByTypeName(root, "Canopy"))
        {
            if (kfCanopy == null) continue;
            float rightDot = Vector3.Dot(root.transform.right, kfCanopy.right);
            float openAngle = rightDot >= 0f ? -32.0f : +32.0f;
            var so = new SerializedObject(can);
            var hinges = so.FindProperty("canopyHinges");
            if (hinges != null && hinges.arraySize > 0)
            {
                var h0 = hinges.GetArrayElementAtIndex(0);
                h0.FindPropertyRelative("transform").objectReferenceValue = kfCanopy;
                h0.FindPropertyRelative("hingeAngle").floatValue = openAngle;
            }
            var ejT = so.FindProperty("ejectionTransform");
            if (ejT != null) ejT.objectReferenceValue = kfCanopy;
            var ejC = so.FindProperty("ejectionCollider");
            if (ejC != null && canopyEjectCol != null) ejC.objectReferenceValue = canopyEjectCol;
            // Upward + aft pitch-back explosive separation rocket impulse (clears pilot rail & tumbles over tails!)
            SetVec3(so, "ejectionForce", new Vector3(0.0f, 22000.0f, -6500.0f));
            SetVec3(so, "forcePosition", new Vector3(0.0f, 0.0f, +0.55f));
            SetFloat(so, "mass", 95.0f);
            SetFloat(so, "fireTime", 0.22f);

            var glass = FindKF("KF21_window_lf");
            var glassR = so.FindProperty("glassRenderers");
            if (glassR != null && glass != null && glass.GetComponent<MeshRenderer>() != null)
            {
                glassR.arraySize = 1;
                glassR.GetArrayElementAtIndex(0).objectReferenceValue = glass.GetComponent<MeshRenderer>();
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("[KF21Build] Wired native Canopy hinge + explosive canopy jettison (KF21_CanopyHinge + Mirrors + Collider)!");
        }

        // 5. Wire Cockpit TacScreen -> Single Seamless Edge-to-Edge 20"x8" LAD (100% custom 1536x614 KAI UI!)
        var ladFull = FindKF("Cockpit_LAD_FullScreen");
        foreach (var ck in FindCompsByTypeName(root, "Cockpit"))
        {
            if (ladFull == null) continue;
            var so = new SerializedObject(ck);
            var tac = so.FindProperty("tacScreenRender");
            if (tac != null) tac.objectReferenceValue = ladFull.GetComponent<MeshRenderer>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 6. Position & scale native Pilot + EjectionSeat so headbox sits >=12cm INSIDE closed canopy glass (ceiling=1.105)!
        //    Also disable broken KR-67 CockpitWarningLights / PylonIndicator components that cause 1.0 NRE/frame!
        foreach (var comp in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (comp == null) continue;
            string cn = comp.GetType().Name;
            if (cn == "CockpitWarningLights" || cn == "PylonIndicator")
                comp.enabled = false;
        }
        foreach (var pil in FindCompsByTypeName(root, "Pilot"))
        {
            pil.transform.localScale = Vector3.one * 0.86f;
            pil.transform.position = root.transform.TransformPoint(new Vector3(0.0f, -0.06f, 6.32f));
            float maxSeatRootY = -999f;
            foreach (var r in pil.GetComponentsInChildren<Renderer>(true))
            {
                if (r is MeshRenderer mr && r.gameObject.name.IndexOf("EjectionSeat", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    mr.enabled = true;
                    mr.shadowCastingMode = ShadowCastingMode.On;
                }
                if (!r.enabled) continue;
                Bounds b = r.bounds;
                Vector3[] corners = new[] {
                    new Vector3(b.min.x, b.max.y, b.min.z), new Vector3(b.max.x, b.max.y, b.min.z),
                    new Vector3(b.min.x, b.max.y, b.max.z), new Vector3(b.max.x, b.max.y, b.max.z)
                };
                foreach (var c in corners)
                {
                    float ry = root.transform.InverseTransformPoint(c).y;
                    if (ry > maxSeatRootY) maxSeatRootY = ry;
                }
            }
            const float targetMaxSeatY = 0.965f; // KF21_window_lf ceiling at Z=5.9..6.4 is 1.096..1.105 -> >=13cm clearance!
            if (maxSeatRootY > -100f)
            {
                float dy = targetMaxSeatY - maxSeatRootY;
                Vector3 curLocal = root.transform.InverseTransformPoint(pil.transform.position);
                curLocal.y += dy;
                pil.transform.position = root.transform.TransformPoint(curLocal);
                Debug.Log($"[KF21Build] Calibrated Pilot+EjectionSeat: scale=0.86, rootPos={curLocal:F3}, measuredMaxY={maxSeatRootY:F3} -> clampedTopY={targetMaxSeatY:F3} (canopy ceiling=1.105, clearance=+{1.105f - targetMaxSeatY:F3}m)!");
            }
        }

        // 7. Align lights, chocks, ladder, gun, vortices & native wing pylons (Mid-Inner @ ±2.95, Mid-Outer @ ±3.85!)
        Vector3 nwPos = new Vector3(0.0f, -2.23f, 6.06f);
        Vector3 mwLPos = new Vector3(-1.72f, -2.23f, -0.82f);
        Vector3 mwRPos = new Vector3(+1.72f, -2.23f, -0.82f);
        var nwT = FindKF("KF21_Wheel_F");
        var mlT = FindKF("KF21_Wheel_L");
        var mrT = FindKF("KF21_Wheel_R");
        if (nwT != null) nwPos = root.transform.InverseTransformPoint(nwT.position);
        if (mlT != null) mwLPos = root.transform.InverseTransformPoint(mlT.position);
        if (mrT != null) mwRPos = root.transform.InverseTransformPoint(mrT.position);

        void AlignPylonByTop(Transform pylonT, Vector3 targetTopRoot)
        {
            if (pylonT == null) return;
            var pmr = pylonT.GetComponent<MeshRenderer>();
            if (pmr != null)
            {
                Bounds b = pmr.bounds;
                Vector3 curTopW = new Vector3(b.center.x, b.max.y, b.center.z);
                pylonT.position += (root.transform.TransformPoint(targetTopRoot) - curTopW);
            }
            else
            {
                pylonT.position = root.transform.TransformPoint(targetTopRoot);
            }
        }

        foreach (var tr in root.GetComponentsInChildren<Transform>(true))
        {
            string tn = tr.name;
            if (tn == "ladder")
                tr.position = root.transform.TransformPoint(new Vector3(-1.20f, -2.23f, 6.30f));
            else if (tn == "chocks")
            {
                Vector3 lp = root.transform.InverseTransformPoint(tr.position);
                if (Mathf.Abs(lp.x) < 0.4f) tr.position = root.transform.TransformPoint(new Vector3(nwPos.x, -2.23f, nwPos.z));
                else if (lp.x < 0f)         tr.position = root.transform.TransformPoint(new Vector3(mwLPos.x, -2.23f, mwLPos.z));
                else                        tr.position = root.transform.TransformPoint(new Vector3(mwRPos.x, -2.23f, mwRPos.z));
            }
            else if (tn == "navlight_L")
            {
                tr.position = root.transform.TransformPoint(new Vector3(-5.48f, -0.01f, -2.18f));
                foreach (var ch in tr.GetComponentsInChildren<Transform>(true)) if (ch != tr) ch.localPosition = Vector3.zero;
            }
            else if (tn == "navlight_R")
            {
                tr.position = root.transform.TransformPoint(new Vector3(+5.48f, -0.01f, -2.18f));
                foreach (var ch in tr.GetComponentsInChildren<Transform>(true)) if (ch != tr) ch.localPosition = Vector3.zero;
            }
            else if (tn == "gearLight_F")
            {
                tr.position = root.transform.TransformPoint(new Vector3(0.0f, -1.15f, +5.85f));
                foreach (var ch in tr.GetComponentsInChildren<Transform>(true)) if (ch != tr) ch.localPosition = Vector3.zero;
            }
            else if (tn == "wingtipvortex_L")
                tr.position = root.transform.TransformPoint(new Vector3(-5.61f, -0.03f, -2.81f));
            else if (tn == "wingtipvortex_R")
                tr.position = root.transform.TransformPoint(new Vector3(+5.61f, -0.03f, -2.81f));
            else if (tn == "vaporCone")
                tr.position = root.transform.TransformPoint(new Vector3(0.0f, 0.05f, +0.40f));
            else if (tn == "wingVapor_L")
                tr.position = root.transform.TransformPoint(new Vector3(-2.30f, -0.02f, +0.60f));
            else if (tn == "wingVapor_R")
                tr.position = root.transform.TransformPoint(new Vector3(+2.30f, -0.02f, +0.60f));
            else if (tn == "gun" || tn == "gunMuzzle")
            {
                tr.position = root.transform.TransformPoint(new Vector3(-1.45f, 0.08f, 4.35f));
                tr.rotation = root.transform.rotation;
            }
            else if (tn == "pylon_L1") AlignPylonByTop(tr, new Vector3(-2.95f, -0.11f, -0.80f));
            else if (tn == "pylon_R1") AlignPylonByTop(tr, new Vector3(+2.95f, -0.11f, -0.80f));
            else if (tn == "pylon_L2") AlignPylonByTop(tr, new Vector3(-3.85f, -0.09f, -1.55f));
            else if (tn == "pylon_R2") AlignPylonByTop(tr, new Vector3(+3.85f, -0.09f, -1.55f));
            else if (tn == "castPoint_F")
            {
                // Raise KR-67 front gear raycast +16.5cm so KF-21 nose tire (-2.230m) rests level & flush on tarmac (ZERO floating!)
                tr.position += root.transform.up * 0.165f;
            }
            else if (tn == "castPoint_L" || tn == "castPoint_R")
            {
                tr.position += root.transform.up * 0.030f;
            }
        }

        // 7a. Calibrate donor LandingGear springRate & front wheelRadius to KF-21 lighter 11.8t mass & 0.281m nose tire
        foreach (var lg in FindCompsByTypeName(root, "LandingGear"))
        {
            var so = new SerializedObject(lg);
            var pSteer = so.FindProperty("steering");
            bool isFront = (pSteer != null && pSteer.boolValue) || lg.gameObject.name.IndexOf("_F", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isFront)
            {
                SetFloat(so, "wheelRadius", 0.281f);
                SetFloat(so, "springRate", 240000f);
                SetFloat(so, "dampingRate", 26000f);
            }
            else
            {
                SetFloat(so, "springRate", 400000f);
                SetFloat(so, "dampingRate", 65000f);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 7b. BUILD USER-REQUESTED 6-SET HARDPOINT ARCHITECTURE WITH CUSTOM CONFORMAL KF-21 STEALTH PYLONS!
        //     0: Internal Cannon
        //     1: Conformal Belly Bay (x4) — 4 semi-recessed conformal slots COMBINED into ONE HardpointSet!
        //     2: Wing Root Pylons         — custom conformal KF21_Pylon_Root_L/R @ ±2.12 (1400L Drop Tank + heavy!)
        //     3: Mid-Inner Wing Pylons    — custom conformal KF21_Pylon_MidIn_L/R @ ±2.95
        //     4: Mid-Outer Wing Pylons    — custom conformal KF21_Pylon_MidOut_L/R @ ±3.85
        //     5: Wingtip Rails            — custom stealth LAU-128 KF21_Pylon_Tip_L/R @ ±5.665
        ConfigureKF21HardpointSets(root, dropTankMount, mats, FindRoot);

        // 8. Tune Hanwha AESA Radar (70 deg scan cone, 90 km max range!) & EOTS TargetDetector
        foreach (var rad in FindCompsByTypeName(root, "Radar"))
        {
            var so = new SerializedObject(rad);
            SetFloat(so, "radarCone", 70.0f);
            var rp = so.FindProperty("RadarParameters");
            if (rp != null) SetRelFloat(rp, "maxRange", 90000.0f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        foreach (var td in FindCompsByTypeName(root, "TargetDetector"))
        {
            var so = new SerializedObject(td);
            var pVis = so.FindProperty("visualRange");
            var pMag = so.FindProperty("magnification");
            if (pMag != null && (pVis == null || pVis.floatValue > 0.1f))
            {
                pMag.floatValue = 1.0f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // 8b. Trim physical airframe dry mass (KR-67 16,040 kg -> real KF-21 ~11,850 kg, uniform 0.735x preserves exact CoM!)
        //     & internal fuel capacity (KR-67 8,200 kg -> real KF-21 ~5,900 kg, 0.72x so 1400L drop tanks shine!)
        float totalMassBefore = 0f, totalMassAfter = 0f;
        foreach (var up in FindCompsByTypeName(root, "UnitPart"))
        {
            var so = new SerializedObject(up);
            var pm = so.FindProperty("mass");
            if (pm != null && pm.floatValue > 0.1f)
            {
                totalMassBefore += pm.floatValue;
                float newMass = Mathf.Max(45f, Mathf.Round(pm.floatValue * 0.735f));
                pm.floatValue = newMass;
                totalMassAfter += newMass;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        float totalFuelBefore = 0f, totalFuelAfter = 0f;
        foreach (var ft in FindCompsByTypeName(root, "FuelTank"))
        {
            var so = new SerializedObject(ft);
            var pc = so.FindProperty("fuelCapacity");
            if (pc != null && pc.floatValue > 0.1f)
            {
                totalFuelBefore += pc.floatValue;
                float newCap = Mathf.Round(pc.floatValue * 0.72f);
                pc.floatValue = newCap;
                totalFuelAfter += newCap;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        Debug.Log($"[KF21Build] Trimmed physical dry mass {totalMassBefore:F0} -> {totalMassAfter:F0} kg, internal fuel {totalFuelBefore:F0} -> {totalFuelAfter:F0} kg!");

        // 9. Tune Twin GE F414-GE-400K Engines (Exact real KF-21 thrust: 2x64kN Dry + 2x35kN AB = 2x99kN = 198kN Wet!)
        foreach (var tj in FindCompsByTypeName(root, "Turbojet"))
        {
            var so = new SerializedObject(tj);
            SetFloat(so, "maxThrust", 64000f);
            SetFloat(so, "maxSpeed", 605f);
            SetFloat(so, "spoolRate", 2600f);
            SetVec3(so, "thrustVectoring", Vector3.zero);
            SetVec3(so, "thrustVectoringGain", Vector3.zero);
            SetFloat(so, "thrustVectoringMaxAirspeed", 0f);
            var vt = so.FindProperty("vectoringTransforms");
            if (vt != null && vt.isArray) vt.arraySize = 0;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // Swap KR-67 flat 2D-TVC afterburner -> FS-12 ROUND axisymmetric afterburner + FIX heat_haze 180-deg AFT orientation!
        Mesh fsFlameMesh = null; Material[] fsFlameMats = null; Quaternion fsFlameRot = Quaternion.identity; Vector3 fsFlameScale = Vector3.one;
        Mesh fsGlowMesh  = null; Material[] fsGlowMats  = null; Quaternion fsGlowRot  = Quaternion.identity; Vector3 fsGlowScale  = Vector3.one;
        var fsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Blueprinter/_donotship/GameObject/Fighter1_PLACEHOLDER.prefab");
        if (fsPrefab != null)
        {
            foreach (var tr in fsPrefab.GetComponentsInChildren<Transform>(true))
            {
                if (tr.name == "afterburner_flame")
                {
                    var mf = tr.GetComponent<MeshFilter>(); var mr = tr.GetComponent<MeshRenderer>();
                    if (mf != null) fsFlameMesh = mf.sharedMesh;
                    if (mr != null) fsFlameMats = mr.sharedMaterials;
                    fsFlameRot = tr.localRotation; fsFlameScale = tr.localScale;
                }
                else if (tr.name == "afterburner_nozzle_glow")
                {
                    var mf = tr.GetComponent<MeshFilter>(); var mr = tr.GetComponent<MeshRenderer>();
                    if (mf != null) fsGlowMesh = mf.sharedMesh;
                    if (mr != null) fsGlowMats = mr.sharedMaterials;
                    fsGlowRot = tr.localRotation; fsGlowScale = tr.localScale;
                }
            }
        }

        Quaternion aftParticleRot = root.transform.rotation * Quaternion.Euler(0f, 180f, 0f);
        foreach (var noz in FindCompsByTypeName(root, "JetNozzle"))
        {
            noz.transform.localRotation = Quaternion.identity;
            bool isLeft = noz.gameObject.name.EndsWith("_L", StringComparison.OrdinalIgnoreCase)
                       || root.transform.InverseTransformPoint(noz.transform.position).x < 0f;
            Vector3 abCenter   = new Vector3(isLeft ? -0.584f : +0.584f, -0.160f, -5.32f);
            Vector3 exitCenter = new Vector3(isLeft ? -0.584f : +0.584f, -0.160f, -5.58f);

            var abAnchorGo = new GameObject(isLeft ? "KF21_AfterburnerAnchor_L" : "KF21_AfterburnerAnchor_R");
            abAnchorGo.layer = 14;
            abAnchorGo.transform.SetParent(noz.transform, false);
            abAnchorGo.transform.position = root.transform.TransformPoint(abCenter);
            abAnchorGo.transform.rotation = root.transform.rotation;
            abAnchorGo.transform.localScale = new Vector3(0.76f, 0.76f, 0.90f);

            // Decouple physical thrust axis (balanced Y = +0.176m) from visual flameRenderer (Y = -0.160m)
            var physThrustGo = new GameObject(isLeft ? "KF21_PhysThrust_L" : "KF21_PhysThrust_R");
            physThrustGo.layer = 14;
            physThrustGo.transform.SetParent(noz.transform, false);
            physThrustGo.transform.position = root.transform.TransformPoint(new Vector3(isLeft ? -0.584f : +0.584f, +0.176f, -5.60f));
            physThrustGo.transform.rotation = root.transform.rotation;
            physThrustGo.transform.localScale = Vector3.one;

            var so = new SerializedObject(noz);
            var pThrustTr = so.FindProperty("thrustTransform");
            if (pThrustTr != null) pThrustTr.objectReferenceValue = physThrustGo.transform;
            SetFloat(so, "pitchThrust", 0f);
            SetFloat(so, "rollThrust", 0f);
            var vt = so.FindProperty("vectorTransforms");
            if (vt != null && vt.isArray) vt.arraySize = 0;

            var ab = so.FindProperty("afterburners");
            if (ab != null && ab.isArray && ab.arraySize > 0)
            {
                var ab0 = ab.GetArrayElementAtIndex(0);
                SetRelFloat(ab0, "thrust", 35000f);
                SetRelFloat(ab0, "fuelConsumption", 3.4f);

                var flameRend = ab0.FindPropertyRelative("flameRenderer")?.objectReferenceValue as MeshRenderer;
                if (flameRend != null)
                {
                    if (fsFlameMesh != null) { var fmf = flameRend.GetComponent<MeshFilter>(); if (fmf != null) fmf.sharedMesh = fsFlameMesh; }
                    if (fsFlameMats != null && fsFlameMats.Length > 0) flameRend.sharedMaterials = fsFlameMats;
                    flameRend.enabled = true;
                    flameRend.transform.SetParent(abAnchorGo.transform, false);
                    flameRend.transform.position = root.transform.TransformPoint(exitCenter);
                    flameRend.transform.localRotation = fsFlameRot;
                    flameRend.transform.localScale = fsFlameScale;
                }

                var glowRend = ab0.FindPropertyRelative("nozzleGlowRenderer")?.objectReferenceValue as MeshRenderer;
                if (glowRend != null)
                {
                    if (fsGlowMesh != null) { var gmf = glowRend.GetComponent<MeshFilter>(); if (gmf != null) gmf.sharedMesh = fsGlowMesh; }
                    if (fsGlowMats != null && fsGlowMats.Length > 0) glowRend.sharedMaterials = fsGlowMats;
                    glowRend.enabled = true;
                    glowRend.transform.SetParent(abAnchorGo.transform, false);
                    glowRend.transform.localPosition = Vector3.zero;
                    glowRend.transform.localRotation = fsGlowRot;
                    glowRend.transform.localScale = fsGlowScale;
                }
            }

            // CRITICAL FIX: heat_haze ParticleSystem emits along local +Z -> MUST be rotated 180 deg Y so exhaust shimmer flows AFT (-Z)!
            foreach (var child in noz.GetComponentsInChildren<Transform>(true))
            {
                string cn = child.name.ToLowerInvariant();
                if (cn.Contains("heat_haze"))
                {
                    child.position = root.transform.TransformPoint(exitCenter);
                    child.rotation = aftParticleRot;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 10. Tune Fly-By-Wire (KF-21 Block 1 crisp 9G maneuverability, iFactor = 0!)
        foreach (var cf in FindCompsByTypeName(root, "ControlsFilter"))
        {
            var so = new SerializedObject(cf);
            var fbw = so.FindProperty("flyByWire");
            if (fbw != null)
            {
                SetRelFloat(fbw, "gLimitPositive", 10.0f);
                SetRelFloat(fbw, "iFactor", 0.0f);
                SetRelFloat(fbw, "pFactorFast", 6.5f);
                SetRelFloat(fbw, "dFactorFast", 1.45f);
                SetRelFloat(fbw, "alphaLimiter", 25.0f);
                SetRelFloat(fbw, "alphaLimiterStrength", 0.12f);
                SetRelFloat(fbw, "yawTightness", 2.6f);
                SetRelFloat(fbw, "yawWeathervaning", 0.0f);
                SetRelFloat(fbw, "rollTightness", 0.65f);
                SetRelFloat(fbw, "maxRollAngularVel", 5.5f);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 11. Strip missing scripts & save prefab
        int removedMissing = 0;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            removedMissing += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
        Debug.Log("[KF21Build] Removed " + removedMissing + " missing script component(s).");

        string prefabPath = ModRoot + "/Prefabs/" + AircraftKey + ".prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
            AssetDatabase.DeleteAsset(prefabPath);

        bool saveOk;
        var savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out saveOk);
        Object.DestroyImmediate(root);
        if (!saveOk || savedPrefab == null)
            throw new Exception("PrefabUtility.SaveAsPrefabAsset failed for " + prefabPath);
        Debug.Log("[KF21Build] Saved prefab cleanly: " + prefabPath);
        return savedPrefab;
    }

    private static void ConfigureKF21HardpointSets(
        GameObject root, ScriptableObject dropTankMount, Dictionary<string, Material> mats,
        Func<string, Transform> FindRoot)
    {
        var wmComp = FindCompByTypeName(root, "WeaponManager");
        if (wmComp == null) { Debug.LogWarning("[KF21Build] WeaponManager not found!"); return; }

        Transform fusF  = FindRoot("fuselage_F") ?? root.transform;
        Transform wing1L = FindRoot("wing1_L") ?? root.transform;
        Transform wing1R = FindRoot("wing1_R") ?? root.transform;
        Transform wing2L = FindRoot("wing2_L") ?? wing1L;
        Transform wing2R = FindRoot("wing2_R") ?? wing1R;

        Component fusPart  = FindCompByTypeName(fusF.gameObject,   "UnitPart");
        Component w1LPart  = FindCompByTypeName(wing1L.gameObject, "UnitPart");
        Component w1RPart  = FindCompByTypeName(wing1R.gameObject, "UnitPart");
        Component w2LPart  = FindCompByTypeName(wing2L.gameObject, "UnitPart");
        Component w2RPart  = FindCompByTypeName(wing2R.gameObject, "UnitPart");

        // Load custom conformal stealth pylons FBX (BVH-fitted to KF-21 wing underside & wing-UV mapped for all 6 liveries!)
        var pylonsFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModRoot + "/Models/KF21_Pylons.fbx");
        if (pylonsFbx == null) throw new Exception("Failed to load KF21_Pylons.fbx!");

        Transform MakeHp(string name, Transform parent, Vector3 rootLocalPos)
        {
            var go = new GameObject(name);
            go.layer = 14;
            go.transform.SetParent(parent, false);
            go.transform.position = root.transform.TransformPoint(rootLocalPos);
            go.transform.rotation = root.transform.rotation;
            return go.transform;
        }

        // Instantiate one conformal pylon from KF21_Pylons.fbx directly at its exact flush wing-underneath anchor!
        Renderer MountCustomPylon(string meshName, Transform wingParent, Vector3 anchorRootPos)
        {
            Transform srcT = null;
            foreach (var t in pylonsFbx.GetComponentsInChildren<Transform>(true))
                if (t.name == meshName) { srcT = t; break; }
            if (srcT == null) { Debug.LogWarning("[KF21Build] Missing pylon mesh in KF21_Pylons.fbx: " + meshName); return null; }

            var srcMf = srcT.GetComponent<MeshFilter>();
            var srcMr = srcT.GetComponent<MeshRenderer>();
            if (srcMf == null || srcMf.sharedMesh == null) return null;

            var go = new GameObject(meshName);
            go.layer = 14;
            go.transform.SetParent(wingParent, false);
            go.transform.position = root.transform.TransformPoint(anchorRootPos);
            // Match exact KF21_Visual FBX import rotation (-90 deg X around root -> Blender -Y = Unity +Z, Blender +Z = Unity +Y!)
            go.transform.rotation = root.transform.rotation * Quaternion.Euler(-90f, 0f, 0f);
            go.transform.localScale = Vector3.one;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = srcMf.sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (srcMr != null && srcMr.sharedMaterials != null && srcMr.sharedMaterials.Length > 0)
            {
                var assigned = new Material[srcMr.sharedMaterials.Length];
                for (int i = 0; i < assigned.Length; i++)
                {
                    string key = srcMr.sharedMaterials[i] != null ? srcMr.sharedMaterials[i].name.Replace(" (Instance)", "") : "Mat_KF21_Exterior";
                    if (mats.TryGetValue(key, out var m)) assigned[i] = m;
                    else if (mats.TryGetValue(i == 0 ? "Mat_KF21_Exterior" : "Mat_KF21_Metal", out var fb)) assigned[i] = fb;
                }
                mr.sharedMaterials = assigned;
            }
            else if (mats.TryGetValue("Mat_KF21_Exterior", out var extM))
            {
                mr.sharedMaterials = new[] { extM };
            }
            mr.enabled = true;
            mr.shadowCastingMode = ShadowCastingMode.On;

            // Sanity-check orientation: every pylon is much longer along Z (1.7-2.8m) than tall along Y (~0.35m)
            if (mr.bounds.size.y > mr.bounds.size.z)
                go.transform.rotation = root.transform.rotation;

            Debug.Log($"[KF21Build] Mounted conformal {meshName} at {anchorRootPos} bounds={mr.bounds.size}");
            return mr;
        }

        // 1. 4 Semi-Recessed Conformal Belly hardpoints (combined into ONE HardpointSet, zero pylon!)
        var hpBellyOL = MakeHp("hardpoint_belly_OL", fusF, new Vector3(-0.83f, -1.01f, +0.45f));
        var hpBellyIL = MakeHp("hardpoint_belly_IL", fusF, new Vector3(-0.32f, -1.02f, +0.55f));
        var hpBellyIR = MakeHp("hardpoint_belly_IR", fusF, new Vector3(+0.32f, -1.02f, +0.55f));
        var hpBellyOR = MakeHp("hardpoint_belly_OR", fusF, new Vector3(+0.83f, -1.01f, +0.45f));

        // 2. Custom Conformal Wing Root Pylons (@ ±2.12, carries 1400L Drop Tank + heavy ordnance!)
        Vector3 rootPosL = new Vector3(-2.12f, -0.460f, -0.15f);
        Vector3 rootPosR = new Vector3(+2.12f, -0.460f, -0.15f);
        var pylRootL = MountCustomPylon("KF21_Pylon_Root_L", wing1L, rootPosL);
        var pylRootR = MountCustomPylon("KF21_Pylon_Root_R", wing1R, rootPosR);
        var hpRootL  = MakeHp("hardpoint_wing_root_L", wing1L, rootPosL);
        var hpRootR  = MakeHp("hardpoint_wing_root_R", wing1R, rootPosR);

        // 3. Custom Conformal Mid-Inner Wing Pylons (@ ±3.35 on wing1L/R)
        //    Exact 0.0mm flush contact between pylon bottom rail & weapon hardpoint (Y = -0.435)!
        Vector3 midInPylL = new Vector3(-3.35f, -0.435f, -1.10f);
        Vector3 midInPylR = new Vector3(+3.35f, -0.435f, -1.10f);
        var pylMidInL = MountCustomPylon("KF21_Pylon_MidIn_L", wing1L, midInPylL);
        var pylMidInR = MountCustomPylon("KF21_Pylon_MidIn_R", wing1R, midInPylR);
        var hpMidInL  = MakeHp("hardpoint_midin_L", wing1L, midInPylL);
        var hpMidInR  = MakeHp("hardpoint_midin_R", wing1R, midInPylR);

        // 4. Custom Conformal Mid-Outer Wing Pylons (@ ±4.35 on wing2L/R)
        //    Exact 0.0mm flush contact between pylon bottom rail & weapon hardpoint (Y = -0.395)!
        Vector3 midOutPylL = new Vector3(-4.35f, -0.395f, -1.77f);
        Vector3 midOutPylR = new Vector3(+4.35f, -0.395f, -1.77f);
        var pylMidOutL = MountCustomPylon("KF21_Pylon_MidOut_L", wing2L, midOutPylL);
        var pylMidOutR = MountCustomPylon("KF21_Pylon_MidOut_R", wing2R, midOutPylR);
        var hpMidOutL  = MakeHp("hardpoint_midout_L", wing2L, midOutPylL);
        var hpMidOutR  = MakeHp("hardpoint_midout_R", wing2R, midOutPylR);

        // 5. Authentic KF-21 Near-Wingtip UNDER-WING Outer Pylons (@ ±5.26 on wingTipL/R, 34cm inboard of wingtip!)
        //    Exact 0.0mm flush contact between under-wing pylon bottom rail & AAM hardpoint (Y = -0.265)!
        Transform wingTipL = FindRoot("wingtip_L") ?? wing2L;
        Transform wingTipR = FindRoot("wingtip_R") ?? wing2R;
        Component wTipLPart = FindCompByTypeName(wingTipL.gameObject, "UnitPart") ?? w2LPart;
        Component wTipRPart = FindCompByTypeName(wingTipR.gameObject, "UnitPart") ?? w2RPart;
        Vector3 tipPylL = new Vector3(-5.26f, -0.265f, -2.13f);
        Vector3 tipPylR = new Vector3(+5.26f, -0.265f, -2.13f);
        var pylTipL = MountCustomPylon("KF21_Pylon_Tip_L", wingTipL, tipPylL);
        var pylTipR = MountCustomPylon("KF21_Pylon_Tip_R", wingTipR, tipPylR);
        var hpTipL  = MakeHp("hardpoint_wingtip_L", wingTipL, tipPylL);
        var hpTipR  = MakeHp("hardpoint_wingtip_R", wingTipR, tipPylR);

        // Load clean single-rail AAM WeaponMounts from _donotship
        var aam2Int = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM2_single_internal_PLACEHOLDER.asset");
        var aam4Int = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM4_single_internal_PLACEHOLDER.asset");
        var aam3Int = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM3_single_internal_PLACEHOLDER.asset");
        var aam1Int = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM1_single_internal_PLACEHOLDER.asset");
        var aam3Sgl = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM3_single_PLACEHOLDER.asset");
        var aam1Sgl = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM1_single_PLACEHOLDER.asset");
        var aam2Sgl = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/AAM2_single_PLACEHOLDER.asset");
        var tailHookMount = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Blueprinter/_donotship/MonoBehaviour/TailHook_Multirole1_PLACEHOLDER.asset");

        // 6. Optional Selectable Naval Arresting Tail Hook Hardpoint (attached to fuselage_R!)
        Transform fusR = FindRoot("fuselage_R") ?? fusF;
        Component fusRPart = FindCompByTypeName(fusR.gameObject, "UnitPart") ?? fusPart;
        Transform hpTailHook = FindRoot("tailHook_attachment");
        if (hpTailHook == null)
            hpTailHook = MakeHp("tailHook_attachment", fusR, new Vector3(0.0f, -0.76f, -2.50f));
        else
        {
            hpTailHook.position = root.transform.TransformPoint(new Vector3(0.0f, -0.76f, -2.50f));
            hpTailHook.rotation = root.transform.rotation;
            hpTailHook.localScale = Vector3.one;
        }

        // Snapshot KR-67's original Inner & Outer Wing Pylon weaponOptions before rebuilding sets array!
        var so = new SerializedObject(wmComp);
        var sets = so.FindProperty("hardpointSets");
        if (sets == null || !sets.isArray || sets.arraySize < 6)
        {
            Debug.LogWarning("[KF21Build] Unexpected KR-67 hardpointSets count!");
            return;
        }

        List<Object> ReadOptions(SerializedProperty setProp)
        {
            var res = new List<Object>();
            var opts = setProp.FindPropertyRelative("weaponOptions");
            if (opts != null && opts.isArray)
                for (int i = 0; i < opts.arraySize; i++)
                    res.Add(opts.GetArrayElementAtIndex(i).objectReferenceValue);
            return res;
        }

        List<Object> innerWingOpts = new List<Object>();
        List<Object> outerWingOpts = new List<Object>();
        for (int i = 0; i < sets.arraySize; i++)
        {
            string sname = sets.GetArrayElementAtIndex(i).FindPropertyRelative("name")?.stringValue ?? "";
            if (sname.IndexOf("Inner Wing", StringComparison.OrdinalIgnoreCase) >= 0) innerWingOpts = ReadOptions(sets.GetArrayElementAtIndex(i));
            else if (sname.IndexOf("Outer Wing", StringComparison.OrdinalIgnoreCase) >= 0) outerWingOpts = ReadOptions(sets.GetArrayElementAtIndex(i));
        }

        var rootWingOpts = new List<Object> { null };
        if (dropTankMount != null) rootWingOpts.Add(dropTankMount);
        foreach (var o in innerWingOpts) if (o != null && !rootWingOpts.Contains(o)) rootWingOpts.Add(o);

        if (dropTankMount != null && !innerWingOpts.Contains(dropTankMount)) innerWingOpts.Add(dropTankMount);

        var bellyOpts = new List<Object> { null };
        foreach (var o in new Object[] { aam2Int, aam4Int, aam3Int, aam1Int })
            if (o != null) bellyOpts.Add(o);

        var tipOpts = new List<Object> { null };
        foreach (var o in new Object[] { aam3Sgl, aam1Sgl, aam2Sgl })
            if (o != null) tipOpts.Add(o);

        var hookOpts = new List<Object> { null };
        if (tailHookMount != null) hookOpts.Add(tailHookMount);

        sets.arraySize = 7;

        void FillSet(int idx, string setName, List<Object> opts, (Transform tr, Component part, Renderer pylon)[] hps, Vector3 dims, float massLimit)
        {
            var sp = sets.GetArrayElementAtIndex(idx);
            var pn = sp.FindPropertyRelative("name"); if (pn != null) pn.stringValue = setName;
            var ps = sp.FindPropertyRelative("SymmetryWithPrev"); if (ps != null) ps.boolValue = false;
            var sn = sp.FindPropertyRelative("SymmetryName"); if (sn != null) sn.stringValue = "";
            var pd = sp.FindPropertyRelative("dimensions"); if (pd != null) pd.vector3Value = dims;
            var pm = sp.FindPropertyRelative("massLimit"); if (pm != null) pm.floatValue = massLimit;
            var pre = sp.FindPropertyRelative("precludingHardpointSets"); if (pre != null && pre.isArray) pre.arraySize = 0;

            var wo = sp.FindPropertyRelative("weaponOptions");
            if (wo != null && wo.isArray)
            {
                wo.arraySize = opts.Count;
                for (int i = 0; i < opts.Count; i++)
                    wo.GetArrayElementAtIndex(i).objectReferenceValue = opts[i];
            }

            var hpArr = sp.FindPropertyRelative("hardpoints");
            if (hpArr != null && hpArr.isArray)
            {
                hpArr.arraySize = hps.Length;
                for (int i = 0; i < hps.Length; i++)
                {
                    var hp = hpArr.GetArrayElementAtIndex(i);
                    var pt = hp.FindPropertyRelative("transform"); if (pt != null) pt.objectReferenceValue = hps[i].tr;
                    var pp = hp.FindPropertyRelative("part"); if (pp != null) pp.objectReferenceValue = hps[i].part;
                    var py = hp.FindPropertyRelative("Pylon"); if (py != null) py.objectReferenceValue = hps[i].pylon;
                    var pl = hp.FindPropertyRelative("Plug"); if (pl != null) pl.objectReferenceValue = null;
                    var bd = hp.FindPropertyRelative("bayDoors"); if (bd != null && bd.isArray) bd.arraySize = 0;
                    var dd = hp.FindPropertyRelative("doorOpenDuration"); if (dd != null) dd.floatValue = 0f;
                    var bw = hp.FindPropertyRelative("BuiltInWeapons"); if (bw != null && bw.isArray) bw.arraySize = 0;
                    var bt = hp.FindPropertyRelative("BuiltInTurrets"); if (bt != null && bt.isArray) bt.arraySize = 0;
                    var po = hp.FindPropertyRelative("pylonOptions"); if (po != null && po.isArray) po.arraySize = 0;
                }
            }
        }

        FillSet(1, "Conformal Belly Bay (x4)", bellyOpts,
            new[] { (hpBellyOL, fusPart, (Renderer)null), (hpBellyIL, fusPart, (Renderer)null), (hpBellyIR, fusPart, (Renderer)null), (hpBellyOR, fusPart, (Renderer)null) },
            new Vector3(0.45f, 0.45f, 4.2f), 400f);
        FillSet(2, "Wing Root Pylons", rootWingOpts,
            new[] { (hpRootL, w1LPart, pylRootL), (hpRootR, w1RPart, pylRootR) },
            new Vector3(1.4f, 1.4f, 4.8f), 1600f);
        FillSet(3, "Mid-Inner Wing Pylons", innerWingOpts,
            new[] { (hpMidInL, w1LPart, pylMidInL), (hpMidInR, w1RPart, pylMidInR) },
            new Vector3(1.4f, 1.4f, 4.5f), 1400f);
        FillSet(4, "Mid-Outer Wing Pylons", outerWingOpts,
            new[] { (hpMidOutL, w2LPart, pylMidOutL), (hpMidOutR, w2RPart, pylMidOutR) },
            new Vector3(1.2f, 1.2f, 4.0f), 900f);
        FillSet(5, "Outer Wingtip Pylons", tipOpts,
            new[] { (hpTipL, wTipLPart, pylTipL), (hpTipR, wTipRPart, pylTipR) },
            new Vector3(0.55f, 0.55f, 4.0f), 300f);
        FillSet(6, "Tail Hook", hookOpts,
            new[] { (hpTailHook, fusRPart, (Renderer)null) },
            new Vector3(0.5f, 0.5f, 2.5f), 200f);

        so.ApplyModifiedPropertiesWithoutUndo();
        Debug.Log("[KF21Build] Configured 7-set KF-21 Hardpoints (with 8 conformal pylons + optional Tail Hook slot)!");
    }

    private static void CreateHangarOp()
    {
        string path = ModRoot + "/OpAddAircraftToHangars_KF21.asset";
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null)
            AssetDatabase.DeleteAsset(path);

        var op = ScriptableObject.CreateInstance<OpAddAircraftToHangars>();
        op.name = "OpAddAircraftToHangars_KF21";
        op.aircraftJsonKey = AircraftKey;
        op.hangars = new List<OpAddAircraftToHangars.HangarTarget>
        {
            new OpAddAircraftToHangars.HangarTarget { hangarUnitJsonKey = "hangar_med",      hangarNames = new List<string> { "hangar_med" } },
            new OpAddAircraftToHangars.HangarTarget { hangarUnitJsonKey = "revetment1",      hangarNames = new List<string> { "revetment1" } },
            new OpAddAircraftToHangars.HangarTarget { hangarUnitJsonKey = "shelter1",        hangarNames = new List<string> { "shelter1" } },
            // FleetCarrier1 (Hyperion): exact KR-67 (Multirole1) fighter hangars ("hangar_R1", "hangar_R2", "hangar_R3")!
            // Exclude "hangar_F" (pure helicopter pad for AttackHelo1/UtilityHelo1 only!).
            new OpAddAircraftToHangars.HangarTarget { hangarUnitJsonKey = "FleetCarrier1",   hangarNames = new List<string> { "hangar_R1", "hangar_R2", "hangar_R3" } },
        };
        AssetDatabase.CreateAsset(op, path);
        EditorUtility.SetDirty(op);
        Debug.Log("[KF21Build] Created hangar registration op: " + path);
    }

    private static void SaveOrReplaceAsset(Object asset, string path)
    {
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null)
            AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(asset, path);
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        string leaf = Path.GetFileName(folder);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }

    private static List<Component> FindCompsByTypeName(GameObject root, string typeName)
    {
        var list = new List<Component>();
        foreach (var c in root.GetComponentsInChildren<Component>(true))
            if (c != null && MatchesTypeOrBase(c.GetType(), typeName)) list.Add(c);
        return list;
    }

    private static bool MatchesTypeOrBase(Type t, string typeName)
    {
        while (t != null)
        {
            if (t.Name == typeName) return true;
            t = t.BaseType;
        }
        return false;
    }

    private static Component FindCompByTypeName(GameObject go, string typeName)
    {
        if (go == null) return null;
        foreach (var c in go.GetComponents<Component>())
            if (c != null && MatchesTypeOrBase(c.GetType(), typeName)) return c;
        foreach (var c in go.GetComponentsInChildren<Component>(true))
            if (c != null && MatchesTypeOrBase(c.GetType(), typeName)) return c;
        return null;
    }

    private static void SetStr(SerializedObject so, string prop, string val)
    {
        var p = so.FindProperty(prop);
        if (p != null) p.stringValue = val;
    }
    private static void SetFloat(SerializedObject so, string prop, float val)
    {
        var p = so.FindProperty(prop);
        if (p != null) p.floatValue = val;
    }
    private static void SetInt(SerializedObject so, string prop, int val)
    {
        var p = so.FindProperty(prop);
        if (p != null) p.intValue = val;
    }
    private static void SetBool(SerializedObject so, string prop, bool val)
    {
        var p = so.FindProperty(prop);
        if (p != null) p.boolValue = val;
    }
    private static void SetVec3(SerializedObject so, string prop, Vector3 val)
    {
        var p = so.FindProperty(prop);
        if (p != null) p.vector3Value = val;
    }
    private static void SetRelFloat(SerializedProperty parent, string rel, float val)
    {
        var p = parent.FindPropertyRelative(rel);
        if (p != null) p.floatValue = val;
    }
}
