using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KF21Compat035
{
    // =========================================================================
    // F-35-GRADE EDGE-TO-EDGE 20"x8" KAI KF-21 PURE-BLACK OLED PANORAMIC LAD (1536x614)
    //   - Deep obsidian-black OLED canvas (#010304) with hairline 1-2px emerald/cyan/amber
    //     vector graphics — ZERO milky gray washout day or night!
    //   - Top Micro-ICAWS Strip: Twin F414 N1/EGT micro-bars, mini KF-21 status icon,
    //     ICAWS, AP/AT, SW AP diamond, COM/NAV badges, MENU & live Mach/Alt/G telemetry
    //   - 4 Equal-Width 384px High-Density Tactical Windows:
    //       Col 1 (TSD): Live 90km AESA Radar PPI w/ compass ticks, sweep & RWR + Live Optics PiP
    //       Col 2 (HUD): Pure-Black Miniature Vector HUD (pitch ladder, boresight, IAS/ALT/HDG)
    //       Col 3 (NAV/SYS): Locked Target telemetry, Dual F414 Fuel/Nozzle FADEC & Airframe status
    //       Col 4 (SMS): True KF-21 8-Station Vector Missile Silhouettes, CHAFF/FLARE & Planform!
    //   - Bottom Miniature Touch-Tab Strip (FCS / SMS / HUD / TSD / EFI)
    //   - Single Camera + Shared 1536x870 Atlas RT (Top=LAD, Bottom-Left=Live Twin ISFD!)
    //   - Strictly throttled at 25 Hz (30 Hz in 3.5s Boot) & gated to local player in 1st-person!
    //   - Full Night Dimmer coverage for ALL panels, RightPillar, UpperBar, Led030, StickRing & Mirrors!
    // =========================================================================
    public class KF21LadMfdController : MonoBehaviour
    {
        private const int StudioLayer = 16;
        private const float ScreenW = 1536f;
        private const float ScreenH = 614f;
        private const float BottomBandH = 410f;
        private const float IsfdW = 512f;
        private const float IsfdH = 256f;
        private const float HoloW = 512f;
        private const float HoloH = 384f;
        private const float HoloX = 544f;
        private const float HoloY = 13f;
        private const float AtlasH = ScreenH + BottomBandH; // 1024px power-of-2 shared atlas (LAD + ISFD + Holo HUD, 0 extra cameras!)
        private const float BootDuration = 3.50f;
        private const int MaxRadarBlips = 40;
        private const float RadarMaxRangeMeters = 90000f;
        private const float RadarRadiusPx = 224f;
        private const float TsdCenterX = 508f;
        private const float TsdCenterY = 330f;

        private struct RadarContact
        {
            public Unit Unit;
            public Vector3 WorldPos;
            public Vector3 WorldVel;
            public float DistM;
            public float AltM;
            public float Priority;
            public int Kind; // 0=FriendlyAir, 1=HostileAir, 2=HostileSurface, 3=IncomingMissile
            public bool IsLocked;
            public float HeadingRelDeg;
        }

        // Exact B-Scope Plot Coordinates matching embedded 2K KF21_LAD_MilBackdrop.png (1536x614)!
        private const float BsX0 = 96f, BsX1 = 668f, BsW = 572f, BsCx = 382f;
        private const float BsY0 = 92f, BsY1 = 524f, BsH = 432f;
        private static Sprite _milBackdropSprite;

        // Pure-Black OLED F-35/KF-21 Tactical Palette
        private static readonly Color ColBgOled    = new Color(0.004f, 0.009f, 0.012f, 1.00f);
        private static readonly Color ColHeaderBg  = new Color(0.007f, 0.014f, 0.018f, 1.00f);
        private static readonly Color ColEmerald   = new Color(0.18f,  0.96f,  0.46f,  1.00f);
        private static readonly Color ColGridDim   = new Color(0.10f,  0.58f,  0.30f,  0.65f);
        private static readonly Color ColCyan      = new Color(0.18f,  0.88f,  1.00f,  1.00f);
        private static readonly Color ColCyanDim   = new Color(0.14f,  0.58f,  0.72f,  0.55f);
        private static readonly Color ColAmber     = new Color(1.00f,  0.72f,  0.16f,  1.00f);
        private static readonly Color ColMagenta   = new Color(0.92f,  0.28f,  0.86f,  1.00f);
        private static readonly Color ColRed       = new Color(1.00f,  0.24f,  0.24f,  1.00f);
        private static readonly Color ColSlate     = new Color(0.26f,  0.42f,  0.34f,  0.72f);
        private static readonly Color ColWhite     = new Color(0.88f,  0.96f,  0.91f,  1.00f);

        private Aircraft _aircraft;
        private KF21VisualAnimSync _animSync;
        private KF21DropTankController _dropTank;
        private KF21DamageModelSync _dmgSync;
        private KF21CockpitDamageFX _dmgFx;
        private Turbojet[] _turbojets;
        private FlareEjector[] _flareEjectors;
        private RadarJammer[] _radarJammers;
        private MissileWarning _missileWarning;
        private TailHook _tailHook;
        private TerrainWarningSystem _terrainWarning;
        private AudioClip _terrainWarnClip;
        private bool _pullUpActive;
        private float _lastPullUpAudio = -10f;
        private float _terrainCheckAccum;
        private GameObject _holoBreakXRoot;
        private Material _srcScreenMat;
        private GameObject _studioRoot;
        private Camera _ladCam;
        private RenderTexture _ladRt;
        private Material _ladMat;
        private Material _isfdMat;
        private Material _holoMat;
        private Mesh _holoMesh;
        private MeshRenderer _holoRenderer;
        private Sprite _circleSprite;
        private Sprite _ringSprite;
        private Sprite _triSprite;
        private Sprite _chevronSprite;
        private Sprite _diamondSprite;
        private Sprite _crackedOledSprite;
        private Sprite _missileSprite;
        private Sprite _tankSprite;
        private Sprite _kf21PlanformSprite;

        // Live Twin Square ISFD (Left Engine Matrix + Right Blue-Sky / Ochre-Ground Standby Horizon!)
        private RectTransform _isfdHorizonRt;
        private Image _isfdCrackImg;
        private TextMeshProUGUI _isfdIasTxt, _isfdAltTxt, _isfdHdgTxt;
        private TextMeshProUGUI _isfdEngLeftTxt, _isfdEngRightTxt;

        // Embedded Native TargetCam / LandingCam inside Columns 1-2
        private GameObject _targetCamGo, _landingCamGo;
        private GameObject _pipFrameGo;

        // Top Micro-ICAWS Ribbon
        private TextMeshProUGUI _topEngTxt, _topIcawsTxt, _topTelemTopTxt, _topTelemBotTxt;

        // Col 1-2 (LEFT HALF 0..768): DCS SQUARE B-SCOPE AESA FCR + VELOCITY VECTORS + ELEV + DLZ!
        private RectTransform _radarSweep;
        private RectTransform _bscopeElCaretRt;
        private TextMeshProUGUI _radarHdrTxt, _rwrTxt, _tsdRingLbl1, _tsdRingLbl2, _tsdRingLbl3;
        private readonly RectTransform[] _blipRt = new RectTransform[MaxRadarBlips];
        private readonly Image[] _blipImg = new Image[MaxRadarBlips];
        private readonly RectTransform[] _blipVelRt = new RectTransform[MaxRadarBlips];
        private readonly Image[] _blipVelImg = new Image[MaxRadarBlips];
        private readonly TextMeshProUGUI[] _blipAltTxt = new TextMeshProUGUI[MaxRadarBlips];
        private RectTransform _lockBoxRt;
        private RectTransform _lockLineRt;
        private GameObject _dlzRootGo;
        private RectTransform _dlzRmaxTickRt, _dlzRneBoxRt, _dlzTgtCaretRt;
        private TextMeshProUGUI _dlzVcTxt;
        private readonly List<RadarContact> _radarBuf = new List<RadarContact>(64);
        private float _curRadarRangeM = 45000f;
        private float _sweepAngle;
        private float _sweepDir = 1f;
        private float _radarScanTimer;

        // LAD Damage / Loss-of-Control Fault & Cracked-OLED Overlay
        private GameObject _ladFaultRoot;
        private Image _ladCrackImg;
        private RectTransform _ladTearBar;
        private Image _ladTearImg;
        private GameObject _ladWarnBox;
        private Image _ladWarnBoxBg;
        private TextMeshProUGUI _ladWarnTxt;
        private Image _ladBrownoutVeil;

        // Plan B KF-21 Self-Contained Wide-Angle Holographic HUD Glass Combiner (512x384!)
        //   ALL flight & combat telemetry cleanly zoned strictly INSIDE the physical HUD glass!
        private RectTransform _holoRootRt;
        private RectTransform _holoPitchRt;
        private TextMeshProUGUI _holoHdgTxt, _holoBotL, _holoBotR, _holoAlertTxt;
        private TextMeshProUGUI _holoIasTxt, _holoAltTxt, _holoLeftStackTxt, _holoRightStackTxt, _holoFuelTxt, _holoCmTxt;
        private RectTransform _holoFuelBar;
        private Image _holoFuelImg;
        private GameObject _holoAoaRoot;
        private TextMeshProUGUI _holoAoaFast, _holoAoaOn, _holoAoaSlow;
        private GameObject _holoAlertBox;
        private Image _holoAlertBorder;

        // Display-Only Forward Cockpit HUD + Full Off-Boresight HMD (头瞄) Support!
        //   - Looking forward at HUD glass: hides floating outer gauges & oversized vanilla pitch ladder -> 100% display-only!
        //   - Turning head off-boresight (HMD visor docked): seamlessly restores HMD visor gauges (speed/alt/G/AoA/wpn) + HMD sight!
        //   - Exiting cockpit / 3rd-person / OnDestroy: restores 100% vanilla state!
        private readonly List<(Transform tr, Vector3 origScale)> _vanillaFixedHudTrs = new List<(Transform, Vector3)>(24);
        private readonly List<(Transform tr, Vector3 origScale)> _vanillaHmdDockableTrs = new List<(Transform, Vector3)>(16);
        private Component _physAppMgr;
        private System.Reflection.FieldInfo _fDockProgress;
        private System.Reflection.FieldInfo _fIsDockedToHmd;
        private float _outerHudSearchTimer;
        private bool _outerHudSearched;
        private bool _outerHudHidden;
        private float _lastHmdScale = -1f;

        // Mid-Right (768..1148): 4x Rotating 240-deg F414 Arc Dials + NOZ + KF-21 Fuel Planform Schematic!
        private RectTransform _dialN1L, _dialN1R, _dialEgtL, _dialEgtR;
        private Image _dialN1LImg, _dialN1RImg, _dialEgtLImg, _dialEgtRImg;
        private TextMeshProUGUI _dialN1LTxt, _dialN1RTxt, _dialEgtLTxt, _dialEgtRTxt, _hydTxt;
        private RectTransform _intFuelBar, _extFuelBarL, _extFuelBarR, _nozBarL, _nozBarR;
        private Image _intFuelImg, _extFuelImgL, _extFuelImgR, _nozImgL, _nozImgR;
        private TextMeshProUGUI _intFuelTxt, _extFuelLTxt, _extFuelRTxt, _totalFuelTxt;
        private TextMeshProUGUI _pillGear, _pillFlap, _pillBrk, _pillHook, _pillAb;

        // Col 4: True 12-Station Symmetrical KF-21 Silhouette SMS Stores Page (4L + 4Belly + 4R + Live Flares/ECM!)
        private TextMeshProUGUI _smsArmBadgeTxt, _smsSelTxt, _smsCmTxt, _smsBayTxt;
        private readonly Image[] _smsMslIcon = new Image[12];
        private readonly Image[] _smsStaDot  = new Image[12];
        private readonly TextMeshProUGUI[] _smsMiniRows = new TextMeshProUGUI[6];
        private readonly List<Hardpoint> _hpSortBuf = new List<Hardpoint>(8);

        // 3.5s Widescreen Full-Canvas Boot Animation
        private bool _bootActive;
        private float _bootTime;
        private CanvasGroup _bootCg;
        private RectTransform _bootScanLine, _bootPowerLine, _bootProgFill, _bootCalFill;
        private TextMeshProUGUI _bootTitle, _bootPct, _bootPostL, _bootPostR;

        // Performance-Optimized Day/Night Adaptive Cockpit Lighting (10 Hz, 0 shadow cost!)
        private Light _cockpitBounceLight;
        private readonly List<(Material mat, Color baseEm, int kind)> _backlitMats = new List<(Material, Color, int)>(); // 0=coolPanel, 1=warmLamp/LED/Ring, 2=mirror
        private float _lightTimer;
        private float _nightFactor;

        // Native 0.35 PhysicalLoadingScreen Software Loader Driver
        private static readonly string[] HudBootApps = {
            "KAI_OFPS_BLK1_OS",
            "HANWHA_AESA_MFR",
            "GE_F414_FADEC_BUS",
            "FBW_10G_ENVELOPE",
            "SMS_6STA_PYLONS",
            "EOTS_IRST_OPTICS",
            "RWR_EW_CMDS_SUITE",
            "KF21_BORAMAE_READY"
        };
        private MonoBehaviour _physLoadComp;
        private TMP_Text _physLoadText;
        private System.Reflection.MethodInfo _physSetProgress;
        private System.Reflection.PropertyInfo _physIsPlayingProp;
        private bool _physLoadSearched;
        private bool _physLoadActive;
        private bool _physLoadDone;
        private float _physLoadTime;
        private int _physLoadLastIdx = -1;

        // Throttled Render & UI Timers
        private float _renderAccum;
        private float _uiAccum;
        private float _peakG = 1.0f;
        private bool _initialized;
        private readonly StringBuilder _sb = new StringBuilder(256);

        public void Setup(Aircraft aircraft, Cockpit cockpit, TacScreen tacScreen)
        {
            if (_initialized) return;
            if (aircraft == null) return;
            bool isLocal = (CombatHUD.i != null && CombatHUD.i.aircraft == aircraft) || (aircraft.Player != null);
            if (!isLocal && CombatHUD.i != null && CombatHUD.i.aircraft != null) return;

            _initialized = true;
            _aircraft  = aircraft;
            _animSync  = aircraft.GetComponent<KF21VisualAnimSync>();
            _dropTank  = aircraft.GetComponent<KF21DropTankController>();
            _dmgSync   = aircraft.GetComponent<KF21DamageModelSync>();
            _dmgFx     = aircraft.GetComponent<KF21CockpitDamageFX>() ?? aircraft.gameObject.AddComponent<KF21CockpitDamageFX>();
            _dmgFx.Initialize(aircraft);
            _turbojets      = aircraft.GetComponentsInChildren<Turbojet>(true);
            _flareEjectors  = aircraft.GetComponentsInChildren<FlareEjector>(true);
            _radarJammers   = aircraft.GetComponentsInChildren<RadarJammer>(true);
            _missileWarning = aircraft.GetComponent<MissileWarning>() ?? aircraft.GetComponentInChildren<MissileWarning>(true);
            _tailHook  = aircraft.GetComponentInChildren<TailHook>(true);
            if (_tailHook == null && aircraft.partLookup != null)
            {
                for (int i = 0; i < aircraft.partLookup.Count; i++)
                {
                    var up = aircraft.partLookup[i];
                    if (up != null) { _tailHook = up.GetComponentInChildren<TailHook>(true); if (_tailHook != null) break; }
                }
            }

            var canvas = KF21Compat035Plugin.GetField<Canvas>(tacScreen, "canvas");
            var refCam = KF21Compat035Plugin.GetField<Camera>(tacScreen, "cam");
            _srcScreenMat = KF21Compat035Plugin.GetField<Material>(tacScreen, "screenMaterial");
            _targetCamGo  = KF21Compat035Plugin.GetField<GameObject>(tacScreen, "targetCamDisplay");
            _landingCamGo = KF21Compat035Plugin.GetField<GameObject>(tacScreen, "landingCamDisplay");
            if (canvas == null || refCam == null) return;

            MeshRenderer ladRenderer = null;
            MeshRenderer isfdRenderer = null;
            MeshRenderer hudGlassRenderer = null;
            foreach (var mr in aircraft.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.gameObject.name == "Cockpit_LAD_FullScreen") ladRenderer = mr;
                else if (mr.gameObject.name == "Cockpit_ISFD_Screen") isfdRenderer = mr;
                else if (mr.gameObject.name == "Cockpit_HUD_Glass") hudGlassRenderer = mr;
            }
            if (ladRenderer == null)
            {
                foreach (var mr in aircraft.GetComponentsInChildren<MeshRenderer>(true))
                    if (mr.gameObject.name == "Cockpit_MFD_Center") { ladRenderer = mr; break; }
            }
            if (ladRenderer == null) return;

            TMP_FontAsset hudFont = null;
            var sampleTmp = canvas.GetComponentInChildren<TMP_Text>(true);
            if (sampleTmp != null) hudFont = sampleTmp.font;

            BuildProceduralSprites();

            foreach (var mb in aircraft.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                string tn = mb.GetType().Name;
                if (tn == "CockpitWarningLights")
                {
                    // Steal native TerrainWarningSystem & "PULL UP!" Betty AudioClip before disabling donor KR-67 light mesh driver!
                    if (_terrainWarning == null)
                        _terrainWarning = KF21Compat035Plugin.GetField<TerrainWarningSystem>(mb, "terrainWarning");
                    if (_terrainWarnClip == null)
                        _terrainWarnClip = KF21Compat035Plugin.GetField<AudioClip>(mb, "terrainWarningClip");
                    mb.enabled = false;
                }
                else if (tn == "PylonIndicator")
                {
                    mb.enabled = false;
                }
            }
            if (_terrainWarning == null)
                _terrainWarning = new TerrainWarningSystem(aircraft);

            var canvasRt = canvas.GetComponent<RectTransform>();
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null) scaler.enabled = false;

            _studioRoot = new GameObject("KF21_FullScreenLadStudio");
            _studioRoot.transform.position = new Vector3(0f, -25000f, 0f);
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = null;
            canvasRt.SetParent(_studioRoot.transform, false);
            canvasRt.localPosition = Vector3.zero;
            canvasRt.localRotation = Quaternion.identity;
            canvasRt.localScale = Vector3.one * 0.01f;
            canvasRt.sizeDelta = new Vector2(ScreenW, AtlasH);

            for (int i = 0; i < canvasRt.childCount; i++)
            {
                var ch = canvasRt.GetChild(i).gameObject;
                bool keepCam = (ch == _targetCamGo || ch == _landingCamGo);
                if (!keepCam) ch.SetActive(false);
            }

            // Build DCS MIL-STD-1787 3-Window Panoramic LAD over 2K Anti-Aliased Vector Backdrop PNG!
            var rootImg = CreatePanel(canvasRt, "KF21_CustomLAD_Root", new Vector2(0f, BottomBandH * 0.5f), new Vector2(ScreenW, ScreenH), Color.white);
            var rootRt = rootImg.rectTransform;
            EnsureMilBackdropLoaded();
            if (_milBackdropSprite != null) rootImg.sprite = _milBackdropSprite;
            else rootImg.color = ColBgOled;

            BuildTopIcawsRibbon(rootRt, hudFont);
            BuildCol1TsdRadar(rootRt, hudFont);
            BuildCol3NavSystems(rootRt, hudFont);
            BuildCol4SmsSilhouette(rootRt, hudFont);

            // Global Bold pass across LAD so every single military readout is razor-crisp from normal pilot FOV!
            foreach (var t in rootRt.GetComponentsInChildren<TextMeshProUGUI>(true))
                t.fontStyle = FontStyles.Bold;

            // Build LIVE Twin Square ISFD (BOTTOM-LEFT 512x256 of 1536x1024 atlas, 0 extra cameras!)
            var isfdRootRt = CreatePanel(canvasRt, "KF21_LiveISFD_Root",
                new Vector2(-(ScreenW - IsfdW) * 0.5f, -(AtlasH - IsfdH) * 0.5f),
                new Vector2(IsfdW, IsfdH), new Color(0.014f, 0.018f, 0.024f, 1f)).rectTransform;
            BuildLiveIsfdPanels(isfdRootRt, hudFont);

            // Build Plan B Wide-Angle Holographic HUD Glass Combiner (BOTTOM-CENTER 512x384 transparent-alpha sub-rect!)
            var holoImg = CreatePanel(canvasRt, "KF21_HoloHUD_Root",
                new Vector2((HoloX + HoloW * 0.5f) - ScreenW * 0.5f, (HoloY + HoloH * 0.5f) - AtlasH * 0.5f),
                new Vector2(HoloW, HoloH), Color.clear);
            holoImg.enabled = false;
            BuildHoloHudPanel(holoImg.rectTransform, hudFont);

            // Embed Native TargetCam / LandingCam across Columns 1-2 when active
            EmbedOpticsInCols12(rootRt, hudFont);

            // Build LAD Cracked-OLED / Stall / FLCS-Fail Fault Overlay (above normal panels, below boot!)
            BuildLadFaultOverlay(rootRt, hudFont);

            // Build 3.5s Widescreen Boot-Up Sequence Overlay
            BuildWidescreenBootOverlay(rootRt, hudFont);

            SetLayerRecursive(_studioRoot, StudioLayer);
            Canvas.ForceUpdateCanvases();

            _ladRt = new RenderTexture((int)ScreenW, (int)AtlasH, 16, RenderTextureFormat.ARGB32)
            {
                name = "KF21_LAD_ISFD_HOLO_1536x1024_RT",
                filterMode = FilterMode.Bilinear,
                useMipMap = false
            };
            _ladRt.Create();

            var camGo = new GameObject("KF21_FullScreenLadCam");
            camGo.layer = StudioLayer;
            camGo.transform.SetParent(canvasRt, false);
            camGo.transform.localPosition = new Vector3(0f, 0f, -200f);
            _ladCam = camGo.AddComponent<Camera>();
            _ladCam.orthographic = true;
            _ladCam.orthographicSize = (AtlasH * 0.01f) * 0.5f;
            _ladCam.aspect = ScreenW / AtlasH;
            _ladCam.nearClipPlane = 0.05f;
            _ladCam.farClipPlane = 10f;
            _ladCam.cullingMask = (1 << StudioLayer) | (1 << 5);
            _ladCam.clearFlags = CameraClearFlags.SolidColor;
            _ladCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            _ladCam.targetTexture = _ladRt;
            _ladCam.depth = refCam.depth;
            _ladCam.allowHDR = false;
            _ladCam.allowMSAA = false;
            _ladCam.enabled = false;
            refCam.enabled = false;

            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            _ladMat = new Material(sh) { name = "Mat_KF21_LAD_Live" };
            ComputeUvOrientation(ladRenderer, _aircraft.transform, out var ladFlipS, out var ladFlipO);
            ComposeSubRectUv(0f, BottomBandH / AtlasH, 1f, ScreenH / AtlasH, ladFlipS, ladFlipO, out var ladS, out var ladO);
            AssignTex(_ladMat, "_BaseMap", _ladRt, ladS, ladO);
            AssignTex(_ladMat, "_MainTex", _ladRt, ladS, ladO);
            AssignTex(_ladMat, "_EmissionMap", _ladRt, ladS, ladO);
            if (_ladMat.HasProperty("_BaseColor")) _ladMat.SetColor("_BaseColor", new Color(0.03f, 0.04f, 0.05f, 1f));
            if (_ladMat.HasProperty("_Metallic")) _ladMat.SetFloat("_Metallic", 0.0f);
            if (_ladMat.HasProperty("_Smoothness")) _ladMat.SetFloat("_Smoothness", 0.06f);
            if (_ladMat.HasProperty("_SpecularHighlights")) { _ladMat.SetFloat("_SpecularHighlights", 0f); _ladMat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
            if (_ladMat.HasProperty("_EnvironmentReflections")) { _ladMat.SetFloat("_EnvironmentReflections", 0f); _ladMat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
            if (_ladMat.HasProperty("_EmissionColor")) { _ladMat.EnableKeyword("_EMISSION"); _ladMat.SetColor("_EmissionColor", Color.white * 1.25f); }
            ladRenderer.sharedMaterial = _ladMat;
            ladRenderer.enabled = true;

            if (isfdRenderer != null)
            {
                _isfdMat = new Material(sh) { name = "Mat_KF21_ISFD_Live" };
                ComputeUvOrientation(isfdRenderer, _aircraft.transform, out var isfdFlipS, out var isfdFlipO);
                ComposeSubRectUv(0f, 0f, IsfdW / ScreenW, IsfdH / AtlasH, isfdFlipS, isfdFlipO, out var isfdS, out var isfdO);
                AssignTex(_isfdMat, "_BaseMap", _ladRt, isfdS, isfdO);
                AssignTex(_isfdMat, "_MainTex", _ladRt, isfdS, isfdO);
                AssignTex(_isfdMat, "_EmissionMap", _ladRt, isfdS, isfdO);
                if (_isfdMat.HasProperty("_BaseColor")) _isfdMat.SetColor("_BaseColor", new Color(0.04f, 0.05f, 0.06f, 1f));
                if (_isfdMat.HasProperty("_Metallic")) _isfdMat.SetFloat("_Metallic", 0.0f);
                if (_isfdMat.HasProperty("_Smoothness")) _isfdMat.SetFloat("_Smoothness", 0.06f);
                if (_isfdMat.HasProperty("_SpecularHighlights")) { _isfdMat.SetFloat("_SpecularHighlights", 0f); _isfdMat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
                if (_isfdMat.HasProperty("_EnvironmentReflections")) { _isfdMat.SetFloat("_EnvironmentReflections", 0f); _isfdMat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
                if (_isfdMat.HasProperty("_EmissionColor")) { _isfdMat.EnableKeyword("_EMISSION"); _isfdMat.SetColor("_EmissionColor", Color.white * 1.20f); }
                isfdRenderer.sharedMaterial = _isfdMat;
                isfdRenderer.enabled = true;
            }

            // Clone Cockpit_HUD_Glass as a 1.5mm pilot-side Additive hologram overlay (pure black = 100% transparent!)
            // CRITICAL: URP/Particles/Unlit ignores _BaseMap_ST on MeshRenderers, so we bake the exact 512x384
            // Holo HUD sub-rect directly into a cloned Mesh's vertex UVs (100% immune to shader _ST stripping!).
            if (hudGlassRenderer != null)
            {
                var mfSrc = hudGlassRenderer.GetComponent<MeshFilter>();
                if (mfSrc != null && mfSrc.sharedMesh != null)
                {
                    var holoGo = new GameObject("Cockpit_HUD_Holo");
                    holoGo.layer = hudGlassRenderer.gameObject.layer;
                    holoGo.transform.SetParent(hudGlassRenderer.transform, false);
                    Vector3 aftLocal = hudGlassRenderer.transform.InverseTransformDirection(-_aircraft.transform.forward).normalized;
                    holoGo.transform.localPosition = aftLocal * 0.0015f;
                    holoGo.transform.localRotation = Quaternion.identity;
                    holoGo.transform.localScale = Vector3.one * 0.992f;

                    ComputeUvOrientation(hudGlassRenderer, _aircraft.transform, out var hFlipS, out var hFlipO);
                    ComposeSubRectUv(HoloX / ScreenW, HoloY / AtlasH, HoloW / ScreenW, HoloH / AtlasH, hFlipS, hFlipO, out var hS, out var hO);

                    _holoMesh = Instantiate(mfSrc.sharedMesh);
                    _holoMesh.name = "KF21_HUD_Holo_CroppedUV";
                    var srcUvs = _holoMesh.uv;
                    if (srcUvs != null && srcUvs.Length > 0)
                    {
                        var mapped = new Vector2[srcUvs.Length];
                        for (int ui = 0; ui < srcUvs.Length; ui++)
                        {
                            float u = Mathf.Clamp01(srcUvs[ui].x);
                            float v = Mathf.Clamp01(srcUvs[ui].y);
                            mapped[ui] = new Vector2(hO.x + u * hS.x, hO.y + v * hS.y);
                        }
                        _holoMesh.uv = mapped;
                    }

                    var mfHolo = holoGo.AddComponent<MeshFilter>();
                    mfHolo.sharedMesh = _holoMesh;
                    _holoRenderer = holoGo.AddComponent<MeshRenderer>();
                    _holoRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    _holoRenderer.receiveShadows = false;

                    Shader hudSh = Shader.Find("Universal Render Pipeline/Unlit")
                                ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                                ?? sh;
                    _holoMat = new Material(hudSh) { name = "Mat_KF21_HUD_Holo" };
                    AssignTex(_holoMat, "_BaseMap", _ladRt, Vector2.one, Vector2.zero);
                    AssignTex(_holoMat, "_MainTex", _ladRt, Vector2.one, Vector2.zero);
                    if (_holoMat.HasProperty("_Surface")) _holoMat.SetFloat("_Surface", 1f);
                    if (_holoMat.HasProperty("_Blend")) _holoMat.SetFloat("_Blend", 0f); // Alpha Blend -> vivid laser-green over bright sunlit sky/mountains!
                    if (_holoMat.HasProperty("_SrcBlend")) _holoMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    if (_holoMat.HasProperty("_DstBlend")) _holoMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    if (_holoMat.HasProperty("_ZWrite")) _holoMat.SetInt("_ZWrite", 0);
                    if (_holoMat.HasProperty("_Cull")) _holoMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                    _holoMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    _holoMat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    _holoMat.renderQueue = 3150;
                    Color initHolo = new Color(1.65f, 2.20f, 1.65f, 0.98f);
                    if (_holoMat.HasProperty("_BaseColor")) _holoMat.SetColor("_BaseColor", initHolo);
                    if (_holoMat.HasProperty("_Color")) _holoMat.SetColor("_Color", initHolo);
                    _holoRenderer.sharedMaterial = _holoMat;
                }
            }

            InitAdaptiveCockpitLighting(ladRenderer.transform);

            _bootActive = true;
            _bootTime = 0f;
            UpdateBootAnimation(0f);
            _ladCam.Render();
            KF21Compat035Plugin.Log?.LogInfo("[KF21LAD] Initialized F-35-Grade Pure-Black OLED 1536x614 KAI LAD (TSD/HUD/FADEC/KF21-SMS + Night Dimmer)!");
        }

        private static Vector2 Px(float x, float yDown) => new Vector2(x - ScreenW * 0.5f, ScreenH * 0.5f - yDown);

        private static Image CreatePanel(RectTransform parent, string name, Vector2 pos, Vector2 size, Color col)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = StudioLayer;
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one;
            var img = go.AddComponent<Image>();
            img.color = col;
            img.raycastTarget = false;
            return img;
        }

        private static TextMeshProUGUI CreateText(RectTransform parent, string name, Vector2 pos, Vector2 size, TMP_FontAsset font, float fSize, Color col, TextAlignmentOptions align, string txt)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = StudioLayer;
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.fontSize = fSize;
            tmp.alignment = align;
            tmp.color = col;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.text = txt;
            tmp.raycastTarget = false;
            return tmp;
        }

        private void BuildProceduralSprites()
        {
            const int S = 64;
            var tDot = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pDot = new Color32[S * S];
            float c = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    byte aDot = (byte)(r <= 0.92f ? 255 : Mathf.Clamp01((1f - r) / 0.08f) * 255);
                    pDot[y * S + x] = new Color32(255, 255, 255, aDot);
                }
            }
            tDot.SetPixels32(pDot); tDot.Apply(false, false);
            _circleSprite = Sprite.Create(tDot, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);

            // Ultra-Sharp Anti-Aliased 512x512 Vector Radar Ring (zero staircase pixelation on 448px giant TSD!)
            const int RG = 512;
            var tRng = new Texture2D(RG, RG, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pRng = new Color32[RG * RG];
            float rcG = (RG - 1) * 0.5f;
            float ringR = rcG - 4.0f;
            const float halfThick = 1.65f;
            for (int y = 0; y < RG; y++)
            {
                float dy = y - rcG;
                for (int x = 0; x < RG; x++)
                {
                    float dx = x - rcG;
                    float d = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - ringR);
                    float a = d <= halfThick ? 1f : Mathf.Clamp01(1f - (d - halfThick) / 1.4f);
                    pRng[y * RG + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tRng.SetPixels32(pRng); tRng.Apply(false, false);
            _ringSprite = Sprite.Create(tRng, new Rect(0, 0, RG, RG), new Vector2(0.5f, 0.5f), 100f);

            // Crisp Sharp-Nosed Missile Silhouette Sprite (48x144: pointed nose cone + body + mid fins + swept tail fins!)
            const int MW = 48, MH = 144;
            var tMsl = new Texture2D(MW, MH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pMsl = new Color32[MW * MH];
            float mcx = (MW - 1) * 0.5f;
            for (int y = 0; y < MH; y++)
            {
                // yTop = 0 at nose tip (top of sprite = y = MH-1 in Texture2D!), yTop = MH-1 at tail exhaust!
                float yt = (MH - 1) - y;
                float halfW = 0f;
                if (yt < 26f)
                    halfW = Mathf.Lerp(0.8f, 5.2f, yt / 26f);                  // sharp conical radar nose!
                else if (yt < 140f)
                    halfW = 5.2f;                                               // sleek missile fuselage
                // Mid-body control fins (yt in 64..82)
                if (yt >= 64f && yt <= 82f)
                    halfW = Mathf.Max(halfW, Mathf.Lerp(5.2f, 13.5f, (yt - 64f) / 14f));
                // Swept tail stabilizer fins (yt in 116..141)
                if (yt >= 116f && yt <= 141f)
                    halfW = Mathf.Max(halfW, Mathf.Lerp(5.2f, 18.5f, Mathf.Clamp01((yt - 116f) / 18f)));

                for (int x = 0; x < MW; x++)
                {
                    float dx = Mathf.Abs(x - mcx);
                    byte a = (byte)(dx <= halfW ? 255 : (dx < halfW + 1.2f ? Mathf.Clamp01((halfW + 1.2f - dx) / 1.2f) * 255 : 0));
                    pMsl[y * MW + x] = new Color32(255, 255, 255, a);
                }
            }
            tMsl.SetPixels32(pMsl); tMsl.Apply(false, false);
            _missileSprite = Sprite.Create(tMsl, new Rect(0, 0, MW, MH), new Vector2(0.5f, 0.5f), 100f);

            // Crisp Aerodynamic 1400L Drop Tank / Pod Capsule Sprite (48x144: pointed ogive nose + wide fuel body + boat tail!)
            var tTnk = new Texture2D(MW, MH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pTnk = new Color32[MW * MH];
            for (int y = 0; y < MH; y++)
            {
                float yt = (MH - 1) - y;
                float halfW = 0f;
                if (yt >= 10f && yt < 46f)
                    halfW = 11.5f * Mathf.Sqrt(Mathf.Clamp01((yt - 10f) / 36f));  // sleek ogive nose
                else if (yt >= 46f && yt <= 110f)
                    halfW = 11.5f;                                                 // wide 1400L fuel body
                else if (yt > 110f && yt <= 138f)
                    halfW = Mathf.Lerp(11.5f, 3.0f, (yt - 110f) / 28f);           // tapered boat-tail
                if (yt >= 122f && yt <= 136f)
                    halfW = Mathf.Max(halfW, Mathf.Lerp(6.0f, 14.0f, (yt - 122f) / 14f)); // small tail finlets
                for (int x = 0; x < MW; x++)
                {
                    float dx = Mathf.Abs(x - mcx);
                    byte a = (byte)(dx <= halfW ? 255 : (dx < halfW + 1.2f ? Mathf.Clamp01((halfW + 1.2f - dx) / 1.2f) * 255 : 0));
                    pTnk[y * MW + x] = new Color32(255, 255, 255, a);
                }
            }
            tTnk.SetPixels32(pTnk); tTnk.Apply(false, false);
            _tankSprite = Sprite.Create(tTnk, new Rect(0, 0, MW, MH), new Vector2(0.5f, 0.5f), 100f);

            // Crisp Anti-Aliased KF-21 Boramae Swept-Delta Planform Wireframe Sprite (256x144)!
            const int PW = 256, PH = 144;
            var tKf = new Texture2D(PW, PH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pKf = new Color32[PW * PH];
            // Right-half polygon vertices in normalized (x>=0, yTop 0=nose..143=tail), mirrored symmetrically!
            Vector2[] polyR = {
                new Vector2(0f,   8f),   // sharp radome tip
                new Vector2(10f,  36f),  // nose chine
                new Vector2(20f,  52f),  // DSI intake cheek
                new Vector2(30f,  60f),  // LERX root
                new Vector2(114f, 94f),  // 40-deg swept trapezoidal wingtip front
                new Vector2(114f, 108f), // wingtip trailing corner
                new Vector2(34f,  104f), // wing trailing root
                new Vector2(56f,  126f), // horizontal stabilizer tip front
                new Vector2(54f,  136f), // horizontal stabilizer tip aft
                new Vector2(22f,  132f), // nozzle outer fairing
                new Vector2(14f,  138f), // right F414 nozzle lip
                new Vector2(4f,   138f), // nozzle inner lip
                new Vector2(0f,   128f), // tail sting center
            };
            float pcx = (PW - 1) * 0.5f;
            for (int y = 0; y < PH; y++)
            {
                float yt = (PH - 1) - y;
                for (int x = 0; x < PW; x++)
                {
                    float ax = Mathf.Abs(x - pcx);
                    Vector2 pt = new Vector2(ax, yt);
                    // Point-in-polygon + minimum distance to outline segments
                    bool inside = false;
                    float minD = 999f;
                    for (int i = 0, j = polyR.Length - 1; i < polyR.Length; j = i++)
                    {
                        Vector2 a = polyR[j], b = polyR[i];
                        if (((a.y > yt) != (b.y > yt)) && (ax < (b.x - a.x) * (yt - a.y) / (b.y - a.y + 1e-5f) + a.x))
                            inside = !inside;
                        Vector2 ab = b - a;
                        float t = Mathf.Clamp01(Vector2.Dot(pt - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
                        float d = Vector2.Distance(pt, a + ab * t);
                        if (d < minD) minD = d;
                    }
                    // Also draw subtle twin canted V-tail spine accents inside aft fuselage
                    float aOut = 0f;
                    if (minD <= 2.2f) aOut = 1.0f;
                    else if (minD < 3.4f) aOut = Mathf.Clamp01((3.4f - minD) / 1.2f);
                    else if (inside) aOut = 0.14f;
                    pKf[y * PW + x] = new Color32(255, 255, 255, (byte)(aOut * 255f));
                }
            }
            tKf.SetPixels32(pKf); tKf.Apply(false, false);
            _kf21PlanformSprite = Sprite.Create(tKf, new Rect(0, 0, PW, PH), new Vector2(0.5f, 0.5f), 100f);

            // Crisp Anti-Aliased Tactical Radar Symbology Sprites (64x64: Hostile Triangle, Friendly Chevron, Hollow Diamond!)
            const int RS = 64;
            var tTri = new Texture2D(RS, RS, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var tChv = new Texture2D(RS, RS, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var tDia = new Texture2D(RS, RS, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pTri = new Color32[RS * RS];
            var pChv = new Color32[RS * RS];
            var pDia = new Color32[RS * RS];
            float rc = (RS - 1) * 0.5f;
            for (int y = 0; y < RS; y++)
            {
                float ny = (y - rc) / rc; // +1 at top, -1 at bottom
                for (int x = 0; x < RS; x++)
                {
                    float nx = Mathf.Abs(x - rc) / rc;
                    // Solid Upward Triangle (Hostile Aircraft)
                    bool inTri = (ny >= -0.78f && ny <= 0.85f && nx <= (0.85f - ny) * 0.52f);
                    pTri[y * RS + x] = new Color32(255, 255, 255, (byte)(inTri ? 255 : 0));

                    // Hollow Upward Chevron / V (Friendly Aircraft)
                    float edgeX = (0.78f - ny) * 0.62f;
                    bool onChv = (ny >= -0.65f && ny <= 0.78f && Mathf.Abs(nx - edgeX) <= 0.22f && nx <= 0.85f);
                    pChv[y * RS + x] = new Color32(255, 255, 255, (byte)(onChv ? 255 : 0));

                    // Hollow Diamond (Waypoint / Hostile SAM / Ship)
                    float manh = nx + Mathf.Abs(ny);
                    bool onDia = (manh <= 0.90f && manh >= 0.60f);
                    pDia[y * RS + x] = new Color32(255, 255, 255, (byte)(onDia ? 255 : 0));
                }
            }
            tTri.SetPixels32(pTri); tTri.Apply(false, false);
            tChv.SetPixels32(pChv); tChv.Apply(false, false);
            tDia.SetPixels32(pDia); tDia.Apply(false, false);
            _triSprite     = Sprite.Create(tTri, new Rect(0, 0, RS, RS), new Vector2(0.5f, 0.5f), 100f);
            _chevronSprite = Sprite.Create(tChv, new Rect(0, 0, RS, RS), new Vector2(0.5f, 0.5f), 100f);
            _diamondSprite = Sprite.Create(tDia, new Rect(0, 0, RS, RS), new Vector2(0.5f, 0.5f), 100f);

            // Procedural Cracked-OLED Glass Overlay Sprite (512x256, thin high-contrast fracture veins!)
            const int CW = 512, CH = 256;
            var tCrk = new Texture2D(CW, CH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pCrk = new Color32[CW * CH];
            var crng = new System.Random(2142);
            void CrkLine(float x0, float y0, float x1, float y1, byte r, byte g, byte b, byte a)
            {
                float dx = x1 - x0, dy = y1 - y0;
                int st = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(dx * dx + dy * dy) * 1.4f));
                for (int s = 0; s <= st; s++)
                {
                    int xx = Mathf.RoundToInt(x0 + dx * (s / (float)st));
                    int yy = Mathf.RoundToInt(y0 + dy * (s / (float)st));
                    if (xx < 0 || xx >= CW || yy < 0 || yy >= CH) continue;
                    int idx = yy * CW + xx;
                    if (a > pCrk[idx].a) pCrk[idx] = new Color32(r, g, b, a);
                }
            }
            void CrkStar(float cx, float cy, float rad, int rays)
            {
                for (int i = 0; i < rays; i++)
                {
                    float ang = (i / (float)rays) * Mathf.PI * 2f + (float)(crng.NextDouble() - 0.5) * 0.25f;
                    float len = rad * (0.45f + (float)crng.NextDouble() * 0.65f);
                    float px0 = cx, py0 = cy;
                    for (int sg = 1; sg <= 5; sg++)
                    {
                        float f = sg / 5f;
                        float jit = (float)(crng.NextDouble() - 0.5) * 0.22f;
                        float px1 = cx + Mathf.Cos(ang + jit) * len * f;
                        float py1 = cy + Mathf.Sin(ang + jit) * len * f;
                        byte a = (byte)Mathf.Lerp(210f, 70f, f);
                        CrkLine(px0, py0, px1, py1, 180, 235, 225, a);
                        px0 = px1; py0 = py1;
                    }
                }
            }
            CrkStar(CW * 0.28f, CH * 0.62f, 118f, 14);
            CrkStar(CW * 0.74f, CH * 0.40f, 102f, 12);
            tCrk.SetPixels32(pCrk); tCrk.Apply(false, false);
            _crackedOledSprite = Sprite.Create(tCrk, new Rect(0, 0, CW, CH), new Vector2(0.5f, 0.5f), 100f);
        }

        private static void EnsureMilBackdropLoaded()
        {
            if (_milBackdropSprite != null) return;
            try
            {
                using (var s = typeof(KF21LadMfdController).Assembly.GetManifestResourceStream("KF21_LAD_MilBackdrop.png"))
                {
                    if (s == null) return;
                    byte[] bytes = new byte[s.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = s.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                    {
                        name = "KF21_LAD_MilBackdrop_1536x614",
                        wrapMode = TextureWrapMode.Clamp,
                        filterMode = FilterMode.Bilinear,
                        hideFlags = HideFlags.HideAndDontSave
                    };
                    if (tex.LoadImage(bytes, true))
                        _milBackdropSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                }
            }
            catch { }
        }

        // =====================================================================
        // TOP MASTER ICAWS STRIP (Y: 0..46 — austere MIL-STD-1787 readout over 2K backdrop!)
        // =====================================================================
        private void BuildTopIcawsRibbon(RectTransform root, TMP_FontAsset font)
        {
            _topIcawsTxt    = CreateText(root, "TopIcaws", Px(124f,  23f), new Vector2(224f, 30f), font, 19f,   ColEmerald, TextAlignmentOptions.Left,   "ICAWS NOM");
            _topEngTxt      = CreateText(root, "TopEngT",  Px(400f,  23f), new Vector2(296f, 28f), font, 16.5f, ColCyan,    TextAlignmentOptions.Center, "FLCS 10G   RCS 0.10   MIL");
            _topTelemTopTxt = CreateText(root, "TopTel1",  Px(795f,  23f), new Vector2(448f, 28f), font, 17.5f, ColEmerald, TextAlignmentOptions.Center, "IAS 000   M 0.00   ALT 00000   +1.0G");
            _topTelemBotTxt = CreateText(root, "TopTel2",  Px(1282f, 23f), new Vector2(468f, 28f), font, 17f,   ColWhite,   TextAlignmentOptions.Right,  "HDG 360   FCR TWS 45K   FLR 72");
        }

        // =====================================================================
        // LEFT HALF (0..768): DCS F-22 / F-35 / F-16 SQUARE B-SCOPE AESA FCR
        //   - True Azimuth (-70..+70) x Range (0..20/45/90km) tactical grid
        //   - Live Velocity Vector Tails on every airborne contact!
        //   - Left Elevation Bar Caret + Bottom Azimuth Scan Caret
        //   - Right Dynamic Launch Zone (DLZ: Rmax / Rne / Tgt Caret / Vc) on Lock!
        // =====================================================================
        private void BuildCol1TsdRadar(RectTransform root, TMP_FontAsset font)
        {
            // Top B-Scope Mode & Target Telemetry Line (Y = 68, directly above grid!)
            _radarHdrTxt = CreateText(root, "C1_Hdr", Px(316f, 68f), new Vector2(440f, 24f), font, 16.5f, ColEmerald, TextAlignmentOptions.Left,  "FCR  TWS  45K  TRK 00");
            _rwrTxt      = CreateText(root, "C1_Rwr", Px(598f, 68f), new Vector2(160f, 24f), font, 16.5f, ColEmerald, TextAlignmentOptions.Right, "RWR CLR");

            // Dynamic Range Scale Labels tucked neatly along left inside edge of B-Scope
            _tsdRingLbl1 = CreateText(root, "BsRng1", Px(BsX0 + 26f, BsY1 - BsH * 0.25f), new Vector2(42f, 16f), font, 12.5f, ColGridDim, TextAlignmentOptions.Left, "11");
            _tsdRingLbl2 = CreateText(root, "BsRng2", Px(BsX0 + 26f, BsY1 - BsH * 0.50f), new Vector2(42f, 16f), font, 12.5f, ColGridDim, TextAlignmentOptions.Left, "23");
            _tsdRingLbl3 = CreateText(root, "BsRng3", Px(BsX0 + 26f, BsY1 - BsH * 0.75f), new Vector2(42f, 16f), font, 12.5f, ColGridDim, TextAlignmentOptions.Left, "34");

            // Bottom Horizontal Azimuth Scan Caret (▲) — pure DCS F-16/F-18 style, NO vertical green curtain!
            var swCaret = CreatePanel(root, "BsScanCaret", Px(BsCx, BsY1 - 4f), new Vector2(12f, 10f), ColEmerald);
            swCaret.sprite = _triSprite;
            _radarSweep = swCaret.rectTransform;

            // Left Elevation Bar Live Caret (▸ pointing right into EL rail X=82)
            var elC = CreatePanel(root, "BsElCaret", Px(72f, 308f), new Vector2(10f, 10f), ColCyan);
            elC.sprite = _triSprite;
            _bscopeElCaretRt = elC.rectTransform;
            _bscopeElCaretRt.localRotation = Quaternion.Euler(0f, 0f, -90f);

            // Right Dynamic Launch Zone (DLZ) Missile Scale Overlay (visible ONLY when a target is locked!)
            var dlzGo = new GameObject("BsDlzOverlay", typeof(RectTransform));
            dlzGo.layer = StudioLayer;
            var dlzRt = dlzGo.GetComponent<RectTransform>();
            dlzRt.SetParent(root, false);
            dlzRt.anchorMin = dlzRt.anchorMax = dlzRt.pivot = new Vector2(0.5f, 0.5f);
            dlzRt.anchoredPosition = Vector2.zero;
            dlzRt.sizeDelta = new Vector2(ScreenW, ScreenH);
            _dlzRootGo = dlzGo;

            // Rmax top horizontal tick + Rne solid No-Escape Zone bracket + live Target Range Caret (◂) + Closure Vc!
            _dlzRmaxTickRt = CreatePanel(dlzRt, "DlzRmax", Px(695f, 160f), new Vector2(18f, 2.4f), ColEmerald).rectTransform;
            var rneBox = CreatePanel(dlzRt, "DlzRne", Px(695f, 340f), new Vector2(12f, 96f), new Color(0.16f, 0.96f, 0.44f, 0.24f));
            AddBorder(rneBox.rectTransform, new Vector2(12f, 96f), ColEmerald, 1.8f);
            _dlzRneBoxRt = rneBox.rectTransform;
            var tgtC = CreatePanel(dlzRt, "DlzTgtC", Px(676f, 300f), new Vector2(11f, 11f), ColAmber);
            tgtC.sprite = _triSprite;
            _dlzTgtCaretRt = tgtC.rectTransform;
            _dlzTgtCaretRt.localRotation = Quaternion.Euler(0f, 0f, +90f);
            _dlzVcTxt = CreateText(dlzRt, "DlzVc", Px(700f, 518f), new Vector2(72f, 18f), font, 12.5f, ColAmber, TextAlignmentOptions.Center, "+000");
            _dlzRootGo.SetActive(false);

            // Locked Target STT Double-Vertical Bracket + Steering Reference Line
            var ll = CreatePanel(root, "LockLine", Px(BsCx, BsY1), new Vector2(1.4f, 40f), new Color(1.00f, 0.72f, 0.16f, 0.42f));
            _lockLineRt = ll.rectTransform; _lockLineRt.pivot = new Vector2(0.5f, 0f); _lockLineRt.anchoredPosition = Px(BsCx, BsY1);
            _lockLineRt.gameObject.SetActive(false);

            var sttGo = new GameObject("SttLockBracket", typeof(RectTransform));
            sttGo.layer = StudioLayer;
            _lockBoxRt = sttGo.GetComponent<RectTransform>();
            _lockBoxRt.SetParent(root, false);
            _lockBoxRt.sizeDelta = new Vector2(28f, 28f);
            CreatePanel(_lockBoxRt, "SttL", new Vector2(-13f, 0f), new Vector2(2.2f, 26f), ColAmber);
            CreatePanel(_lockBoxRt, "SttR", new Vector2(+13f, 0f), new Vector2(2.2f, 26f), ColAmber);
            CreatePanel(_lockBoxRt, "SttT1", new Vector2(-9f, +13f), new Vector2(8f, 2.0f), ColAmber);
            CreatePanel(_lockBoxRt, "SttT2", new Vector2(+9f, +13f), new Vector2(8f, 2.0f), ColAmber);
            CreatePanel(_lockBoxRt, "SttB1", new Vector2(-9f, -13f), new Vector2(8f, 2.0f), ColAmber);
            CreatePanel(_lockBoxRt, "SttB2", new Vector2(+9f, -13f), new Vector2(8f, 2.0f), ColAmber);
            _lockBoxRt.gameObject.SetActive(false);

            // Pre-allocated Zero-GC 40-Contact B-Scope Pool (Symbol + LIVE Velocity Vector Tail + 100m Altitude!)
            for (int i = 0; i < MaxRadarBlips; i++)
            {
                var vel = CreatePanel(root, "BlipVel_" + i, Px(BsCx, BsY1), new Vector2(1.8f, 18f), ColRed);
                vel.rectTransform.pivot = new Vector2(0.5f, 0f);
                vel.gameObject.SetActive(false);
                _blipVelImg[i] = vel;
                _blipVelRt[i]  = vel.rectTransform;

                var b = CreatePanel(root, "Blip_" + i, Px(BsCx, BsY1), new Vector2(14f, 14f), ColRed);
                b.sprite = _triSprite;
                b.gameObject.SetActive(false);
                _blipImg[i] = b;
                _blipRt[i]  = b.rectTransform;

                var altT = CreateText(root, "BlipAlt_" + i, Px(BsCx + 16f, BsY1), new Vector2(36f, 18f), font, 14.5f, ColRed, TextAlignmentOptions.Left, "");
                altT.gameObject.SetActive(false);
                _blipAltTxt[i] = altT;
            }
        }

        // =====================================================================
        // MID-RIGHT (768..1148): 4x LIVE ROTATING F414 ARC DIALS + NOZ + KF-21 FUEL SCHEMATIC
        // =====================================================================
        private void BuildCol3NavSystems(RectTransform root, TMP_FontAsset font)
        {
            (RectTransform needle, Image img, TextMeshProUGUI txt) BuildDial(string tag, float cx, float cy)
            {
                var n = CreatePanel(root, "Needle_" + tag, Px(cx, cy), new Vector2(2.6f, 43f), ColEmerald);
                var rt = n.rectTransform;
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = Px(cx, cy);
                rt.localRotation = Quaternion.Euler(0f, 0f, +120f);
                var tx = CreateText(root, "Val_" + tag, Px(cx, cy + 20f), new Vector2(68f, 22f), font, 17f, ColWhite, TextAlignmentOptions.Center, "00");
                return (rt, n, tx);
            }

            (_dialN1L,  _dialN1LImg,  _dialN1LTxt)  = BuildDial("N1L",  864f,  150f);
            (_dialN1R,  _dialN1RImg,  _dialN1RTxt)  = BuildDial("N1R",  1052f, 150f);
            (_dialEgtL, _dialEgtLImg, _dialEgtLTxt) = BuildDial("EGTL", 864f,  278f);
            (_dialEgtR, _dialEgtRImg, _dialEgtRTxt) = BuildDial("EGTR", 1052f, 278f);

            // Vertical Center NOZ L / R Bars inside backdrop frames (X=947 & 969, bottom Y=230, height 106)
            _nozImgL = CreatePanel(root, "NozFillL", Px(947f, 230f), new Vector2(10f, 60f), ColEmerald);
            _nozBarL = _nozImgL.rectTransform; _nozBarL.pivot = new Vector2(0.5f, 0f); _nozBarL.anchoredPosition = Px(947f, 230f);
            _nozImgR = CreatePanel(root, "NozFillR", Px(969f, 230f), new Vector2(10f, 60f), ColEmerald);
            _nozBarR = _nozImgR.rectTransform; _nozBarR.pivot = new Vector2(0.5f, 0f); _nozBarR.anchoredPosition = Px(969f, 230f);

            _hydTxt = CreateText(root, "HydVal", Px(958f, 290f), new Vector2(66f, 20f), font, 13.5f, ColEmerald, TextAlignmentOptions.Center, "4000");

            // Authentic Real KF-21 Silhouette Live Fuel Cell Fills & Readouts (matches backdrop center X=958, Y=446!)
            _intFuelImg = CreatePanel(root, "FuelCellInt", Px(958f, 482f), new Vector2(24f, 62f), new Color(0.14f, 0.85f, 0.42f, 0.46f));
            _intFuelBar = _intFuelImg.rectTransform; _intFuelBar.pivot = new Vector2(0.5f, 0f); _intFuelBar.anchoredPosition = Px(958f, 482f);
            _intFuelTxt = CreateText(root, "FuelIntTxt", Px(958f, 451f), new Vector2(68f, 24f), font, 15.5f, ColWhite, TextAlignmentOptions.Center, "5904");

            _extFuelImgL = CreatePanel(root, "FuelCellExtL", Px(886f, 484f), new Vector2(12f, 38f), new Color(0.14f, 0.82f, 0.96f, 0.46f));
            _extFuelBarL = _extFuelImgL.rectTransform; _extFuelBarL.pivot = new Vector2(0.5f, 0f); _extFuelBarL.anchoredPosition = Px(886f, 484f);
            _extFuelLTxt = CreateText(root, "FuelExtLTxt", Px(834f, 464f), new Vector2(68f, 20f), font, 14.5f, ColCyan, TextAlignmentOptions.Center, "---");

            _extFuelImgR = CreatePanel(root, "FuelCellExtR", Px(1030f, 484f), new Vector2(12f, 38f), new Color(0.14f, 0.82f, 0.96f, 0.46f));
            _extFuelBarR = _extFuelImgR.rectTransform; _extFuelBarR.pivot = new Vector2(0.5f, 0f); _extFuelBarR.anchoredPosition = Px(1030f, 484f);
            _extFuelRTxt = CreateText(root, "FuelExtRTxt", Px(1082f, 464f), new Vector2(68f, 20f), font, 14.5f, ColCyan, TextAlignmentOptions.Center, "---");

            _totalFuelTxt = CreateText(root, "FuelTotTxt", Px(1066f, 382f), new Vector2(138f, 22f), font, 16f, ColEmerald, TextAlignmentOptions.Right, "TOT 5904");

            // Bottom 5 Discrete Military Annunciators (Y = 552)
            _pillGear = CreateText(root, "P_Gear", Px(814f,  552f), new Vector2(66f, 22f), font, 14.5f, ColEmerald, TextAlignmentOptions.Center, "GEAR");
            _pillFlap = CreateText(root, "P_Flap", Px(886f,  552f), new Vector2(66f, 22f), font, 14.5f, ColSlate,   TextAlignmentOptions.Center, "FL00");
            _pillBrk  = CreateText(root, "P_Brk",  Px(958f,  552f), new Vector2(66f, 22f), font, 14.5f, ColSlate,   TextAlignmentOptions.Center, "BRK");
            _pillHook = CreateText(root, "P_Hook", Px(1030f, 552f), new Vector2(66f, 22f), font, 14.5f, ColSlate,   TextAlignmentOptions.Center, "HOOK");
            _pillAb   = CreateText(root, "P_Ab",   Px(1102f, 552f), new Vector2(66f, 22f), font, 14.5f, ColEmerald, TextAlignmentOptions.Center, "MIL");
        }

        // =====================================================================
        // FAR-RIGHT (1148..1536): PURE WIREFRAME MIL-STD 12-STATION SMS
        // =====================================================================
        private void BuildCol4SmsSilhouette(RectTransform root, TMP_FontAsset font)
        {
            _smsArmBadgeTxt = CreateText(root, "C4_Arm", Px(1442f, 64f), new Vector2(92f, 26f), font, 19f, ColAmber, TextAlignmentOptions.Right, "ARM");

            // 12 Symmetrical Vector Ordnance Silhouettes hanging directly from backdrop wing/belly ticks!
            float[] mx = {
                1174f, 1199f, 1225f, 1253f,
                1283f, 1307f, 1331f, 1355f,
                1385f, 1413f, 1439f, 1464f
            };
            for (int i = 0; i < 12; i++)
            {
                bool isBelly = (i >= 4 && i <= 7);
                bool isRoot  = (i == 3 || i == 8);
                float mh = isBelly ? 78f : (isRoot ? 76f : 64f);
                float mw = isRoot ? 28f : 22f;
                float topY = isBelly ? 150f : (isRoot ? 154f : (i == 2 || i == 9 ? 164f : (i == 1 || i == 10 ? 173f : 182f)));
                var ico = CreatePanel(root, "MslIco_" + i, Px(mx[i], topY + mh * 0.5f), new Vector2(mw, mh), ColEmerald);
                ico.sprite = _missileSprite;
                _smsMslIcon[i] = ico;
            }

            // Selected Weapon Clean Double-Rule Box (X=1316, Y=274)
            var selBox = CreatePanel(root, "SmsSelBox", Px(1316f, 274f), new Vector2(304f, 34f), new Color(0.01f, 0.02f, 0.02f, 1f));
            AddBorder(selBox.rectTransform, new Vector2(304f, 34f), ColEmerald, 1.6f);
            _smsSelTxt = CreateText(root, "SmsSelT", Px(1316f, 274f), new Vector2(292f, 28f), font, 17f, ColAmber, TextAlignmentOptions.Center, "M61A2  [750]");

            // Clean 2x3 Military Hardpoint Inventory Matrix (Y = 326..414, crisp column separation!)
            for (int i = 0; i < 6; i++)
            {
                float colX = (i < 3) ? 1236f : 1404f;
                float rowY = 330f + (i % 3) * 34f;
                _smsMiniRows[i] = CreateText(root, "SmsR_" + i, Px(colX, rowY), new Vector2(154f, 24f), font, 13.5f, ColEmerald, TextAlignmentOptions.Left, $"0{i} ---");
            }

            // Bottom Left CMDS & Bottom Right STORES Frames (inside backdrop boxes!)
            _smsCmTxt  = CreateText(root, "SmsCmT",  Px(1239f, 516f), new Vector2(134f, 68f), font, 16f, ColEmerald, TextAlignmentOptions.Center, "FLR 72/72\nECM RDY");
            _smsCmTxt.textWrappingMode = TextWrappingModes.Normal;

            _smsBayTxt = CreateText(root, "SmsBay",  Px(1400f, 516f), new Vector2(136f, 68f), font, 15f, ColEmerald, TextAlignmentOptions.Center, "BAY SEMI-R\nGUN 750\nHOOK UP");
            _smsBayTxt.textWrappingMode = TextWrappingModes.Normal;
        }

        private void EmbedOpticsInCols12(RectTransform root, TMP_FontAsset font)
        {
            // Clean PiP bezel covering Columns 1-2 (X = 4..764, Y = 68..562 -> size 760x494) ONLY when TargetCam/LandingCam is active!
            var pipBg = CreatePanel(root, "KF21_OpticsPiP_Frame", Px(384f, 315f), new Vector2(760f, 494f), new Color(0.005f, 0.012f, 0.016f, 0.99f));
            _pipFrameGo = pipBg.gameObject;
            var pipRt = pipBg.rectTransform;
            AddBorder(pipRt, new Vector2(760f, 494f), ColAmber, 2.5f);
            CreateText(pipRt, "PipTag", new Vector2(0f, +232f), new Vector2(732f, 24f), font, 15.5f, ColAmber, TextAlignmentOptions.Left, "EOTS // OPTICAL FEED [TSD+HUD OVERLAY]");

            void FitCam(GameObject camObj)
            {
                if (camObj == null) return;
                var rt = camObj.GetComponent<RectTransform>();
                if (rt == null) return;
                rt.SetParent(root, false);
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Px(384f, 326f);
                rt.localRotation = Quaternion.identity;
                float fit = Mathf.Min(744f / Mathf.Max(10f, rt.sizeDelta.x), 458f / Mathf.Max(10f, rt.sizeDelta.y));
                rt.localScale = Vector3.one * fit;
                rt.SetAsLastSibling();
            }
            FitCam(_targetCamGo);
            FitCam(_landingCamGo);
            _pipFrameGo.SetActive(false);
        }

        // =====================================================================
        // LAD DAMAGE / LOSS-OF-CONTROL GLITCH & CRACKED-OLED OVERLAY
        // =====================================================================
        private void BuildLadFaultOverlay(RectTransform root, TMP_FontAsset font)
        {
            var fGo = new GameObject("KF21_LadFaultOverlay", typeof(RectTransform));
            fGo.layer = StudioLayer;
            var fRt = fGo.GetComponent<RectTransform>();
            fRt.SetParent(root, false);
            fRt.anchorMin = fRt.anchorMax = fRt.pivot = new Vector2(0.5f, 0.5f);
            fRt.anchoredPosition = Vector2.zero;
            fRt.sizeDelta = new Vector2(ScreenW, ScreenH);
            _ladFaultRoot = fGo;

            // Cracked OLED Glass Spiderweb Layer (alpha fades in on severe cockpit/airframe damage!)
            _ladCrackImg = CreatePanel(fRt, "LadCrackImg", Vector2.zero, new Vector2(ScreenW, ScreenH), new Color(1f, 1f, 1f, 0f));
            _ladCrackImg.sprite = _crackedOledSprite;

            // Horizontal Digital Signal Tear / Scanline Glitch Bar
            _ladTearImg = CreatePanel(fRt, "LadTearBar", new Vector2(0f, 0f), new Vector2(ScreenW, 18f), new Color(0.20f, 0.96f, 0.72f, 0.28f));
            _ladTearBar = _ladTearImg.rectTransform;
            _ladTearBar.gameObject.SetActive(false);

            // High-Contrast Centered STALL / SPIN / FLCS-FAIL Warning Banner
            _ladWarnBoxBg = CreatePanel(fRt, "LadWarnBox", Px(768f, 304f), new Vector2(680f, 92f), new Color(0.08f, 0.01f, 0.01f, 0.90f));
            _ladWarnBox = _ladWarnBoxBg.gameObject;
            AddBorder(_ladWarnBoxBg.rectTransform, new Vector2(680f, 92f), ColRed, 3.5f);
            _ladWarnTxt = CreateText(_ladWarnBoxBg.rectTransform, "LadWarnTxt", Vector2.zero, new Vector2(656f, 78f), font, 30f, ColRed, TextAlignmentOptions.Center, "STALL // PUSH NOSE");
            _ladWarnBox.SetActive(false);

            // Pure-Black Voltage-Drop Brownout Veil (synced with Plan B PhysicalHUDRoot blink!)
            _ladBrownoutVeil = CreatePanel(fRt, "LadBrownoutVeil", Vector2.zero, new Vector2(ScreenW, ScreenH), new Color(0f, 0f, 0f, 0f));
            _ladBrownoutVeil.gameObject.SetActive(false);

            _ladFaultRoot.SetActive(false);
        }

        // =====================================================================
        // PLAN B: KF-21 SELF-CONTAINED DISPLAY-ONLY HOLOGRAPHIC HUD COMBINER (512x384!)
        //   Every single flight & combat readout cleanly zoned strictly INSIDE the
        //   physical HUD glass pane — ZERO floating gauges outside the glass!
        // =====================================================================
        private void BuildHoloHudPanel(RectTransform holoRoot, TMP_FontAsset font)
        {
            _holoRootRt = holoRoot;
            // Vivid Saturated Fighter-HUD Laser Emerald & Cyan (alpha-blended so daylight over bright mountains stays razor sharp!)
            Color hudG    = new Color(0.06f, 1.00f, 0.30f, 1.00f);
            Color hudGDim = new Color(0.06f, 0.92f, 0.28f, 0.86f);
            Color hudC    = new Color(0.10f, 0.94f, 1.00f, 1.00f);

            // 1. TOP ZONE (y = +116..+100 — sits cleanly BELOW the center rearview mirror!): Heading Tape ONLY!
            _holoHdgTxt = CreateText(holoRoot, "H_HdgT", new Vector2(0f, +116f), new Vector2(224f, 20f), font, 15.5f, hudG, TextAlignmentOptions.Center, "350  |  360  |  010");
            CreatePanel(holoRoot, "H_HdgRule", new Vector2(0f, +104f), new Vector2(194f, 1.8f), hudGDim);
            CreatePanel(holoRoot, "H_Lubber",  new Vector2(0f, +100f), new Vector2(2.0f, 7f),   hudG);

            // 2. CENTER ZONE (208x160 clipped inside glass): Ultra-Fine KF-21 Pitch Ladder + Outer Horizon Wings!
            //    Central 58% (x = -56..+56) is 100% OPEN so runway, velocity vector (-o-) & aiming reticles stay spotless!
            var pitchClip = CreatePanel(holoRoot, "H_PitchClip", new Vector2(0f, -12f), new Vector2(208f, 156f), Color.clear).rectTransform;
            pitchClip.GetComponent<Image>().enabled = false;
            pitchClip.gameObject.AddComponent<RectMask2D>();
            var pGo = new GameObject("H_PitchPivot", typeof(RectTransform));
            pGo.layer = StudioLayer;
            _holoPitchRt = pGo.GetComponent<RectTransform>();
            _holoPitchRt.SetParent(pitchClip, false);
            _holoPitchRt.anchorMin = _holoPitchRt.anchorMax = _holoPitchRt.pivot = new Vector2(0.5f, 0.5f);
            _holoPitchRt.anchoredPosition = Vector2.zero;
            _holoPitchRt.sizeDelta = new Vector2(260f, 600f);

            // Minimalist outer-only 0-deg horizon wings (x = ±58..±96)
            CreatePanel(_holoPitchRt, "H_HorL",  new Vector2(-77f, 0f),  new Vector2(38f, 1.8f), hudGDim);
            CreatePanel(_holoPitchRt, "H_HorR",  new Vector2(+77f, 0f),  new Vector2(38f, 1.8f), hudGDim);
            CreatePanel(_holoPitchRt, "H_HorTL", new Vector2(-58f, -3f), new Vector2(1.8f, 6f),  hudGDim);
            CreatePanel(_holoPitchRt, "H_HorTR", new Vector2(+58f, -3f), new Vector2(1.8f, 6f),  hudGDim);
            // Crisp ±5..±40 deg pitch rungs (1.6px thin, solid above / 2-dash below!)
            for (int deg = -40; deg <= 40; deg += 5)
            {
                if (deg == 0) continue;
                float py = deg * 4.5f;
                bool major = (Mathf.Abs(deg) % 10 == 0);
                float w = major ? 26f : 16f;
                float cxRung = 56f + w * 0.5f;
                Color rc = new Color(0.06f, 0.96f, 0.30f, major ? 0.88f : 0.68f);
                if (deg > 0)
                {
                    CreatePanel(_holoPitchRt, "HPL_" + deg, new Vector2(-cxRung, py), new Vector2(w, 1.6f), rc);
                    CreatePanel(_holoPitchRt, "HPR_" + deg, new Vector2(+cxRung, py), new Vector2(w, 1.6f), rc);
                    CreatePanel(_holoPitchRt, "HPTL_" + deg, new Vector2(-56f, py - 3f), new Vector2(1.6f, 5f), rc);
                    CreatePanel(_holoPitchRt, "HPTR_" + deg, new Vector2(+56f, py - 3f), new Vector2(1.6f, 5f), rc);
                }
                else
                {
                    float sw = (w - 4f) * 0.5f;
                    CreatePanel(_holoPitchRt, "HPL1_" + deg, new Vector2(-56f - sw * 0.5f, py), new Vector2(sw, 1.6f), rc);
                    CreatePanel(_holoPitchRt, "HPL2_" + deg, new Vector2(-56f - sw * 1.5f - 4f, py), new Vector2(sw, 1.6f), rc);
                    CreatePanel(_holoPitchRt, "HPR1_" + deg, new Vector2(+56f + sw * 0.5f, py), new Vector2(sw, 1.6f), rc);
                    CreatePanel(_holoPitchRt, "HPR2_" + deg, new Vector2(+56f + sw * 1.5f + 4f, py), new Vector2(sw, 1.6f), rc);
                    CreatePanel(_holoPitchRt, "HPTL_" + deg, new Vector2(-56f, py + 3f), new Vector2(1.6f, 5f), rc);
                    CreatePanel(_holoPitchRt, "HPTR_" + deg, new Vector2(+56f, py + 3f), new Vector2(1.6f, 5f), rc);
                }
                if (major)
                {
                    string num = Mathf.Abs(deg).ToString();
                    CreateText(_holoPitchRt, "HPNL_" + deg, new Vector2(-95f, py), new Vector2(24f, 14f), font, 10.5f, rc, TextAlignmentOptions.Right, num);
                    CreateText(_holoPitchRt, "HPNR_" + deg, new Vector2(+95f, py), new Vector2(24f, 14f), font, 10.5f, rc, TextAlignmentOptions.Left,  num);
                }
            }

            // 3. LEFT FLIGHT DATA COLUMN (x = -214..-126, strictly inside glass!): IAS Box + Mach/AoA/G/PeakG + Fuel Bar!
            var iasBox = CreatePanel(holoRoot, "H_IasBox", new Vector2(-170f, +46f), new Vector2(84f, 28f), Color.clear);
            iasBox.enabled = false;
            AddBorder(iasBox.rectTransform, new Vector2(84f, 28f), hudG, 2.0f);
            _holoIasTxt = CreateText(iasBox.rectTransform, "H_IasT", Vector2.zero, new Vector2(78f, 24f), font, 17f, hudG, TextAlignmentOptions.Center, "000");
            CreateText(holoRoot, "H_IasLbl", new Vector2(-170f, +68f), new Vector2(84f, 15f), font, 10.5f, hudGDim, TextAlignmentOptions.Center, "IAS KMH");

            _holoLeftStackTxt = CreateText(holoRoot, "H_LStack", new Vector2(-168f, -12f), new Vector2(90f, 80f), font, 12.5f, hudG, TextAlignmentOptions.TopLeft, "M  0.00\nA  +0.0\nG  +1.0\nPK +1.0");
            _holoLeftStackTxt.textWrappingMode = TextWrappingModes.Normal;

            _holoFuelTxt = CreateText(holoRoot, "H_FuelT", new Vector2(-168f, -72f), new Vector2(90f, 17f), font, 12f, hudG, TextAlignmentOptions.Left, "FUEL 100%");
            var fBg = CreatePanel(holoRoot, "H_FuelBg", new Vector2(-170f, -88f), new Vector2(82f, 8f), new Color(0.02f, 0.12f, 0.05f, 0.45f));
            AddBorder(fBg.rectTransform, new Vector2(82f, 8f), hudGDim, 1.2f);
            _holoFuelImg = CreatePanel(holoRoot, "H_FuelF", new Vector2(-210f, -88f), new Vector2(80f, 5f), hudG);
            _holoFuelBar = _holoFuelImg.rectTransform;
            _holoFuelBar.pivot = new Vector2(0f, 0.5f);
            _holoFuelBar.anchoredPosition = new Vector2(-210f, -88f);

            // Carrier / Approach 3-State AoA Indexer (Inner-Left x=-112 — ONLY visible when gear down / landingMode!)
            var aoaGo = new GameObject("H_AoaIndexer", typeof(RectTransform));
            aoaGo.layer = StudioLayer;
            var aoaRt = aoaGo.GetComponent<RectTransform>();
            aoaRt.SetParent(holoRoot, false);
            aoaRt.anchorMin = aoaRt.anchorMax = aoaRt.pivot = new Vector2(0.5f, 0.5f);
            aoaRt.anchoredPosition = new Vector2(-112f, +6f);
            aoaRt.sizeDelta = new Vector2(28f, 76f);
            // Carrier / Approach 3-State AoA Indexer (Navy/Fighter standard: Top v = SLOW/high AoA, Mid O = ON-SPEED, Bot ^ = FAST/low AoA)
            _holoAoaRoot = aoaGo;
            _holoAoaSlow = CreateText(aoaRt, "AoaS", new Vector2(0f, +24f), new Vector2(26f, 22f), font, 18f, ColRed,     TextAlignmentOptions.Center, "v");
            _holoAoaOn   = CreateText(aoaRt, "AoaO", new Vector2(0f,   0f), new Vector2(26f, 22f), font, 18f, ColEmerald, TextAlignmentOptions.Center, "O");
            _holoAoaFast = CreateText(aoaRt, "AoaF", new Vector2(0f, -24f), new Vector2(26f, 22f), font, 18f, ColAmber,   TextAlignmentOptions.Center, "^");
            _holoAoaRoot.SetActive(false);

            // 4. RIGHT FLIGHT DATA COLUMN (x = +126..+214, strictly inside glass!): ALT Box + RALT/VSI/THR/GEAR + CMDS!
            var altBox = CreatePanel(holoRoot, "H_AltBox", new Vector2(+170f, +46f), new Vector2(86f, 28f), Color.clear);
            altBox.enabled = false;
            AddBorder(altBox.rectTransform, new Vector2(86f, 28f), hudG, 2.0f);
            _holoAltTxt = CreateText(altBox.rectTransform, "H_AltT", Vector2.zero, new Vector2(80f, 24f), font, 16.5f, hudG, TextAlignmentOptions.Center, "0M");
            CreateText(holoRoot, "H_AltLbl", new Vector2(+170f, +68f), new Vector2(86f, 15f), font, 10.5f, hudGDim, TextAlignmentOptions.Center, "ALT BARO");

            _holoRightStackTxt = CreateText(holoRoot, "H_RStack", new Vector2(+168f, -12f), new Vector2(90f, 80f), font, 12.5f, hudG, TextAlignmentOptions.TopRight, "R  000M\nVS +00\nTH 00%\nGR DN");
            _holoRightStackTxt.textWrappingMode = TextWrappingModes.Normal;

            _holoCmTxt = CreateText(holoRoot, "H_CmT", new Vector2(+168f, -78f), new Vector2(90f, 30f), font, 12f, hudC, TextAlignmentOptions.Right, "FLR 48\nECM RDY");
            _holoCmTxt.textWrappingMode = TextWrappingModes.Normal;

            // 5. BOTTOM ZONE (y = -142, neatly above bottom metal lip!): FLCS/Mode & AESA/Weapon+Ammo!
            _holoBotL = CreateText(holoRoot, "H_BotL", new Vector2(-124f, -142f), new Vector2(186f, 36f), font, 12.2f, hudG, TextAlignmentOptions.BottomLeft, "FLCS 10G  |  MIL DRY\nHOOK UP   |  BRK OFF");
            _holoBotL.textWrappingMode = TextWrappingModes.Normal;

            _holoBotR = CreateText(holoRoot, "H_BotR", new Vector2(+124f, -142f), new Vector2(186f, 36f), font, 12.2f, hudG, TextAlignmentOptions.BottomRight, "AESA 45K  |  RCS 0.1\nWPN SAFE");
            _holoBotR.textWrappingMode = TextWrappingModes.Normal;

            // 6. CENTER EMERGENCY BANNER + ICONIC F-16/F-35/KF-21 GCAS BREAK-X (╲╱) (100% hidden in normal flight!)
            var bxGo = new GameObject("H_BreakX", typeof(RectTransform));
            bxGo.layer = StudioLayer;
            var bxRt = bxGo.GetComponent<RectTransform>();
            bxRt.SetParent(holoRoot, false);
            bxRt.anchorMin = bxRt.anchorMax = bxRt.pivot = new Vector2(0.5f, 0.5f);
            bxRt.anchoredPosition = new Vector2(0f, -8f);
            bxRt.sizeDelta = new Vector2(160f, 120f);
            var bx1 = CreatePanel(bxRt, "BX_1", Vector2.zero, new Vector2(150f, 3.2f), ColRed).rectTransform;
            bx1.localRotation = Quaternion.Euler(0f, 0f, +36f);
            var bx2 = CreatePanel(bxRt, "BX_2", Vector2.zero, new Vector2(150f, 3.2f), ColRed).rectTransform;
            bx2.localRotation = Quaternion.Euler(0f, 0f, -36f);
            _holoBreakXRoot = bxGo;
            _holoBreakXRoot.SetActive(false);

            var aBox = CreatePanel(holoRoot, "H_AlertBox", new Vector2(0f, +46f), new Vector2(252f, 34f), new Color(0.06f, 0.01f, 0.01f, 0.55f));
            _holoAlertBox = aBox.gameObject;
            _holoAlertBorder = CreatePanel(aBox.rectTransform, "H_AB_T", new Vector2(0f, +16f), new Vector2(252f, 2.0f), ColRed);
            CreatePanel(aBox.rectTransform, "H_AB_B", new Vector2(0f, -16f), new Vector2(252f, 2.0f), ColRed);
            _holoAlertTxt = CreateText(aBox.rectTransform, "H_AlertT", Vector2.zero, new Vector2(244f, 28f), font, 18.5f, ColRed, TextAlignmentOptions.Center, "<<< MISSILE >>>");
            _holoAlertBox.SetActive(false);

            // Bold every HUD glass text element so laser-green digits stay razor-sharp against bright sunlit terrain/clouds!
            foreach (var t in holoRoot.GetComponentsInChildren<TextMeshProUGUI>(true))
                t.fontStyle = FontStyles.Bold;
        }

        // =====================================================================
        // 3.5s UNBROKEN WIDESCREEN 1536x614 KAI KF-21 "BORAMAE" BOOT SEQUENCE
        // =====================================================================
        private void BuildWidescreenBootOverlay(RectTransform root, TMP_FontAsset font)
        {
            var bg = CreatePanel(root, "KF21_FullBootOverlay", Vector2.zero, new Vector2(ScreenW, ScreenH), new Color(0.003f, 0.008f, 0.012f, 0.996f));
            var rt = bg.rectTransform;
            rt.SetAsLastSibling();
            _bootCg = bg.gameObject.AddComponent<CanvasGroup>();
            _bootCg.alpha = 1f;

            CreatePanel(rt, "BT_T", Px(768f, 10f),  new Vector2(1516f, 2.5f), ColEmerald);
            CreatePanel(rt, "BT_B", Px(768f, 604f), new Vector2(1516f, 2.5f), ColEmerald);
            _bootScanLine = CreatePanel(rt, "BT_Scan", Px(768f, 40f), new Vector2(1516f, 3.5f), new Color(0.18f, 0.96f, 0.46f, 0.80f)).rectTransform;

            var eL = CreatePanel(rt, "EL", Px(724f, 165f), new Vector2(110f, 5f), ColEmerald).rectTransform; eL.localRotation = Quaternion.Euler(0, 0, +34f);
            var eR = CreatePanel(rt, "ER", Px(812f, 165f), new Vector2(110f, 5f), ColEmerald).rectTransform; eR.localRotation = Quaternion.Euler(0, 0, -34f);
            var eL2 = CreatePanel(rt, "EL2", Px(736f, 200f), new Vector2(74f, 3.5f), ColCyan).rectTransform; eL2.localRotation = Quaternion.Euler(0, 0, +34f);
            var eR2 = CreatePanel(rt, "ER2", Px(800f, 200f), new Vector2(74f, 3.5f), ColCyan).rectTransform; eR2.localRotation = Quaternion.Euler(0, 0, -34f);
            CreatePanel(rt, "ESp", Px(768f, 182f), new Vector2(4.5f, 82f), ColEmerald);

            _bootPowerLine = CreatePanel(rt, "BPwr", Px(768f, 260f), new Vector2(8f, 3f), ColEmerald).rectTransform;
            _bootTitle = CreateText(rt, "BTitle", Px(768f, 306f), new Vector2(560f, 52f), font, 38f, ColEmerald, TextAlignmentOptions.Center, "K A I   K F - 2 1   B O R A M A E");
            CreateText(rt, "BSub", Px(768f, 352f), new Vector2(560f, 32f), font, 19f, ColCyan, TextAlignmentOptions.Center, "BLOCK 1  //  OLED PANORAMIC LAD OS v6.0");

            CreatePanel(rt, "BProgBg", Px(768f, 412f), new Vector2(480f, 16f), new Color(0.03f, 0.10f, 0.06f, 1f));
            var pf = CreatePanel(rt, "BProgF", Px(528f, 412f), new Vector2(0f, 12f), ColEmerald);
            _bootProgFill = pf.rectTransform; _bootProgFill.pivot = new Vector2(0f, 0.5f); _bootProgFill.anchoredPosition = Px(528f, 412f);
            _bootPct = CreateText(rt, "BPct", Px(768f, 448f), new Vector2(520f, 32f), font, 19f, ColEmerald, TextAlignmentOptions.Center, "INITIALIZING AVIONICS BUS ... 0%");

            CreateText(rt, "BL_H", Px(236f, 82f), new Vector2(420f, 32f), font, 20f, ColCyan, TextAlignmentOptions.Left, ">> SENSORS & SMS STORES BUS");
            _bootPostL = CreateText(rt, "BL_B", Px(236f, 290f), new Vector2(420f, 350f), font, 17f, ColEmerald, TextAlignmentOptions.TopLeft, "");
            _bootPostL.textWrappingMode = TextWrappingModes.Normal;

            CreateText(rt, "BR_H", Px(1300f, 82f), new Vector2(420f, 32f), font, 20f, ColCyan, TextAlignmentOptions.Left, ">> F414 FADEC & 10G FBW BUS");
            _bootPostR = CreateText(rt, "BR_B", Px(1300f, 260f), new Vector2(420f, 300f), font, 17f, ColEmerald, TextAlignmentOptions.TopLeft, "");
            _bootPostR.textWrappingMode = TextWrappingModes.Normal;

            CreateText(rt, "BR_CalH", Px(1300f, 454f), new Vector2(420f, 26f), font, 16f, ColAmber, TextAlignmentOptions.Left, "CON-DI NOZZLE ACTUATOR SWEEP:");
            CreatePanel(rt, "BR_CalBg", Px(1300f, 488f), new Vector2(420f, 14f), new Color(0.03f, 0.10f, 0.06f, 1f));
            var cf = CreatePanel(rt, "BR_CalF", Px(1090f, 488f), new Vector2(20f, 10f), ColAmber);
            _bootCalFill = cf.rectTransform; _bootCalFill.pivot = new Vector2(0f, 0.5f); _bootCalFill.anchoredPosition = Px(1090f, 488f);
        }

        private void UpdateBootAnimation(float t)
        {
            float p = Mathf.Clamp01(t / BootDuration);
            if (_bootScanLine != null) _bootScanLine.anchoredPosition = Px(768f, Mathf.Lerp(24f, 590f, (t * 1.15f) % 1f));
            if (_bootPowerLine != null) _bootPowerLine.sizeDelta = new Vector2(Mathf.SmoothStep(8f, 1480f, Mathf.Clamp01(t / 0.52f)), 3f);

            float prog = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 2.55f, t));
            if (_bootProgFill != null) _bootProgFill.sizeDelta = new Vector2(480f * prog, 12f);

            if (_bootCalFill != null)
            {
                float cal = t < 1.65f ? Mathf.SmoothStep(0.08f, 1.0f, Mathf.InverseLerp(0.45f, 1.65f, t))
                                      : Mathf.Lerp(1.0f, 0.78f, Mathf.InverseLerp(1.65f, 2.55f, t));
                _bootCalFill.sizeDelta = new Vector2(420f * Mathf.Clamp01(cal), 10f);
            }

            int steps = Mathf.Clamp(Mathf.FloorToInt((t - 0.35f) / 0.33f), 0, 6);
            if (_bootPostL != null)
            {
                string tk = (_dropTank != null && _dropTank.AttachedTankCount > 0) ? "[ ARMED ]" : "[ CLEAN ]";
                string[] linesL = {
                    "> HANWHA AESA 90KM ..... [  OK  ]",
                    "> EOTS OPTICS PIP ...... [ SYNC ]",
                    "> CONFORMAL BELLY x4 ... [  RDY ]",
                    "> STEALTH PYLONS x8 .... [ LOCK ]",
                    "> 1400L EXT FUEL BUS ... " + tk,
                    "> M61A2 20MM VULCAN .... [  OK  ]"
                };
                _sb.Clear();
                for (int i = 0; i < steps; i++) _sb.AppendLine(linesL[i]);
                if (steps < 6 && t > 0.30f) _sb.Append("> SCANNING DATA BUS...");
                _bootPostL.text = _sb.ToString();
            }
            if (_bootPostR != null)
            {
                string[] linesR = {
                    "> GE F414-400K ENG L ... [  OK  ]",
                    "> GE F414-400K ENG R ... [  OK  ]",
                    "> CON-DI NOZZLE IRIS ... [  CAL ]",
                    "> 10G DIGITAL FLCS ..... [  ONL ]",
                    "> NAVAL TAILHOOK ....... " + (_tailHook != null ? "[  RDY ]" : "[ NONE ]"),
                    "> OLED NIGHT DIMMER .... [ AUTO ]"
                };
                _sb.Clear();
                for (int i = 0; i < steps; i++) _sb.AppendLine(linesR[i]);
                if (steps < 6 && t > 0.30f) _sb.Append("> CALIBRATING FADEC...");
                _bootPostR.text = _sb.ToString();
            }

            if (_bootPct != null)
            {
                if (t < 2.55f) { _bootPct.color = ColCyan; _bootPct.text = $"SYSTEM POST ... {Mathf.RoundToInt(prog * 100f)}%"; }
                else { _bootPct.color = ColEmerald; _bootPct.text = "ALL SYSTEMS NOMINAL  —  BORAMAE READY"; if (_bootTitle != null) _bootTitle.color = ColEmerald; }
            }

            float alpha = t < 2.75f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2.75f, BootDuration, t));
            if (_bootCg != null) _bootCg.alpha = alpha;

            if (p >= 1f)
            {
                _bootActive = false;
                if (_bootCg != null) _bootCg.gameObject.SetActive(false);
            }
        }

        // =====================================================================
        // PERFORMANCE-OPTIMIZED DAY/NIGHT ADAPTIVE COCKPIT LIGHTING & NIGHT DIMMER
        //   Covers EVERY backlit panel, LED, StickRing, Led030 & Rearview Mirrors!
        // =====================================================================
        private void InitAdaptiveCockpitLighting(Transform ladT)
        {
            if (_aircraft == null) return;
            var allMrs = new List<MeshRenderer>(_aircraft.GetComponentsInChildren<MeshRenderer>(true));
            if (_aircraft.partLookup != null)
            {
                for (int p = 0; p < _aircraft.partLookup.Count; p++)
                {
                    var up = _aircraft.partLookup[p];
                    if (up == null) continue;
                    foreach (var cmr in up.GetComponentsInChildren<MeshRenderer>(true))
                        if (cmr != null && !allMrs.Contains(cmr)) allMrs.Add(cmr);
                }
            }
            for (int r = 0; r < allMrs.Count; r++)
            {
                var mr = allMrs[r];
                if (mr == null) continue;
                string gname = mr.gameObject.name;
                bool isCockpitObj = gname.IndexOf("Cockpit", StringComparison.OrdinalIgnoreCase) >= 0
                                 || gname.IndexOf("Canopy_Mirrors", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isCockpitObj) continue;
                var mats = mr.materials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || !m.HasProperty("_EmissionColor")) continue;
                    string mn = m.name ?? "";
                    bool isCoolPanel = mn.Contains("LeftAux") || mn.Contains("LeftGear") || mn.Contains("Pedestal")
                                    || mn.Contains("Console") || mn.Contains("ISFD") || mn.Contains("RightPillar")
                                    || mn.Contains("UpperBar");
                    bool isRedWarn   = mn.Contains("LedRed");
                    bool isWarmLamp  = !isRedWarn && (mn.Contains("HudLens") || mn.Contains("LedAmber")
                                    || mn.Contains("LedGreen") || mn.Contains("Led030") || mn.Contains("StickRing"));
                    bool isMirror    = mn.Contains("Mirror");
                    if (isCoolPanel)     _backlitMats.Add((m, m.GetColor("_EmissionColor"), 0));
                    else if (isWarmLamp) _backlitMats.Add((m, m.GetColor("_EmissionColor"), 1));
                    else if (isMirror)
                    {
                        if (m.HasProperty("_SpecularHighlights")) { m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
                        if (m.HasProperty("_EnvironmentReflections")) { m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
                        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
                        _backlitMats.Add((m, m.GetColor("_EmissionColor"), 2));
                    }
                    else if (isRedWarn)  _backlitMats.Add((m, m.GetColor("_EmissionColor"), 3));
                }
            }

            var lGo = new GameObject("KF21_CockpitAdaptiveLight");
            lGo.layer = 14;
            lGo.transform.SetParent(ladT.parent, false);
            lGo.transform.position = ladT.position + _aircraft.transform.forward * -0.92f + _aircraft.transform.up * -0.28f;
            _cockpitBounceLight = lGo.AddComponent<Light>();
            _cockpitBounceLight.type = LightType.Point;
            _cockpitBounceLight.range = 1.35f;
            _cockpitBounceLight.shadows = LightShadows.None;
            _cockpitBounceLight.color = new Color(0.24f, 0.72f, 0.56f, 1f);
            _cockpitBounceLight.intensity = 0.02f;
        }

        private void UpdateAdaptiveLighting()
        {
            float sunElev = 0.45f;
            if (RenderSettings.sun != null)
                sunElev = Vector3.Dot(-RenderSettings.sun.transform.forward, Vector3.up);
            float amb = RenderSettings.ambientIntensity;
            float targetNight = Mathf.Clamp01(Mathf.InverseLerp(0.24f, -0.04f, sunElev));
            if (amb < 0.45f) targetNight = Mathf.Max(targetNight, Mathf.InverseLerp(0.45f, 0.15f, amb));
            _nightFactor = Mathf.Lerp(_nightFactor, targetNight, 0.25f);

            // Check active incoming missile lock/warning (ONLY missile lock triggers crimson cockpit glow — NEVER flares or afterburner!)
            if (_missileWarning == null && _aircraft != null)
                _missileWarning = _aircraft.GetComponent<MissileWarning>() ?? _aircraft.GetComponentInChildren<MissileWarning>(true);
            bool missileWarn = false;
            try { missileWarn = (_missileWarning != null && _missileWarning.IsWarning()); } catch { }
            float warnPulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 24.0f); // crisp ~3.8 Hz cockpit missile-lock strobe!

            // Real fighter-jet NIGHT DIMMER + Intermittent Damage Contact-Fault Flicker!
            float busFlicker = 1.0f;
            if (_dmgFx != null && _dmgFx.CritDamage01 > 0.35f)
            {
                float flk = Mathf.Sin(Time.unscaledTime * 37.0f) * Mathf.Sin(Time.unscaledTime * 19.3f);
                if (flk > Mathf.Lerp(0.88f, 0.25f, Mathf.InverseLerp(0.35f, 1.0f, _dmgFx.CritDamage01)))
                    busFlicker = 0.22f;
                if (_dmgFx.IsBrownoutOff) busFlicker = 0.08f;
            }
            float coolMult   = Mathf.Lerp(0.68f, 0.24f, _nightFactor) * busFlicker;
            float warmMult   = Mathf.Lerp(0.85f, 0.20f, _nightFactor) * busFlicker;
            float mirrorMult = Mathf.Lerp(1.00f, 0.03f, _nightFactor);
            float redWarnMult = (missileWarn || _pullUpActive)
                ? Mathf.Lerp(0.55f, 2.40f, warnPulse) * Mathf.Lerp(1.0f, 0.55f, _nightFactor)
                : Mathf.Lerp(0.18f, 0.07f, _nightFactor) * busFlicker;
            for (int i = 0; i < _backlitMats.Count; i++)
            {
                var (mat, baseEm, kind) = _backlitMats[i];
                if (mat == null) continue;
                float mult = kind == 0 ? coolMult : (kind == 1 ? warmMult : (kind == 2 ? mirrorMult : redWarnMult));
                mat.SetColor("_EmissionColor", kind == 2 && _nightFactor > 0.25f ? Color.black : baseEm * mult);
                if (kind == 2 && mat.HasProperty("_BaseColor"))
                {
                    float mb = Mathf.Lerp(0.75f, 0.09f, _nightFactor);
                    mat.SetColor("_BaseColor", new Color(mb * 0.92f, mb * 0.96f, mb, 1f));
                }
            }
            if (_ladMat != null && _ladMat.HasProperty("_EmissionColor"))
                _ladMat.SetColor("_EmissionColor", Color.white * Mathf.Lerp(1.25f, 0.40f, _nightFactor) * Mathf.Lerp(0.75f, 1.0f, busFlicker));
            if (_isfdMat != null && _isfdMat.HasProperty("_EmissionColor"))
                _isfdMat.SetColor("_EmissionColor", Color.white * Mathf.Lerp(1.20f, 0.36f, _nightFactor) * Mathf.Lerp(0.75f, 1.0f, busFlicker));
            if (_holoMat != null)
            {
                bool hideHolo = _bootActive || (_dmgFx != null && _dmgFx.IsBrownoutOff);
                if (hideHolo)
                {
                    if (_holoMat.HasProperty("_BaseColor")) _holoMat.SetColor("_BaseColor", Color.clear);
                    if (_holoMat.HasProperty("_Color")) _holoMat.SetColor("_Color", Color.clear);
                }
                else
                {
                    // Vivid laser-emerald HDR in bright daylight (cuts cleanly across sunlit mountains/clouds!),
                    // smoothly dimmed to calm zero-bloom night emerald after dark!
                    float rgb = Mathf.Lerp(1.85f, 0.30f, _nightFactor) * busFlicker;
                    float gBoost = Mathf.Lerp(2.35f, 0.38f, _nightFactor) * busFlicker;
                    float a = Mathf.Lerp(0.98f, 0.90f, _nightFactor) * Mathf.Clamp01(busFlicker + 0.15f);
                    Color hc = new Color(rgb, gBoost, rgb, a);
                    if (_holoMat.HasProperty("_BaseColor")) _holoMat.SetColor("_BaseColor", hc);
                    if (_holoMat.HasProperty("_Color")) _holoMat.SetColor("_Color", hc);
                }
            }
            if (_cockpitBounceLight != null)
            {
                if (missileWarn)
                {
                    // Authentic fighter-cockpit MISSILE WARNING pulsing crimson red glow (day & night!)
                    _cockpitBounceLight.color = new Color(1.00f, 0.06f, 0.04f, 1f);
                    _cockpitBounceLight.intensity = Mathf.Lerp(0.28f, 0.88f, warnPulse) * Mathf.Lerp(1.0f, 0.65f, _nightFactor);
                }
                else
                {
                    float bootPulse = _bootActive ? (0.55f + 0.45f * Mathf.Sin(_bootTime * 5f)) : 1.0f;
                    _cockpitBounceLight.intensity = Mathf.Lerp(0.02f, 0.14f, _nightFactor) * bootPulse;
                    _cockpitBounceLight.color = new Color(0.22f, 0.72f, 0.56f, 1f);
                }
            }
        }

        // =====================================================================
        // THROTTLED LATEUPDATE (25 Hz LAD Render, 8 Hz Text, 3 Hz Radar, 10 Hz Dimmer!)
        // =====================================================================
        private void LateUpdate()
        {
            if (!_initialized || _aircraft == null) return;
            float udt = Time.unscaledDeltaTime;

            bool isEjected = KF21Compat035Plugin.GetField<bool>(_aircraft, "ejected");
            bool isPlayerActive = (CombatHUD.i == null || CombatHUD.i.aircraft == null || CombatHUD.i.aircraft == _aircraft)
                               && !isEjected;
            bool inCockpitCam = (CameraStateManager.cameraMode == CameraMode.cockpit);
            if (_holoRenderer != null && _holoRenderer.enabled != (isPlayerActive && inCockpitCam))
                _holoRenderer.enabled = (isPlayerActive && inCockpitCam);
            SyncDisplayOnlyCockpitHud(isPlayerActive && inCockpitCam);
            if (!isPlayerActive || !inCockpitCam)
            {
                if (_cockpitBounceLight != null && _cockpitBounceLight.enabled)
                    _cockpitBounceLight.enabled = false;
                if (_bootActive)
                {
                    _bootTime += udt;
                    if (_bootTime >= BootDuration) { _bootActive = false; if (_bootCg != null) _bootCg.gameObject.SetActive(false); }
                }
                UpdatePhysicalHudLoader(udt);
                return;
            }
            if (_cockpitBounceLight != null && !_cockpitBounceLight.enabled)
                _cockpitBounceLight.enabled = true;

            bool pipActive = (_targetCamGo != null && _targetCamGo.activeInHierarchy)
                          || (_landingCamGo != null && _landingCamGo.activeInHierarchy);
            if (_pipFrameGo != null && _pipFrameGo.activeSelf != pipActive)
                _pipFrameGo.SetActive(pipActive);
            if (_targetCamGo != null && _targetCamGo.layer != StudioLayer) SetLayerRecursive(_targetCamGo, StudioLayer);
            if (_landingCamGo != null && _landingCamGo.layer != StudioLayer) SetLayerRecursive(_landingCamGo, StudioLayer);

            if (_bootActive)
            {
                _bootTime += udt;
                UpdateBootAnimation(_bootTime);
            }

            UpdatePhysicalHudLoader(udt);

            _renderAccum += udt;
            float targetStep = _bootActive ? (1f / 30f) : (1f / 25f);
            if (_renderAccum >= targetStep)
            {
                float stepDt = _renderAccum;
                _renderAccum = 0f;

                UpdatePfdAndSweep(stepDt);
                UpdateLadFaultAndHoloHud();
                _uiAccum += stepDt;
                if (_uiAccum >= 0.12f) { _uiAccum = 0f; UpdateTelemetryText(); }
                if (!_bootActive)
                {
                    _radarScanTimer += stepDt;
                    if (_radarScanTimer >= 0.25f) { _radarScanTimer = 0f; UpdateRadarContacts(); }
                }
                if (_ladCam != null) _ladCam.Render();
            }

            _lightTimer += udt;
            if (_lightTimer >= 0.04f)
            {
                _lightTimer = 0f;
                UpdateAdaptiveLighting();
            }
        }

        private void UpdatePfdAndSweep(float dt)
        {
            Vector3 fwd = _aircraft.transform.forward;
            float pitchDeg = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
            Vector3 flatRight = Vector3.Cross(Vector3.up, fwd);
            float rollDeg = 0f;
            if (flatRight.sqrMagnitude > 1e-4f)
            {
                flatRight.Normalize();
                Vector3 flatUp = Vector3.Cross(fwd, flatRight);
                rollDeg = Mathf.Atan2(Vector3.Dot(_aircraft.transform.right, flatUp), Vector3.Dot(_aircraft.transform.right, flatRight)) * Mathf.Rad2Deg;
            }
            if (_isfdHorizonRt != null)
            {
                _isfdHorizonRt.localRotation = Quaternion.Euler(0f, 0f, -rollDeg);
                float ipy = Mathf.Clamp(-pitchDeg * 2.5f, -95f, 95f);
                _isfdHorizonRt.anchoredPosition = _isfdHorizonRt.localRotation * new Vector3(0f, ipy, 0f);
            }
            if (_holoPitchRt != null)
            {
                _holoPitchRt.localRotation = Quaternion.Euler(0f, 0f, -rollDeg);
                float hpy = Mathf.Clamp(-pitchDeg * 4.5f, -180f, 180f);
                _holoPitchRt.anchoredPosition = _holoPitchRt.localRotation * new Vector3(0f, hpy, 0f);
            }

            int hdg = Mathf.RoundToInt(Mathf.Repeat(_aircraft.transform.eulerAngles.y, 360f));
            int hL = (hdg + 350) % 360;
            int hR = (hdg + 10) % 360;
            if (_isfdHdgTxt != null) _isfdHdgTxt.text = $"HDG {hdg:000}";
            if (_holoHdgTxt != null) _holoHdgTxt.text = $"{hL:000}  |  {hdg:000}  |  {hR:000}";

            // B-Scope Left Elevation Bar Caret (tracks aircraft pitch -45..+45 deg along Y=152..464)
            if (_bscopeElCaretRt != null)
            {
                float elNorm = Mathf.Clamp(pitchDeg / 45f, -1f, 1f);
                _bscopeElCaretRt.anchoredPosition = Px(72f, 308f - elNorm * 150f);
            }

            // B-Scope Bottom Horizontal Azimuth Scan Caret (-70..+70 deg along X=96..668)
            bool rdrOn = _aircraft.radar != null && _aircraft.radar.activated;
            if (_radarSweep != null)
            {
                _radarSweep.gameObject.SetActive(rdrOn);
                if (rdrOn)
                {
                    _sweepAngle += _sweepDir * 145f * dt;
                    if (_sweepAngle > 70f)  { _sweepAngle = 70f;  _sweepDir = -1f; }
                    if (_sweepAngle < -70f) { _sweepAngle = -70f; _sweepDir = +1f; }
                    float sx = BsCx + (_sweepAngle / 70f) * (BsW * 0.5f);
                    _radarSweep.anchoredPosition = Px(sx, BsY1 - 4f);
                }
            }
        }

        private static string FormatRadarAlt(float altM)
        {
            // Hide useless "00" on grounded/parked aircraft (<45m)!
            if (altM < 45f) return "";
            // 45m .. 9949m -> 2-digit hundreds of meters (e.g. 03 = 300m, 12 = 1.2km, 85 = 8.5km)
            if (altM < 9950f)
                return Mathf.Clamp(Mathf.RoundToInt(altM * 0.01f), 1, 99).ToString("D2");
            // >= 10 km -> e.g. 12K
            return $"{Mathf.Clamp(Mathf.RoundToInt(altM * 0.001f), 10, 30)}K";
        }

        private static void PositionVectorLine(RectTransform lineRt, float px, float py)
        {
            if (lineRt == null) return;
            float len = Mathf.Sqrt(px * px + py * py);
            if (len < 4f) { lineRt.gameObject.SetActive(false); return; }
            float angDeg = Mathf.Atan2(px, py) * Mathf.Rad2Deg;
            lineRt.sizeDelta = new Vector2(lineRt.sizeDelta.x, len);
            lineRt.localRotation = Quaternion.Euler(0f, 0f, -angDeg);
            lineRt.gameObject.SetActive(true);
        }

        private void UpdateRadarContacts()
        {
            bool rdrOn = _aircraft.radar != null && _aircraft.radar.activated;
            var hq = _aircraft.NetworkHQ;
            Vector3 myPos = _aircraft.transform.position;
            Vector3 myFwdFlat = new Vector3(_aircraft.transform.forward.x, 0f, _aircraft.transform.forward.z);
            if (myFwdFlat.sqrMagnitude < 0.01f) myFwdFlat = Vector3.forward;
            else myFwdFlat.Normalize();
            Vector3 myRightFlat = new Vector3(myFwdFlat.z, 0f, -myFwdFlat.x);
            float myHdgDeg = Mathf.Repeat(_aircraft.transform.eulerAngles.y, 360f);

            Unit lockedUnit = null;
            try
            {
                var tList = _aircraft.weaponManager != null ? _aircraft.weaponManager.GetTargetList() : null;
                if (tList != null && tList.Count > 0) lockedUnit = tList[0];
            }
            catch { }

            // 1. Gather Prioritized Tactical Contacts (ZERO static buildings / airbase clutter!)
            _radarBuf.Clear();
            float nearestThreatM = RadarMaxRangeMeters;
            int hostileCount = 0;
            int incomingMslCount = 0;

            // 1a. Priority 100: Incoming Missiles from MissileWarning.knownMissiles!
            if (_missileWarning != null && _missileWarning.knownMissiles != null)
            {
                var mList = _missileWarning.knownMissiles;
                for (int i = 0; i < mList.Count; i++)
                {
                    var m = mList[i];
                    if (m == null || m.disabled) continue;
                    Vector3 mp = m.transform.position;
                    float dist = Vector3.Distance(mp, myPos);
                    if (dist > RadarMaxRangeMeters || dist < 40f) continue;
                    incomingMslCount++;
                    if (dist < nearestThreatM) nearestThreatM = dist;
                    Vector3 mVel = m.rb != null ? m.rb.linearVelocity : m.transform.forward * m.speed;
                    _radarBuf.Add(new RadarContact
                    {
                        Unit = m,
                        WorldPos = mp,
                        WorldVel = mVel,
                        DistM = dist,
                        AltM = Mathf.Max(0f, mp.GlobalY()),
                        Priority = 100f - dist * 0.0001f,
                        Kind = 3,
                        IsLocked = false,
                        HeadingRelDeg = 0f
                    });
                }
            }

            // 1b. Combat Units (Hostile Aircraft > Hostile Ships/Ground > Friendly Aircraft; skip static buildings!)
            if (UnitRegistry.allUnits != null)
            {
                var all = UnitRegistry.allUnits;
                for (int i = 0; i < all.Count; i++)
                {
                    var u = all[i];
                    if (u == null || u == _aircraft || u.disabled) continue;
                    bool isAir = (u is Aircraft);
                    bool isSurface = !isAir && (u is Ship || u is GroundVehicle);
                    bool isLocked = (u == lockedUnit);
                    if (!isAir && !isSurface && !isLocked) continue; // SKIP static buildings & base props!

                    Vector3 up = u.transform.position;
                    Vector3 d = up - myPos;
                    float dist = d.magnitude;
                    if (dist > RadarMaxRangeMeters || dist < 90f) continue;

                    bool friendly = (u.NetworkHQ != null && hq != null && u.NetworkHQ == hq);
                    if (friendly && !isAir) continue; // Only show friendly aircraft on TSD, never friendly ground clutter!

                    if (!friendly && !isLocked)
                    {
                        bool tracked = false;
                        try { if (hq != null) tracked = hq.IsTargetBeingTracked(u); } catch { }
                        if (!tracked)
                        {
                            if (!rdrOn) continue;
                            float fwdM = Vector3.Dot(d, myFwdFlat);
                            float rgtM = Vector3.Dot(d, myRightFlat);
                            float az = Mathf.Abs(Mathf.Atan2(rgtM, Mathf.Max(1f, fwdM)) * Mathf.Rad2Deg);
                            if (fwdM <= 0f || az > 70f) continue;
                        }
                    }

                    if (!friendly)
                    {
                        hostileCount++;
                        if (isAir && dist < nearestThreatM) nearestThreatM = dist;
                    }

                    float prio = isLocked ? 95f
                        : (!friendly && isAir ? 80f
                        : (!friendly && isSurface ? 55f : 30f));
                    prio -= (dist / RadarMaxRangeMeters) * 18f;

                    float uHdg = Mathf.Repeat(u.transform.eulerAngles.y, 360f);
                    Vector3 uVel = u.rb != null ? u.rb.linearVelocity : u.transform.forward * u.speed;
                    _radarBuf.Add(new RadarContact
                    {
                        Unit = u,
                        WorldPos = up,
                        WorldVel = uVel,
                        DistM = dist,
                        AltM = Mathf.Max(0f, u.GlobalPosition().y),
                        Priority = prio,
                        Kind = friendly ? 0 : (isAir ? 1 : 2),
                        IsLocked = isLocked,
                        HeadingRelDeg = Mathf.DeltaAngle(myHdgDeg, uHdg)
                    });
                }
            }

            // Sort highest threat priority first so locked targets, missiles & bandits NEVER get dropped!
            _radarBuf.Sort((a, b) => b.Priority.CompareTo(a.Priority));

            // 2. Dynamic Auto-Range Selection (20 km merge / 45 km tactical / 90 km BVR!)
            float targetRng = 90000f;
            if (incomingMslCount > 0 || nearestThreatM < 16000f) targetRng = 20000f;
            else if (nearestThreatM < 40000f || (lockedUnit != null && Vector3.Distance(lockedUnit.transform.position, myPos) < 42000f)) targetRng = 45000f;
            _curRadarRangeM = targetRng;
            int rngKm = Mathf.RoundToInt(_curRadarRangeM * 0.001f);

            // 3. Plot Top 40 Contacts on DCS Square B-Scope (Azimuth -70..+70 x Range 0..Max) + LIVE VELOCITY VECTOR TAILS!
            int used = 0;
            bool lockDrawn = false;
            bool mslFlash = (Time.unscaledTime % 0.24f) < 0.12f;

            for (int i = 0; i < _radarBuf.Count && used < MaxRadarBlips; i++)
            {
                var c = _radarBuf[i];
                Vector3 d = c.WorldPos - myPos;
                float fwdM   = Vector3.Dot(d, myFwdFlat);
                float rightM = Vector3.Dot(d, myRightFlat);
                float azDeg  = Mathf.Atan2(rightM, fwdM) * Mathf.Rad2Deg;

                // Filter out behind-wing contacts on forward B-Scope (keep locked targets & incoming missiles clamped!)
                if (Mathf.Abs(azDeg) > 74f || c.DistM > _curRadarRangeM)
                {
                    if (c.Kind != 3 && !c.IsLocked) continue;
                }

                float bx = BsCx + Mathf.Clamp(azDeg / 70f, -0.98f, 0.98f) * (BsW * 0.5f);
                float by = BsY1 - Mathf.Clamp01(c.DistM / _curRadarRangeM) * (BsH - 12f) - 6f;
                Vector2 pos = Px(bx, by);
                _blipRt[used].anchoredPosition = pos;

                // Live Velocity Vector Tail for airborne aircraft & incoming missiles (points in true travel direction!)
                bool showVel = (c.Kind == 0 || c.Kind == 1 || c.Kind == 3) && c.WorldVel.sqrMagnitude > 225f;
                if (showVel)
                {
                    float vFwd = Vector3.Dot(c.WorldVel, myFwdFlat);
                    float vRgt = Vector3.Dot(c.WorldVel, myRightFlat);
                    float vSpd = Mathf.Sqrt(vFwd * vFwd + vRgt * vRgt);
                    float vLen = Mathf.Clamp(vSpd * 0.085f, 12f, 34f);
                    float vAng = Mathf.Atan2(vRgt, vFwd) * Mathf.Rad2Deg;
                    _blipVelRt[used].anchoredPosition = pos;
                    _blipVelRt[used].sizeDelta = new Vector2(1.8f, vLen);
                    _blipVelRt[used].localRotation = Quaternion.Euler(0f, 0f, -vAng);
                    _blipVelImg[used].color = c.Kind == 0 ? ColCyan : (c.IsLocked ? ColAmber : ColRed);
                    _blipVelRt[used].gameObject.SetActive(true);
                }
                else if (_blipVelRt[used].gameObject.activeSelf)
                {
                    _blipVelRt[used].gameObject.SetActive(false);
                }

                if (c.Kind == 3) // Incoming Missile
                {
                    _blipImg[used].sprite = _diamondSprite;
                    _blipImg[used].color = mslFlash ? ColWhite : ColRed;
                    _blipRt[used].sizeDelta = new Vector2(18f, 18f);
                    _blipRt[used].localRotation = Quaternion.identity;
                    _blipAltTxt[used].text = "M";
                    _blipAltTxt[used].color = mslFlash ? ColWhite : ColRed;
                    _blipAltTxt[used].rectTransform.anchoredPosition = Px(bx + 18f, by - 2f);
                    _blipAltTxt[used].gameObject.SetActive(true);
                }
                else if (c.Kind == 1) // Hostile Aircraft -> Crisp MIL-STD Red Triangle + 100m Alt!
                {
                    _blipImg[used].sprite = _triSprite;
                    _blipImg[used].color = c.IsLocked ? ColAmber : ColRed;
                    _blipRt[used].sizeDelta = new Vector2(16f, 16f);
                    _blipRt[used].localRotation = Quaternion.identity;
                    string altLbl = FormatRadarAlt(c.AltM);
                    if (altLbl.Length > 0)
                    {
                        _blipAltTxt[used].text = altLbl;
                        _blipAltTxt[used].color = c.IsLocked ? ColAmber : ColRed;
                        _blipAltTxt[used].rectTransform.anchoredPosition = Px(bx + 18f, by - 2f);
                        _blipAltTxt[used].gameObject.SetActive(true);
                    }
                    else if (_blipAltTxt[used].gameObject.activeSelf) _blipAltTxt[used].gameObject.SetActive(false);
                }
                else if (c.Kind == 0) // Friendly Aircraft -> Crisp Cyan Circle/Chevron + 100m Alt!
                {
                    _blipImg[used].sprite = _chevronSprite;
                    _blipImg[used].color = ColCyan;
                    _blipRt[used].sizeDelta = new Vector2(15f, 15f);
                    _blipRt[used].localRotation = Quaternion.identity;
                    string altLbl = FormatRadarAlt(c.AltM);
                    if (altLbl.Length > 0)
                    {
                        _blipAltTxt[used].text = altLbl;
                        _blipAltTxt[used].color = ColCyan;
                        _blipAltTxt[used].rectTransform.anchoredPosition = Px(bx + 17f, by - 2f);
                        _blipAltTxt[used].gameObject.SetActive(true);
                    }
                    else if (_blipAltTxt[used].gameObject.activeSelf) _blipAltTxt[used].gameObject.SetActive(false);
                }
                else // Hostile SAM / Ship -> Crisp Hollow Diamond
                {
                    _blipImg[used].sprite = _diamondSprite;
                    _blipImg[used].color = c.IsLocked ? ColAmber : ColRed;
                    _blipRt[used].sizeDelta = new Vector2(14f, 14f);
                    _blipRt[used].localRotation = Quaternion.identity;
                    if (_blipAltTxt[used].gameObject.activeSelf) _blipAltTxt[used].gameObject.SetActive(false);
                }
                _blipRt[used].gameObject.SetActive(true);

                if (c.IsLocked && _lockBoxRt != null)
                {
                    _lockBoxRt.anchoredPosition = pos;
                    _lockBoxRt.gameObject.SetActive(true);
                    PositionVectorLine(_lockLineRt, bx - BsCx, BsY1 - by);
                    lockDrawn = true;
                }
                used++;
            }
            for (int i = used; i < MaxRadarBlips; i++)
            {
                if (_blipRt[i].gameObject.activeSelf) _blipRt[i].gameObject.SetActive(false);
                if (_blipVelRt[i].gameObject.activeSelf) _blipVelRt[i].gameObject.SetActive(false);
                if (_blipAltTxt[i].gameObject.activeSelf) _blipAltTxt[i].gameObject.SetActive(false);
            }
            if (!lockDrawn)
            {
                if (_lockBoxRt != null && _lockBoxRt.gameObject.activeSelf) _lockBoxRt.gameObject.SetActive(false);
                if (_lockLineRt != null && _lockLineRt.gameObject.activeSelf) _lockLineRt.gameObject.SetActive(false);
            }

            // 4. Update B-Scope Range Labels, Dynamic Launch Zone (DLZ), Header & RWR
            if (_tsdRingLbl1 != null) _tsdRingLbl1.text = $"{Mathf.RoundToInt(rngKm * 0.25f)}";
            if (_tsdRingLbl2 != null) _tsdRingLbl2.text = $"{Mathf.RoundToInt(rngKm * 0.50f)}";
            if (_tsdRingLbl3 != null) _tsdRingLbl3.text = $"{Mathf.RoundToInt(rngKm * 0.75f)}";

            if (_dlzRootGo != null)
            {
                bool showDlz = (lockedUnit != null);
                if (_dlzRootGo.activeSelf != showDlz) _dlzRootGo.SetActive(showDlz);
                if (showDlz)
                {
                    Vector3 td = lockedUnit.transform.position - myPos;
                    float tDist = td.magnitude;
                    Vector3 myVel = _aircraft.rb != null ? _aircraft.rb.linearVelocity : _aircraft.transform.forward * _aircraft.speed;
                    Vector3 tVel  = lockedUnit.rb != null ? lockedUnit.rb.linearVelocity : lockedUnit.transform.forward * lockedUnit.speed;
                    float vc = Vector3.Dot(myVel - tVel, td / Mathf.Max(1f, tDist)); // m/s closure rate!

                    // Dynamic Launch Zone scaling for selected weapon (e.g. BVR AAM ~55km / IR ~14km)
                    float rMax = 45000f, rNe = 18000f, rMin = 1500f;
                    var ws = _aircraft.weaponManager != null ? _aircraft.weaponManager.currentWeaponStation : null;
                    string wn = (ws != null && ws.WeaponInfo != null ? ws.WeaponInfo.shortName : "").ToLowerInvariant();
                    if (wn.Contains("irm") || wn.Contains("9x") || wn.Contains("s1") || wn.Contains("s2") || wn.Contains("73"))
                    { rMax = 14000f; rNe = 6500f; rMin = 800f; }
                    else if (wn.Contains("gun") || wn.Contains("m61"))
                    { rMax = 3000f; rNe = 1600f; rMin = 200f; }

                    const float dlzBot = 504f, dlzH = 392f;
                    float rMaxY = dlzBot - Mathf.Clamp01(rMax / _curRadarRangeM) * dlzH;
                    float rNeY  = dlzBot - Mathf.Clamp01(rNe  / _curRadarRangeM) * dlzH;
                    float rMinY = dlzBot - Mathf.Clamp01(rMin / _curRadarRangeM) * dlzH;
                    float tgtY  = dlzBot - Mathf.Clamp01(tDist / _curRadarRangeM) * dlzH;

                    _dlzRmaxTickRt.anchoredPosition = Px(695f, rMaxY);
                    float boxH = Mathf.Max(14f, rMinY - rNeY);
                    _dlzRneBoxRt.sizeDelta = new Vector2(12f, boxH);
                    _dlzRneBoxRt.anchoredPosition = Px(695f, (rNeY + rMinY) * 0.5f);
                    _dlzTgtCaretRt.anchoredPosition = Px(676f, tgtY);
                    if (_dlzVcTxt != null) _dlzVcTxt.text = $"{Mathf.RoundToInt(vc):+000;-000}";

                    int brg = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(td.x, td.z) * Mathf.Rad2Deg, 360f));
                    int altM = Mathf.RoundToInt(Mathf.Max(0f, lockedUnit.GlobalPosition().y));
                    string nm = lockedUnit.definition != null ? lockedUnit.definition.unitName : lockedUnit.name;
                    if (nm.Length > 10) nm = nm.Substring(0, 10);
                    if (_radarHdrTxt != null)
                    {
                        _radarHdrTxt.text = $"STT {nm}  B{brg:000}  {tDist * 0.001f:F1}K  A{altM}  VC{Mathf.RoundToInt(vc):+0;-0}";
                        _radarHdrTxt.color = ColAmber;
                    }
                }
                else if (_radarHdrTxt != null)
                {
                    _radarHdrTxt.text = rdrOn ? $"FCR  TWS  {rngKm}K  TRK {used:D2}" : $"FCR  L16  {rngKm}K  STBY";
                    _radarHdrTxt.color = ColEmerald;
                }
            }
            if (_rwrTxt != null)
            {
                if (incomingMslCount > 0)
                {
                    _rwrTxt.text  = $"<<< {incomingMslCount:D2} MSL >>>";
                    _rwrTxt.color = mslFlash ? ColWhite : ColRed;
                }
                else
                {
                    _rwrTxt.text  = hostileCount > 0 ? $"RWR {hostileCount:D2} HOST" : "RWR CLR";
                    _rwrTxt.color = hostileCount > 0 ? ColAmber : ColEmerald;
                }
            }
        }

        private void UpdatePullUpGcas(float stepDt)
        {
            _terrainCheckAccum += stepDt;
            if (_terrainCheckAccum < 0.08f) return;
            _terrainCheckAccum = 0f;

            bool eligible = (_aircraft.speed > 25f && !_aircraft.gearDeployed && _aircraft.radarAlt > 1.5f && _aircraft.radarAlt < 1000f && !_aircraft.disabled);
            if (!eligible)
            {
                _pullUpActive = false;
                return;
            }

            float urgency = 0f;
            if (_terrainWarning != null)
            {
                try
                {
                    _terrainWarning.CheckTerrain(_aircraft, 0.1f);
                    urgency = _terrainWarning.Urgency;
                }
                catch { }
            }
            // Backup kinematic time-to-impact guard (catches steep dives even over flat sea!)
            float vsi = _aircraft.rb != null ? _aircraft.rb.linearVelocity.y : 0f;
            if (vsi < -18f && _aircraft.radarAlt < 320f)
            {
                float tti = _aircraft.radarAlt / Mathf.Max(1f, -vsi);
                if (tti < 4.0f) urgency = Mathf.Max(urgency, Mathf.Lerp(2.5f, 0.5f, tti / 4.0f));
            }

            _pullUpActive = (urgency > 0.2f);
            if (_pullUpActive && urgency > 1.0f && _terrainWarnClip != null && Time.timeSinceLevelLoad - _lastPullUpAudio > 3.5f)
            {
                _lastPullUpAudio = Time.timeSinceLevelLoad;
                try { SoundManager.PlayInterfaceOneShot(_terrainWarnClip); } catch { }
            }
        }

        // =====================================================================
        // LAD FAULT/CRACK OVERLAY + PLAN B HOLOGRAPHIC COMBINER HUD UPDATE (25 Hz!)
        // =====================================================================
        private void UpdateLadFaultAndHoloHud()
        {
            UpdatePullUpGcas(0.04f);
            float stall = _dmgFx != null ? _dmgFx.StallSeverity : 0f;
            bool spinning = _dmgFx != null && _dmgFx.IsSpinning;
            float crit = _dmgFx != null ? _dmgFx.CritDamage01 : 0f;
            bool brownout = _dmgFx != null && _dmgFx.IsBrownoutOff;
            float aoa = _dmgFx != null ? _dmgFx.CurrentAoADeg : 0f;
            bool mslWarn = false;
            try { mslWarn = (_missileWarning != null && _missileWarning.IsWarning()); } catch { }

            // 1. LAD & ISFD Cracked-OLED, Glitch Tear Bar, Emergency Banner & Brownout Veil
            bool anyFault = (crit > 0.52f || stall > 0.48f || _pullUpActive || brownout || _aircraft.disabled);
            if (_ladFaultRoot != null && _ladFaultRoot.activeSelf != anyFault)
                _ladFaultRoot.SetActive(anyFault);

            if (anyFault)
            {
                if (_ladCrackImg != null)
                {
                    float ca = Mathf.Clamp01((crit - 0.54f) / 0.42f) * 0.72f;
                    _ladCrackImg.color = new Color(0.85f, 0.96f, 0.92f, ca);
                }
                if (_isfdCrackImg != null)
                {
                    float ica = Mathf.Clamp01((crit - 0.58f) / 0.40f) * 0.60f;
                    _isfdCrackImg.color = new Color(0.85f, 0.96f, 0.92f, ica);
                }
                if (_ladTearBar != null)
                {
                    bool showTear = crit > 0.58f && ((Time.unscaledTime * 11f) % 1f) < ((crit - 0.35f) * 0.65f);
                    _ladTearBar.gameObject.SetActive(showTear);
                    if (showTear)
                    {
                        float ty = Mathf.Lerp(-280f, +280f, Mathf.Repeat(Time.unscaledTime * 2.7f + Mathf.Sin(Time.unscaledTime * 19f) * 0.3f, 1f));
                        _ladTearBar.anchoredPosition = new Vector2(0f, ty);
                        _ladTearBar.sizeDelta = new Vector2(ScreenW, Mathf.Lerp(8f, 34f, crit));
                        _ladTearImg.color = (Time.unscaledTime % 0.16f < 0.08f)
                            ? new Color(0.18f, 0.96f, 0.72f, 0.28f)
                            : new Color(1.00f, 0.24f, 0.24f, 0.24f);
                    }
                }
                if (_ladWarnBox != null && _ladWarnTxt != null)
                {
                    bool flash = (Time.unscaledTime % 0.36f) < 0.22f;
                    if (_aircraft.disabled || crit > 0.78f)
                    {
                        _ladWarnBox.SetActive(flash);
                        _ladWarnTxt.text = "FLCS FAIL  //  EJECT  EJECT";
                        _ladWarnTxt.color = ColRed;
                    }
                    else if (_pullUpActive)
                    {
                        _ladWarnBox.SetActive(flash);
                        _ladWarnTxt.text = "TERRAIN  //  PULL UP  PULL UP";
                        _ladWarnTxt.color = ColRed;
                    }
                    else if (stall > 0.45f)
                    {
                        _ladWarnBox.SetActive(flash);
                        _ladWarnTxt.text = spinning ? "SPIN DETECTED  //  OPP RUDDER" : "STALL WARNING  //  PUSH NOSE";
                        _ladWarnTxt.color = ColAmber;
                    }
                    else if (_ladWarnBox.activeSelf)
                    {
                        _ladWarnBox.SetActive(false);
                    }
                }
                if (_ladBrownoutVeil != null)
                {
                    _ladBrownoutVeil.gameObject.SetActive(brownout);
                    if (brownout) _ladBrownoutVeil.color = new Color(0f, 0f, 0f, 0.94f);
                }
            }
            else if (_isfdCrackImg != null && _isfdCrackImg.color.a > 0.01f)
            {
                _isfdCrackImg.color = new Color(1f, 1f, 1f, 0f);
            }

            // 2. Plan B Wide-Angle Holographic HUD Glass Combiner (512x384 Pure-Black Additive!)
            if (_holoRootRt == null) return;

            // Subtle hologram jitter under severe combat damage (snaps back cleanly when healthy!)
            float baseHx = (HoloX + HoloW * 0.5f) - ScreenW * 0.5f;
            float baseHy = (HoloY + HoloH * 0.5f) - AtlasH * 0.5f;
            if (crit > 0.62f)
            {
                float j = (crit - 0.62f) * 6f;
                _holoRootRt.anchoredPosition = new Vector2(
                    baseHx + Mathf.Sin(Time.unscaledTime * 71f) * j,
                    baseHy + Mathf.Cos(Time.unscaledTime * 59f) * j);
            }
            else if (_holoRootRt.anchoredPosition != new Vector2(baseHx, baseHy))
            {
                _holoRootRt.anchoredPosition = new Vector2(baseHx, baseHy);
            }

            // Carrier / Approach 3-State AoA Indexer:
            //   - Weight-On-Wheels cutoff: strictly OFF on deck/runway (radarAlt <= 3.5m or speed <= 32 m/s)!
            //   - Authentic Navy/Fighter direction: Top 'v' = SLOW / High AoA (push nose down), Mid 'O' = ON-SPEED (6..10 deg), Bot '^' = FAST / Low AoA (pull nose up)!
            //   - Transparent (alpha=0) when unlit so zero dark ink-blot artifacts ever appear over bright sky!
            if (_holoAoaRoot != null)
            {
                bool airborneApproach = (_aircraft.radarAlt > 3.5f && _aircraft.speed > 32f);
                bool showAoa = airborneApproach && ((_animSync != null && _animSync.GearRetractT < 0.5f)
                            || (CombatHUD.i != null && CombatHUD.i.landingMode));
                if (_holoAoaRoot.activeSelf != showAoa) _holoAoaRoot.SetActive(showAoa);
                if (showAoa)
                {
                    bool slow  = aoa > 9.5f;                  // Too slow / high AoA -> Top 'v'
                    bool onSpd = aoa >= 5.5f && aoa <= 10.8f; // On-speed band (with smooth overlap) -> Mid 'O'
                    bool fast  = aoa < 6.5f;                  // Too fast / low AoA -> Bot '^'
                    Color off = new Color(0f, 0f, 0f, 0f);
                    _holoAoaSlow.color = slow  ? ColRed     : off;
                    _holoAoaOn.color   = onSpd ? ColEmerald : off;
                    _holoAoaFast.color = fast  ? ColAmber   : off;
                }
            }

            // Full Self-Contained Left/Right/Bottom HUD Data Zones (strictly inside glass!)
            {
                float spd = _aircraft.speed;
                float altM = Mathf.Max(0f, _aircraft.transform.position.GlobalY());
                float rAlt = Mathf.Max(0f, _aircraft.radarAlt);
                float mach = spd / Mathf.Max(290f, 340f - 0.005f * altM);
                float curG = Mathf.Clamp(_aircraft.gForce, 0f, 15f);
                float vsi  = _aircraft.rb != null ? _aircraft.rb.linearVelocity.y : 0f;
                float fuelFrac = Mathf.Clamp01(_aircraft.GetFuelLevel());
                int thrPct = _animSync != null ? Mathf.RoundToInt(_animSync.ThrottleS * 100f) : 0;
                bool abOn  = _animSync != null && _animSync.ThrottleS > 0.80f;
                bool brkOn = _animSync != null && _animSync.AirbrakeS > 0.15f;
                bool gearDn = _animSync != null && _animSync.GearRetractT < 0.5f;
                bool hookDn = _tailHook != null && KF21Compat035Plugin.GetField<bool>(_tailHook, "deployed");

                if (_holoIasTxt != null) _holoIasTxt.text = $"{Mathf.RoundToInt(spd * 3.6f):D3}";
                if (_holoAltTxt != null) _holoAltTxt.text = altM >= 10000f ? $"{altM / 1000f:F1}K" : $"{Mathf.RoundToInt(altM)}M";
                if (_holoLeftStackTxt != null)
                    _holoLeftStackTxt.text = $"M  {mach:F2}\nA  {aoa:+0.0;-0.0}\nG  +{curG:F1}\nPK +{_peakG:F1}";
                if (_holoFuelTxt != null && _holoFuelBar != null && _holoFuelImg != null)
                {
                    Color fc = fuelFrac > 0.25f ? ColEmerald : (fuelFrac > 0.12f ? ColAmber : ColRed);
                    _holoFuelTxt.text = $"FUEL {Mathf.RoundToInt(fuelFrac * 100f):D2}%";
                    _holoFuelTxt.color = fc;
                    _holoFuelImg.color = fc;
                    _holoFuelBar.sizeDelta = new Vector2(80f * fuelFrac, 5f);
                }

                if (_holoRightStackTxt != null)
                {
                    string rStr = rAlt >= 1000f ? $"{rAlt / 1000f:F1}K" : $"{Mathf.RoundToInt(rAlt)}M";
                    string thTag = abOn ? "A/B" : $"{thrPct:D2}%";
                    string grTag = gearDn ? "GR DN" : "GR UP";
                    _holoRightStackTxt.text = $"R  {rStr}\nVS {vsi:+00;-00}\nTH {thTag}\n{grTag}";
                }

                if (_holoCmTxt != null)
                {
                    Countermeasure activeCm = null;
                    try
                    {
                        if (_aircraft.countermeasureManager != null)
                            activeCm = _aircraft.countermeasureManager.GetActiveCountermeasure();
                    }
                    catch { }

                    if (activeCm is RadarJammer activeJam)
                    {
                        float jamNow = KF21Compat035Plugin.GetField<float>(activeJam, "jamIntensityCurrent");
                        bool jamming = jamNow > 0.05f;
                        _holoCmTxt.text  = jamming ? "ECM JAM" : "ECM RDY";
                        _holoCmTxt.color = jamming ? ColAmber : ColCyan;
                    }
                    else
                    {
                        int flCur = 0;
                        if (_flareEjectors != null)
                            for (int i = 0; i < _flareEjectors.Length; i++)
                                if (_flareEjectors[i] != null) flCur += _flareEjectors[i].GetAmmo();
                        _holoCmTxt.text  = $"FLR {flCur:D2}";
                        _holoCmTxt.color = flCur == 0 ? ColRed : (flCur <= 12 ? ColAmber : ColEmerald);
                    }
                }

                if (_holoBotL != null)
                {
                    string pMode = abOn ? "MAX A/B" : "MIL DRY";
                    string hkStr = hookDn ? "HOOK DN" : "HOOK UP";
                    string bkStr = brkOn ? "BRK ON" : "BRK --";
                    _holoBotL.text = $"FLCS 10G  |  {pMode}\n{hkStr}   |  {bkStr}";
                }
                if (_holoBotR != null)
                {
                    var wm = _aircraft.weaponManager;
                    string wpnLine = "WPN SAFE";
                    if (wm != null && wm.currentWeaponStation != null && wm.currentWeaponStation.WeaponInfo != null)
                        wpnLine = $"{wm.currentWeaponStation.WeaponInfo.shortName} [{wm.currentWeaponStation.GetAmmoReadout()}]";
                    int rKm = Mathf.RoundToInt(_curRadarRangeM * 0.001f);
                    _holoBotR.text = $"AESA {rKm}K  |  RCS 0.1\n{wpnLine}";
                }
            }

            // Center Emergency Hologram Banner + Iconic GCAS Break-X (hidden in normal flight!)
            bool blink = (Time.unscaledTime % 0.28f) < 0.17f;
            if (_holoBreakXRoot != null)
                _holoBreakXRoot.SetActive(_pullUpActive && blink);
            if (_holoAlertBox != null && _holoAlertTxt != null)
            {
                if (mslWarn)
                {
                    _holoAlertBox.SetActive(blink);
                    _holoAlertTxt.text = _pullUpActive ? "MISSILE // PULL UP" : "<<< MISSILE >>>";
                    _holoAlertTxt.color = ColRed;
                    if (_holoAlertBorder != null) _holoAlertBorder.color = ColRed;
                }
                else if (_pullUpActive)
                {
                    _holoAlertBox.SetActive(blink);
                    _holoAlertTxt.text = "PULL UP";
                    _holoAlertTxt.color = ColRed;
                    if (_holoAlertBorder != null) _holoAlertBorder.color = ColRed;
                }
                else if (_aircraft.disabled || crit > 0.68f)
                {
                    _holoAlertBox.SetActive(blink);
                    _holoAlertTxt.text = "FLCS FAIL // EJECT";
                    _holoAlertTxt.color = ColRed;
                    if (_holoAlertBorder != null) _holoAlertBorder.color = ColRed;
                }
                else if (stall > 0.45f)
                {
                    _holoAlertBox.SetActive(blink);
                    _holoAlertTxt.text = spinning ? "SPIN // OPP RUDDER" : "STALL // PUSH NOSE";
                    _holoAlertTxt.color = ColAmber;
                    if (_holoAlertBorder != null) _holoAlertBorder.color = ColAmber;
                }
                else if (_holoAlertBox.activeSelf)
                {
                    _holoAlertBox.SetActive(false);
                }
            }
        }

        private void UpdateTelemetryText()
        {
            if (_animSync == null) _animSync = _aircraft.GetComponent<KF21VisualAnimSync>();
            if (_dropTank == null) _dropTank = _aircraft.GetComponent<KF21DropTankController>();
            if (_dmgSync  == null) _dmgSync  = _aircraft.GetComponent<KF21DamageModelSync>();

            float spd = _aircraft.speed;
            float altM = Mathf.Max(0f, _aircraft.transform.position.GlobalY());
            float sos = Mathf.Max(290.0f, 340.0f - 0.005f * altM);
            float mach = spd / sos;
            float curG = Mathf.Clamp(_aircraft.gForce, 0f, 15f);
            if (curG > _peakG) _peakG = curG;
            int hdg = Mathf.RoundToInt(Mathf.Repeat(_aircraft.transform.eulerAngles.y, 360f));
            float vsi = _aircraft.rb != null ? _aircraft.rb.linearVelocity.y : 0f;
            float fuelFrac = Mathf.Clamp01(_aircraft.GetFuelLevel());

            float thr01 = _animSync != null ? Mathf.Clamp01(_animSync.ThrottleS) : 0f;
            bool abOn = thr01 > 0.80f;
            bool failL = _turbojets != null && _turbojets.Length > 0 && _turbojets[0] != null && !_turbojets[0].enabled;
            bool failR = _turbojets != null && _turbojets.Length > 1 && _turbojets[1] != null && !_turbojets[1].enabled;
            float rpmRatioL = (!failL && _turbojets != null && _turbojets.Length > 0 && _turbojets[0] != null) ? Mathf.Clamp01(_turbojets[0].GetRPMRatio()) : (failL ? 0f : thr01);
            float rpmRatioR = (!failR && _turbojets != null && _turbojets.Length > 1 && _turbojets[1] != null) ? Mathf.Clamp01(_turbojets[1].GetRPMRatio()) : (failR ? 0f : thr01);
            float thrRatioL = (!failL && _turbojets != null && _turbojets.Length > 0 && _turbojets[0] != null) ? Mathf.Clamp01(_turbojets[0].GetThrustRatio()) : (failL ? 0f : thr01);
            float thrRatioR = (!failR && _turbojets != null && _turbojets.Length > 1 && _turbojets[1] != null) ? Mathf.Clamp01(_turbojets[1].GetThrustRatio()) : (failR ? 0f : thr01);
            float n1L = failL ? 0f : Mathf.Lerp(62f, 104f, rpmRatioL);
            float n1R = failR ? 0f : Mathf.Lerp(62f, 104f, rpmRatioR);
            int egtL = failL ? 0 : Mathf.RoundToInt(420f + thrRatioL * 490f);
            int egtR = failR ? 0 : Mathf.RoundToInt(422f + thrRatioR * 490f);

            // Top Austere Master ICAWS Ribbon
            int dmg = _dmgSync != null ? _dmgSync.BrokenPartCount : 0;
            float spdBrk = _animSync != null ? _animSync.AirbrakeS : 0f;
            if (_tailHook == null && _aircraft.partLookup != null)
            {
                for (int i = 0; i < _aircraft.partLookup.Count; i++)
                {
                    var up = _aircraft.partLookup[i];
                    if (up != null) { _tailHook = up.GetComponentInChildren<TailHook>(true); if (_tailHook != null) break; }
                }
            }
            bool hookArrested = _tailHook != null && KF21Compat035Plugin.GetField<bool>(_tailHook, "hooked");
            bool hookDown = _tailHook != null && KF21Compat035Plugin.GetField<bool>(_tailHook, "deployed");
            bool missileWarn = false;
            try { missileWarn = (_missileWarning != null && _missileWarning.IsWarning()); } catch { }
            string statusTag = "NOM";
            Color statusCol = ColEmerald;
            if (missileWarn) { statusTag = "MISSILE"; statusCol = (Time.unscaledTime % 0.32f < 0.16f) ? ColRed : ColAmber; }
            else if (_pullUpActive) { statusTag = "PULL UP"; statusCol = (Time.unscaledTime % 0.28f < 0.14f) ? ColRed : ColAmber; }
            else if (dmg > 0) { statusTag = $"DMG {dmg}"; statusCol = (Time.time % 0.6f < 0.3f) ? ColRed : ColAmber; }
            else if (hookArrested) { statusTag = "ARREST"; statusCol = ColCyan; }
            else if (hookDown) { statusTag = "HOOK DN"; statusCol = ColAmber; }
            else if (spdBrk > 0.12f) { statusTag = $"BRK {Mathf.RoundToInt(spdBrk * 100f):D2}%"; statusCol = ColAmber; }

            string iasStr = $"{Mathf.RoundToInt(spd * 3.6f):D3}";
            string altStr = altM >= 10000f ? $"{altM / 1000f:F1}K" : $"{Mathf.RoundToInt(altM)}M";
            int rKmTop = Mathf.RoundToInt(_curRadarRangeM * 0.001f);

            if (_topIcawsTxt != null)    { _topIcawsTxt.text = $"ICAWS {statusTag}"; _topIcawsTxt.color = statusCol; }
            if (_topEngTxt != null)      _topEngTxt.text = $"FLCS 10G   RCS 0.10   {(abOn ? "A/B" : "MIL")}";
            if (_topTelemTopTxt != null) _topTelemTopTxt.text = $"IAS {iasStr}   M {mach:F2}   ALT {Mathf.RoundToInt(altM):D5}   +{curG:F1}G";
            if (_topTelemBotTxt != null) _topTelemBotTxt.text = $"HDG {hdg:000}   TWS {rKmTop}K   VSI {vsi:+00;-00}";

            // Live ISFD Tapes & Standby Matrix
            if (_isfdIasTxt != null) _isfdIasTxt.text = iasStr;
            if (_isfdAltTxt != null) _isfdAltTxt.text = altStr;
            if (_isfdEngLeftTxt != null && _isfdEngRightTxt != null)
            {
                int intKg = Mathf.RoundToInt(fuelFrac * 5904f);
                int extKg = (_dropTank != null && _dropTank.AttachedTankCount > 0) ? Mathf.RoundToInt(_dropTank.ExternalFuelKg) : 0;
                _isfdEngLeftTxt.text  = $"RPM L {Mathf.RoundToInt(n1L):D2}%\nEGT L {egtL:D3}C\nNOZ L {Mathf.RoundToInt(thrRatioL * 100f):D2}%\nHYD A 4000\nINT  {intKg:D4}K\nG   +{curG:F1}G";
                _isfdEngRightTxt.text = $"RPM R {Mathf.RoundToInt(n1R):D2}%\nEGT R {egtR:D3}C\nNOZ R {Mathf.RoundToInt(thrRatioR * 100f):D2}%\nHYD B 4000\nEXT  {extKg:D4}K\nM    {mach:F2}";
            }

            // Mid-Right: 4x Live Rotating 240-deg F414 Arc Dials (N1 L/R, EGT L/R) + Monotonic Per-Engine NOZ L/R!
            void UpdateDial(RectTransform needle, Image img, TextMeshProUGUI txt, float val, float minV, float maxV, bool failed, bool hot)
            {
                if (needle == null || txt == null) return;
                float f = failed ? 0f : Mathf.Clamp01((val - minV) / Mathf.Max(1f, maxV - minV));
                needle.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(+120f, -120f, f));
                Color c = failed ? ColRed : (hot ? ColAmber : ColEmerald);
                if (img != null) img.color = c;
                txt.color = failed ? ColRed : (hot ? ColAmber : ColWhite);
                txt.text = failed ? "FAIL" : $"{Mathf.RoundToInt(val)}";
            }
            UpdateDial(_dialN1L,  _dialN1LImg,  _dialN1LTxt,  n1L, 0f, 108f, failL, n1L > 99f);
            UpdateDial(_dialN1R,  _dialN1RImg,  _dialN1RTxt,  n1R, 0f, 108f, failR, n1R > 99f);
            UpdateDial(_dialEgtL, _dialEgtLImg, _dialEgtLTxt, egtL, 300f, 960f, failL, egtL > 810);
            UpdateDial(_dialEgtR, _dialEgtRImg, _dialEgtRTxt, egtR, 300f, 960f, failR, egtR > 810);

            void UpdateVertNoz(RectTransform bar, Image img, float thrust01, bool failed)
            {
                if (bar == null || img == null) return;
                float norm = failed ? 0f : Mathf.Clamp01(thrust01);
                bar.sizeDelta = new Vector2(10f, failed ? 2f : Mathf.Clamp(106f * norm, 4f, 106f));
                img.color = failed ? ColRed : (norm >= 0.88f ? ColRed : (norm >= 0.78f ? ColAmber : ColEmerald));
            }
            UpdateVertNoz(_nozBarL, _nozImgL, thrRatioL, failL);
            UpdateVertNoz(_nozBarR, _nozImgR, thrRatioR, failR);
            if (_hydTxt != null) { _hydTxt.text = dmg > 0 ? "WARN" : "4000"; _hydTxt.color = dmg > 0 ? ColAmber : ColEmerald; }

            // KF-21 Real Silhouette Fuel Cell Fills & Totals
            int intFuelKg = Mathf.RoundToInt(fuelFrac * 5904f);
            int extFuelKg = (_dropTank != null && _dropTank.AttachedTankCount > 0) ? Mathf.RoundToInt(_dropTank.ExternalFuelKg) : 0;
            if (_intFuelBar != null && _intFuelTxt != null)
            {
                _intFuelBar.sizeDelta = new Vector2(24f, 62f * fuelFrac);
                Color fc = fuelFrac > 0.25f ? ColEmerald : (fuelFrac > 0.12f ? ColAmber : ColRed);
                _intFuelImg.color = new Color(fc.r, fc.g, fc.b, 0.48f);
                _intFuelTxt.color = fuelFrac > 0.25f ? ColWhite : fc;
                _intFuelTxt.text  = $"{intFuelKg:D4}";
            }
            bool hasExt = (_dropTank != null && _dropTank.AttachedTankCount > 0 && _dropTank.MaxExternalFuelKg > 1f);
            bool jettExt = (_dropTank != null && _dropTank.HasJettisoned);
            float efNorm = hasExt ? Mathf.Clamp01(_dropTank.ExternalFuelKg / _dropTank.MaxExternalFuelKg) : 0f;
            int halfExt = hasExt ? Mathf.RoundToInt(_dropTank.ExternalFuelKg / Mathf.Max(1, _dropTank.AttachedTankCount)) : 0;
            if (_extFuelBarL != null) _extFuelBarL.sizeDelta = new Vector2(12f, 38f * efNorm);
            if (_extFuelBarR != null) _extFuelBarR.sizeDelta = new Vector2(12f, 38f * efNorm);
            string extTag = hasExt ? $"{halfExt:D4}" : (jettExt ? "JETT" : "---");
            Color extCol = hasExt ? ColCyan : (jettExt ? ColAmber : ColSlate);
            if (_extFuelLTxt != null) { _extFuelLTxt.text = extTag; _extFuelLTxt.color = extCol; }
            if (_extFuelRTxt != null) { _extFuelRTxt.text = extTag; _extFuelRTxt.color = extCol; }
            if (_totalFuelTxt != null)
            {
                _totalFuelTxt.text = $"TOT {intFuelKg + extFuelKg:D4}";
                _totalFuelTxt.color = (fuelFrac > 0.25f || hasExt) ? ColEmerald : ColAmber;
            }

            // Bottom 5 Discrete Military Annunciators
            if (_animSync != null)
            {
                bool gDn = _animSync.GearRetractT < 0.5f;
                if (_pillGear != null) { _pillGear.text = gDn ? "GEAR" : "G-UP"; _pillGear.color = gDn ? ColEmerald : ColSlate; }
                if (_pillFlap != null) { _pillFlap.text = $"FL{Mathf.RoundToInt(_animSync.FlapDeg):D2}"; _pillFlap.color = _animSync.FlapDeg > 3f ? ColCyan : ColSlate; }
                if (_pillBrk  != null) { _pillBrk.color = (_animSync.BrakeS > 0.12f || spdBrk > 0.12f) ? ColAmber : ColSlate; }
                if (_pillHook != null) { _pillHook.text = hookArrested ? "ARST" : "HOOK"; _pillHook.color = hookArrested ? ColCyan : (hookDown ? ColAmber : ColSlate); }
                if (_pillAb   != null) { _pillAb.text = abOn ? "A/B" : "MIL"; _pillAb.color = abOn ? ColRed : ColEmerald; }
            }

            // Far-Right: Pure Wireframe MIL-STD 12-Station SMS Update!
            var wm = _aircraft.weaponManager;
            string curShort = wm != null && wm.currentWeaponStation != null && wm.currentWeaponStation.WeaponInfo != null
                ? wm.currentWeaponStation.WeaponInfo.shortName : "";
            bool armed = !string.IsNullOrEmpty(curShort);
            if (_smsArmBadgeTxt != null) { _smsArmBadgeTxt.text = armed ? "ARM" : "SAFE"; _smsArmBadgeTxt.color = armed ? ColAmber : ColEmerald; }
            if (_smsSelTxt != null)
            {
                _smsSelTxt.text = armed ? $"{curShort}  [{wm.currentWeaponStation.GetAmmoReadout()}]" : "SAFE";
                _smsSelTxt.color = armed ? ColAmber : ColEmerald;
            }
            if (_smsBayTxt != null)
            {
                string hk = hookArrested ? "ARST" : (hookDown ? "DOWN" : "UP");
                string gunAmmo = "---";
                if (wm != null && wm.hardpointSets != null && wm.hardpointSets.Length > 0 && wm.hardpointSets[0] != null)
                {
                    var hs0 = wm.hardpointSets[0];
                    if (hs0.hardpoints != null && hs0.hardpoints.Count > 0 && hs0.hardpoints[0] != null && hs0.hardpoints[0].transform != null)
                    {
                        var gw = hs0.hardpoints[0].transform.GetComponentInChildren<Weapon>(true);
                        if (gw != null) gunAmmo = gw.ammo.ToString("D3");
                    }
                }
                _smsBayTxt.text = $"BAY RDY\nGUN {gunAmmo}\nHOOK {hk}";
            }

            // Read REAL live FlareEjector ammo & RadarJammer status (fixes 00/00 display!)
            if (_smsCmTxt != null)
            {
                int flCur = 0, flMax = 0;
                if (_flareEjectors == null || _flareEjectors.Length == 0)
                    _flareEjectors = _aircraft.GetComponentsInChildren<FlareEjector>(true);
                if (_flareEjectors != null)
                {
                    for (int i = 0; i < _flareEjectors.Length; i++)
                    {
                        var fe = _flareEjectors[i];
                        if (fe == null) continue;
                        flCur += fe.GetAmmo();
                        flMax += fe.GetMaxAmmo();
                    }
                }
                if (flMax <= 0 && _aircraft.countermeasureManager != null)
                {
                    try
                    {
                        if (_aircraft.countermeasureManager.TryGetFlareEjector(out var fe) && fe != null)
                        {
                            flCur = fe.GetAmmo();
                            flMax = fe.GetMaxAmmo();
                        }
                    }
                    catch { }
                }
                bool hasJam = (_radarJammers != null && _radarJammers.Length > 0);
                bool jamOn = false;
                if (hasJam)
                {
                    for (int i = 0; i < _radarJammers.Length; i++)
                        if (_radarJammers[i] != null && _radarJammers[i].enabled && _radarJammers[i].gameObject.activeInHierarchy) { jamOn = true; break; }
                }
                string flStr = flMax > 0 ? $"FLARE {flCur:D2}/{flMax:D2}" : "FLARE  --";
                string ecmStr = hasJam ? (jamOn ? "ECM   READY" : "ECM   STBY") : "ECM   NONE";
                _smsCmTxt.text  = $"{flStr}\n{ecmStr}";
                _smsCmTxt.color = (flMax > 0 && flCur == 0) ? ColRed : ((flMax > 0 && flCur <= flMax / 4) ? ColAmber : ColEmerald);
            }

            // Update 6-Set text list + ALL 12 Symmetrical Physical KF-21 Stations (4 Left + 4 Belly + 4 Right!)
            if (wm != null && wm.hardpointSets != null)
            {
                string[] tags = { "00 GUN", "01 BLY", "02 W-R", "03 M-I", "04 M-O", "05 TIP" };
                for (int i = 0; i < 6 && i < wm.hardpointSets.Length; i++)
                {
                    var hs = wm.hardpointSets[i];
                    var mnt = hs != null ? hs.mount.WeaponMount : null;
                    string label = mnt != null ? (mnt.mountName ?? mnt.jsonKey) : "EMPTY";
                    if (label.Length > 8) label = label.Substring(0, 8);
                    if (i == 2 && _dropTank != null && _dropTank.HasJettisoned) label = "JETT";
                    bool isSel = mnt != null && armed && mnt.info != null && mnt.info.shortName == curShort;
                    if (_smsMiniRows[i] != null)
                    {
                        _smsMiniRows[i].text  = $"{tags[i]} {label}";
                        _smsMiniRows[i].color = isSel ? ColAmber : (mnt != null ? ColEmerald : ColSlate);
                    }
                }

                // Helper: inspect exact per-hardpoint ammo sorted left->right by local X!
                void UpdatePairOrBelly(int setIdx, int[] uiSlots)
                {
                    bool setMounted = false;
                    bool isSel = false;
                    bool isTankStyle = false;
                    _hpSortBuf.Clear();
                    if (setIdx < wm.hardpointSets.Length && wm.hardpointSets[setIdx] != null)
                    {
                        var hs = wm.hardpointSets[setIdx];
                        var mnt = hs.mount.WeaponMount;
                        setMounted = (mnt != null);
                        if (setIdx == 2 && _dropTank != null && _dropTank.HasJettisoned) setMounted = false;
                        if (setMounted)
                        {
                            if (armed && mnt.info != null && mnt.info.shortName == curShort) isSel = true;
                            string mn = (mnt.mountName ?? mnt.jsonKey ?? "").ToLowerInvariant();
                            if (mn.Contains("tank") || mn.Contains("drop") || mn.Contains("pod") || mn.Contains("pab") || mn.Contains("gbu"))
                                isTankStyle = true;
                        }
                        if (hs.hardpoints != null)
                        {
                            for (int h = 0; h < hs.hardpoints.Count; h++)
                                if (hs.hardpoints[h] != null) _hpSortBuf.Add(hs.hardpoints[h]);
                            _hpSortBuf.Sort((a, b) =>
                            {
                                float ax = _aircraft.transform.InverseTransformPoint(a.transform.position).x;
                                float bx = _aircraft.transform.InverseTransformPoint(b.transform.position).x;
                                return ax.CompareTo(bx); // Unity -X = Left Wing -> +X = Right Wing!
                            });
                        }
                    }

                    for (int k = 0; k < uiSlots.Length; k++)
                    {
                        int slot = uiSlots[k];
                        bool hasAmmo = setMounted;
                        if (setMounted && k < _hpSortBuf.Count)
                        {
                            if (setIdx == 2 && isTankStyle && _dropTank != null)
                            {
                                hasAmmo = (_dropTank.AttachedTankCount > 0 && !_dropTank.HasJettisoned);
                            }
                            else
                            {
                                var hpT = _hpSortBuf[k].transform;
                                if (hpT != null)
                                {
                                    var wps = hpT.GetComponentsInChildren<Weapon>(true);
                                    if (wps != null && wps.Length > 0)
                                    {
                                        int sumAmmo = 0;
                                        for (int wi = 0; wi < wps.Length; wi++)
                                            if (wps[wi] != null) sumAmmo += wps[wi].ammo;
                                        hasAmmo = (sumAmmo > 0);
                                    }
                                }
                            }
                        }
                        Color col = !hasAmmo
                            ? new Color(0.08f, 0.16f, 0.12f, 0.42f)
                            : (isSel ? ColAmber : ColEmerald);
                        if (_smsMslIcon[slot] != null)
                        {
                            _smsMslIcon[slot].sprite = isTankStyle ? _tankSprite : _missileSprite;
                            _smsMslIcon[slot].color  = col;
                        }
                        if (_smsStaDot[slot] != null) _smsStaDot[slot].color = col;
                    }
                }

                // Exact 100% symmetrical physical KF-21 wing + belly station mapping:
                UpdatePairOrBelly(5, new[] { 0, 11 });          // Set 5: L-TIP (0) & R-TIP (11)
                UpdatePairOrBelly(4, new[] { 1, 10 });          // Set 4: L-OUT (1) & R-OUT (10)
                UpdatePairOrBelly(3, new[] { 2, 9 });           // Set 3: L-IN  (2) & R-IN  (9)
                UpdatePairOrBelly(2, new[] { 3, 8 });           // Set 2: L-ROOT(3) & R-ROOT(8)
                UpdatePairOrBelly(1, new[] { 4, 5, 6, 7 });     // Set 1: 4x Semi-Recessed Belly (4,5,6,7)
            }
        }

        private static void UpdateNozzleBar(RectTransform bar, Image img, TextMeshProUGUI txt, float rad, bool failed)
        {
            if (bar == null || img == null || txt == null) return;
            if (failed) { bar.sizeDelta = new Vector2(0f, 13f); txt.text = "FAIL"; txt.color = ColRed; return; }
            float norm = Mathf.InverseLerp(0.74f, 1.20f, rad);
            bar.sizeDelta = new Vector2(Mathf.Clamp(236f * norm, 8f, 236f), 13f);
            Color c = rad >= 1.06f ? ColRed : (rad <= 0.88f ? ColCyan : ColEmerald);
            img.color = c; txt.color = c; txt.text = $"{Mathf.RoundToInt(rad * 100f)}%";
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++) SetLayerRecursive(t.GetChild(i).gameObject, layer);
        }

        private static void AssignTex(Material mat, string prop, Texture tex, Vector2 scale, Vector2 offset)
        {
            if (!mat.HasProperty(prop)) return;
            mat.SetTexture(prop, tex);
            mat.SetTextureScale(prop, scale);
            mat.SetTextureOffset(prop, offset);
        }

        private static void ComputeUvOrientation(MeshRenderer mr, Transform aircraftRoot, out Vector2 scale, out Vector2 offset)
        {
            scale = Vector2.one; offset = Vector2.zero;
            try
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) return;
                var verts = mf.sharedMesh.vertices; var uvs = mf.sharedMesh.uv;
                if (verts == null || uvs == null || verts.Length == 0 || uvs.Length != verts.Length) return;
                float minX = 1e9f, maxX = -1e9f, minY = 1e9f, maxY = -1e9f;
                Vector2 uvMinX = Vector2.zero, uvMaxX = Vector2.zero, uvMinY = Vector2.zero, uvMaxY = Vector2.zero;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 rp = aircraftRoot.InverseTransformPoint(mr.transform.TransformPoint(verts[i]));
                    if (rp.x < minX) { minX = rp.x; uvMinX = uvs[i]; }
                    if (rp.x > maxX) { maxX = rp.x; uvMaxX = uvs[i]; }
                    if (rp.y < minY) { minY = rp.y; uvMinY = uvs[i]; }
                    if (rp.y > maxY) { maxY = rp.y; uvMaxY = uvs[i]; }
                }
                if (uvMaxX.x < uvMinX.x) { scale.x = -1f; offset.x = 1f; }
                if (uvMaxY.y < uvMinY.y) { scale.y = -1f; offset.y = 1f; }
            }
            catch { }
        }

        private static void AddBorder(RectTransform parent, Vector2 size, Color col, float t)
        {
            float hw = size.x * 0.5f, hh = size.y * 0.5f;
            CreatePanel(parent, "B_T", new Vector2(0f, +hh - t * 0.5f), new Vector2(size.x, t), col);
            CreatePanel(parent, "B_B", new Vector2(0f, -hh + t * 0.5f), new Vector2(size.x, t), col);
            CreatePanel(parent, "B_L", new Vector2(-hw + t * 0.5f, 0f), new Vector2(t, size.y), col);
            CreatePanel(parent, "B_R", new Vector2(+hw - t * 0.5f, 0f), new Vector2(t, size.y), col);
        }

        private void BuildLiveIsfdPanels(RectTransform isfdRoot, TMP_FontAsset font)
        {
            // Left Square ISFD (228x228 centered at x=-128): Pure-Black OLED Twin-F414 Engine Matrix
            var leftBg = CreatePanel(isfdRoot, "ISFD_LeftBg", new Vector2(-128f, 0f), new Vector2(228f, 228f), new Color(0.006f, 0.014f, 0.018f, 1f)).rectTransform;
            AddBorder(leftBg, new Vector2(228f, 228f), ColEmerald, 2f);
            CreateText(leftBg, "L_Hdr", new Vector2(0f, 96f), new Vector2(216f, 22f), font, 14f, ColCyan, TextAlignmentOptions.Center, "ENG / SYS STANDBY");
            _isfdEngLeftTxt  = CreateText(leftBg, "L_Col1", new Vector2(-54f, -10f), new Vector2(106f, 196f), font, 14f, ColWhite,   TextAlignmentOptions.Left, "RPM L 84%\nEGT L 610C\nNOZ L 78%\nHYD A 4000\nINT  5904K\nG   +1.0G");
            _isfdEngRightTxt = CreateText(leftBg, "L_Col2", new Vector2(+54f, -10f), new Vector2(106f, 196f), font, 14f, ColEmerald, TextAlignmentOptions.Left, "RPM R 84%\nEGT R 612C\nNOZ R 78%\nHYD B 4000\nEXT  2200K\nM    0.00");

            // Right Square ISFD (228x228 centered at x=+128): Crisp F-35 Blue-Sky / Ochre-Brown-Ground Artificial Horizon!
            var rightClip = CreatePanel(isfdRoot, "ISFD_RightClip", new Vector2(+128f, 0f), new Vector2(228f, 228f), Color.black).rectTransform;
            rightClip.gameObject.AddComponent<RectMask2D>();
            var hor = new GameObject("ISFD_Horizon", typeof(RectTransform));
            hor.layer = StudioLayer;
            _isfdHorizonRt = hor.GetComponent<RectTransform>();
            _isfdHorizonRt.SetParent(rightClip, false);
            _isfdHorizonRt.sizeDelta = new Vector2(440f, 440f);
            CreatePanel(_isfdHorizonRt, "ISFD_Sky", new Vector2(0f, +110f), new Vector2(440f, 220f), new Color(0.10f, 0.44f, 0.86f, 1f));
            CreatePanel(_isfdHorizonRt, "ISFD_Gnd", new Vector2(0f, -110f), new Vector2(440f, 220f), new Color(0.56f, 0.36f, 0.12f, 1f));
            CreatePanel(_isfdHorizonRt, "ISFD_HorLine", Vector2.zero, new Vector2(440f, 3f), Color.white);
            foreach (float py in new[] { -60f, -30f, +30f, +60f })
            {
                float w = Mathf.Abs(py) > 40f ? 62f : 34f;
                CreatePanel(_isfdHorizonRt, "ISFD_Rung", new Vector2(0f, py), new Vector2(w, 2f), Color.white);
            }
            CreatePanel(rightClip, "ISFD_WingL", new Vector2(-28f, 0f), new Vector2(28f, 3.5f), ColAmber);
            CreatePanel(rightClip, "ISFD_TabL",  new Vector2(-15f, -5f), new Vector2(3.5f, 10f), ColAmber);
            CreatePanel(rightClip, "ISFD_WingR", new Vector2(+28f, 0f), new Vector2(28f, 3.5f), ColAmber);
            CreatePanel(rightClip, "ISFD_TabR",  new Vector2(+15f, -5f), new Vector2(3.5f, 10f), ColAmber);
            CreatePanel(rightClip, "ISFD_Dot",   Vector2.zero, new Vector2(5f, 5f), ColAmber);
            CreatePanel(rightClip, "ISFD_SpdTape", new Vector2(-92f, 0f), new Vector2(44f, 228f), new Color(0.02f, 0.04f, 0.06f, 0.82f));
            CreatePanel(rightClip, "ISFD_AltTape", new Vector2(+92f, 0f), new Vector2(44f, 228f), new Color(0.02f, 0.04f, 0.06f, 0.82f));
            CreatePanel(rightClip, "ISFD_HdgBar",  new Vector2(0f, -101f), new Vector2(140f, 22f), new Color(0.02f, 0.04f, 0.06f, 0.86f));
            _isfdIasTxt = CreateText(rightClip, "ISFD_IAS", new Vector2(-92f, 0f),  new Vector2(44f, 26f),  font, 16f, ColEmerald, TextAlignmentOptions.Center, "000");
            _isfdAltTxt = CreateText(rightClip, "ISFD_ALT", new Vector2(+92f, 0f),  new Vector2(44f, 26f),  font, 15f, ColEmerald, TextAlignmentOptions.Center, "0M");
            _isfdHdgTxt = CreateText(rightClip, "ISFD_HDG", new Vector2(0f, -101f), new Vector2(132f, 22f), font, 14f, ColCyan,    TextAlignmentOptions.Center, "HDG 360");
            AddBorder(rightClip, new Vector2(228f, 228f), ColEmerald, 2f);

            // Cracked ISFD Glass Overlay (transparent when healthy, fades in on heavy cockpit/airframe damage!)
            _isfdCrackImg = CreatePanel(isfdRoot, "ISFD_Crack", Vector2.zero, new Vector2(IsfdW, IsfdH), new Color(1f, 1f, 1f, 0f));
            _isfdCrackImg.sprite = _crackedOledSprite;

            foreach (var t in isfdRoot.GetComponentsInChildren<TextMeshProUGUI>(true))
                t.fontStyle = FontStyles.Bold;
        }

        private static void ComposeSubRectUv(float rx, float ry, float rw, float rh, Vector2 flipScale, Vector2 flipOffset, out Vector2 scale, out Vector2 offset)
        {
            scale  = new Vector2(rw * flipScale.x, rh * flipScale.y);
            offset = new Vector2(rx + rw * flipOffset.x, ry + rh * flipOffset.y);
        }

        private void OnDestroy()
        {
            SyncDisplayOnlyCockpitHud(false);
            if (_ladRt != null) { _ladRt.Release(); Destroy(_ladRt); }
            if (_ladMat != null) Destroy(_ladMat);
            if (_isfdMat != null) Destroy(_isfdMat);
            if (_holoMat != null) Destroy(_holoMat);
            if (_holoMesh != null) Destroy(_holoMesh);
            if (_cockpitBounceLight != null) Destroy(_cockpitBounceLight.gameObject);
            if (_studioRoot != null) Destroy(_studioRoot);
        }

        // =====================================================================
        // DISPLAY-ONLY COCKPIT HUD ENFORCEMENT:
        //   Hides ALL floating outer vanilla PhysicalHUD gauges (fuel/throttle arcs,
        //   floating side speed/alt/G/gear text, oversized vanilla pitch ladder &
        //   compass that poke outside the glass) ONLY in KF-21 1st-person cockpit!
        //   Keeps collimated FPM (-o-), waterline (-W-), weapon reticles & 3D target
        //   diamonds 100% active, and restores EVERYTHING cleanly on exit/3rd-person!
        // =====================================================================
        private void SyncDisplayOnlyCockpitHud(bool inKf21Cockpit)
        {
            if (!_outerHudSearched && inKf21Cockpit)
            {
                _outerHudSearchTimer += Time.unscaledDeltaTime;
                if (_outerHudSearchTimer < 0.25f) return;
                _outerHudSearchTimer = 0f;
                try
                {
                    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                    void CacheTr(List<(Transform tr, Vector3 origScale)> list, Transform t)
                    {
                        if (t == null) return;
                        for (int i = 0; i < list.Count; i++)
                            if (list[i].tr == t) return;
                        list.Add((t, t.localScale));
                    }

                    // 1. Fixed forward HUD elements replaced inside HUD glass (oversized vanilla pitch ladder & compass tape)
                    var centerType = Type.GetType("NuclearOption.PhysicalHUD.PhysicalHUDCenter, Assembly-CSharp");
                    if (centerType != null)
                    {
                        var c = UnityEngine.Object.FindFirstObjectByType(centerType, FindObjectsInactive.Include);
                        if (c != null)
                        {
                            var fPitch = centerType.GetField("pitchLadderGimbal", flags);
                            var fComp  = centerType.GetField("compassTapeRenderer", flags);
                            var fIdx   = centerType.GetField("compassIndexRenderer", flags);
                            if (fPitch != null) CacheTr(_vanillaFixedHudTrs, fPitch.GetValue(c) as Transform);
                            if (fComp  != null) { var mr = fComp.GetValue(c) as MeshRenderer; if (mr != null) CacheTr(_vanillaFixedHudTrs, mr.transform); }
                            if (fIdx   != null) { var mr = fIdx.GetValue(c) as MeshRenderer;  if (mr != null) CacheTr(_vanillaFixedHudTrs, mr.transform); }
                        }
                    }

                    // 2. Partition PhysicalHUDApp gauges into:
                    //    - HMD-Dockable (DockToVisorWhenOffBoresight == true): hidden forward, restored seamlessly on HMD (头瞄)!
                    //    - Fixed Cockpit-Side (DockToVisorWhenOffBoresight == false): hidden forward (replaced in HUD/LAD/ISFD)!
                    var appMgrType = Type.GetType("NuclearOption.PhysicalHUD.PhysicalHUDAppManager, Assembly-CSharp");
                    var appBaseType = Type.GetType("NuclearOption.PhysicalHUD.PhysicalHUDApp, Assembly-CSharp");
                    if (appMgrType != null)
                    {
                        var mgr = UnityEngine.Object.FindFirstObjectByType(appMgrType, FindObjectsInactive.Include) as Component;
                        if (mgr != null)
                        {
                            _physAppMgr = mgr;
                            _fDockProgress  = appMgrType.GetField("dockProgress", flags);
                            _fIsDockedToHmd = appMgrType.GetField("isDockedToHmd", flags);
                            var mAllowDock  = appMgrType.GetMethod("SetVisorDockingAllowed", flags);
                            if (mAllowDock != null) { try { mAllowDock.Invoke(mgr, new object[] { true }); } catch { } }

                            var fApps = appMgrType.GetField("apps", flags);
                            var apps = fApps != null ? fApps.GetValue(mgr) as Array : null;
                            var pDock = appBaseType != null ? appBaseType.GetProperty("DockToVisorWhenOffBoresight", flags) : null;
                            var fDock = appBaseType != null ? appBaseType.GetField("dockToVisorWhenOffBoresight", flags) : null;
                            if (apps != null && apps.Length > 0)
                            {
                                for (int i = 0; i < apps.Length; i++)
                                {
                                    var app = apps.GetValue(i) as Component;
                                    if (app == null) continue;
                                    string tn = app.GetType().Name;
                                    if (tn == "PhysicalLoadingScreen" || tn == "PhysicalTargetScreen") continue;
                                    bool dockable = false;
                                    try
                                    {
                                        if (pDock != null) dockable = (bool)pDock.GetValue(app);
                                        else if (fDock != null) dockable = (bool)fDock.GetValue(app);
                                    }
                                    catch { }
                                    CacheTr(dockable ? _vanillaHmdDockableTrs : _vanillaFixedHudTrs, app.transform);
                                }
                            }
                        }
                    }

                    if (_vanillaFixedHudTrs.Count > 0 || _vanillaHmdDockableTrs.Count > 0)
                        _outerHudSearched = true;
                }
                catch { }
            }

            if (_vanillaFixedHudTrs.Count == 0 && _vanillaHmdDockableTrs.Count == 0) return;

            if (inKf21Cockpit)
            {
                if (!_outerHudHidden)
                {
                    _outerHudHidden = true;
                    for (int i = 0; i < _vanillaFixedHudTrs.Count; i++)
                    {
                        var tr = _vanillaFixedHudTrs[i].tr;
                        if (tr != null) tr.localScale = Vector3.zero;
                    }
                    _lastHmdScale = -1f;
                }

                // Live HMD (头瞄) Visor Docking Sync:
                //   Forward view (looking through HUD glass) -> 0.0 (100% display-only!)
                //   Off-boresight HMD view (head turned away) -> smoothly scales to 1.0 so FULL HMD visor works!
                float dockProg = 0f;
                bool isDocked = false;
                if (_physAppMgr != null)
                {
                    try
                    {
                        if (_fDockProgress != null) dockProg = (float)_fDockProgress.GetValue(_physAppMgr);
                        if (_fIsDockedToHmd != null) isDocked = (bool)_fIsDockedToHmd.GetValue(_physAppMgr);
                    }
                    catch { }
                }
                // Also fallback to camera look-angle off aircraft nose in case visor docking is transitioning!
                if (Camera.main != null && _aircraft != null)
                {
                    float lookOffDeg = Vector3.Angle(_aircraft.transform.forward, Camera.main.transform.forward);
                    if (lookOffDeg > 22f)
                        dockProg = Mathf.Max(dockProg, Mathf.InverseLerp(22f, 34f, lookOffDeg));
                }

                float hmdVis = isDocked ? Mathf.Max(dockProg, 1f) : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.78f, dockProg));
                if (Mathf.Abs(hmdVis - _lastHmdScale) > 0.01f)
                {
                    _lastHmdScale = hmdVis;
                    for (int i = 0; i < _vanillaHmdDockableTrs.Count; i++)
                    {
                        var (tr, orig) = _vanillaHmdDockableTrs[i];
                        if (tr != null) tr.localScale = orig * hmdVis;
                    }
                }
            }
            else if (_outerHudHidden)
            {
                _outerHudHidden = false;
                _lastHmdScale = -1f;
                for (int i = 0; i < _vanillaFixedHudTrs.Count; i++)
                {
                    var (tr, orig) = _vanillaFixedHudTrs[i];
                    if (tr != null) tr.localScale = orig;
                }
                for (int i = 0; i < _vanillaHmdDockableTrs.Count; i++)
                {
                    var (tr, orig) = _vanillaHmdDockableTrs[i];
                    if (tr != null) tr.localScale = orig;
                }
            }
        }

        // =====================================================================
        // NATIVE 0.35 PHYSICAL HUD SOFTWARE LOADER DRIVER
        // =====================================================================
        private float _physLoadSearchTimer;
        private float _physLoadSearchElapsed;

        private void UpdatePhysicalHudLoader(float udt)
        {
            if (_physLoadDone) return;

            if (_physLoadComp == null)
            {
                _physLoadSearchElapsed += udt;
                if (_physLoadSearchElapsed > 10f) { _physLoadDone = true; return; }
                _physLoadSearchTimer += udt;
                if (_physLoadSearched && _physLoadSearchTimer < 0.25f) return;
                _physLoadSearchTimer = 0f;
                _physLoadSearched = true;

                var plsType = System.Type.GetType("NuclearOption.PhysicalHUD.PhysicalLoadingScreen, Assembly-CSharp");
                if (plsType == null) { _physLoadDone = true; return; }

                var found = UnityEngine.Object.FindFirstObjectByType(plsType, FindObjectsInactive.Include) as MonoBehaviour;
                if (found == null) return;

                _physLoadComp = found;
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                var fTxt = plsType.GetField("appNameText", flags);
                _physLoadText = fTxt != null ? fTxt.GetValue(found) as TMP_Text : found.GetComponentInChildren<TMP_Text>(true);
                _physSetProgress = plsType.GetMethod("SetProgress", flags);
                _physIsPlayingProp = plsType.GetProperty("IsPlaying", flags);

                var fBar = plsType.GetField("loadingBarFill", flags);
                var fScale = plsType.GetField("initialBarScale", flags);
                var fPos = plsType.GetField("initialBarPosition", flags);
                var barRend = fBar != null ? fBar.GetValue(found) as MeshRenderer : null;
                if (barRend != null && fScale != null && fPos != null)
                {
                    Vector3 curInit = (Vector3)fScale.GetValue(found);
                    if (curInit.sqrMagnitude < 1e-6f)
                    {
                        fScale.SetValue(found, barRend.transform.localScale);
                        fPos.SetValue(found, barRend.transform.localPosition);
                    }
                }

                if (!found.gameObject.activeSelf) found.gameObject.SetActive(true);
                _physLoadActive = true;
                _physLoadTime = 0f;
                _physLoadLastIdx = -1;
                if (_physIsPlayingProp != null && _physIsPlayingProp.CanWrite)
                {
                    try { _physIsPlayingProp.SetValue(found, true); } catch { }
                }
            }

            if (!_physLoadActive || _physLoadComp == null) return;

            _physLoadTime += udt;
            const float stepDur = 0.38f;
            float loadEnd = HudBootApps.Length * stepDur;
            float totalDur = loadEnd + 0.55f;

            int idx = Mathf.Clamp((int)(_physLoadTime / stepDur), 0, HudBootApps.Length - 1);
            if (idx != _physLoadLastIdx && _physLoadText != null)
            {
                _physLoadLastIdx = idx;
                _physLoadText.text = $"[{HudBootApps[idx]}]";
            }

            float prog = Mathf.Clamp01(_physLoadTime / loadEnd);
            if (_physSetProgress != null)
            {
                try { _physSetProgress.Invoke(_physLoadComp, new object[] { prog }); } catch { }
            }

            if (_physLoadTime >= totalDur)
            {
                _physLoadActive = false;
                _physLoadDone = true;
                if (_physIsPlayingProp != null && _physIsPlayingProp.CanWrite)
                {
                    try { _physIsPlayingProp.SetValue(_physLoadComp, false); } catch { }
                }
                _physLoadComp.gameObject.SetActive(false);

                try
                {
                    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                    var rootType = System.Type.GetType("NuclearOption.PhysicalHUD.PhysicalHUDRoot, Assembly-CSharp");
                    if (rootType != null)
                    {
                        var hudRoot = UnityEngine.Object.FindFirstObjectByType(rootType, FindObjectsInactive.Include);
                        var mOverlays = rootType.GetMethod("SetOverlaysActive", flags);
                        if (hudRoot != null && mOverlays != null) mOverlays.Invoke(hudRoot, new object[] { true });
                    }
                    var appMgrType = System.Type.GetType("NuclearOption.PhysicalHUD.PhysicalHUDAppManager, Assembly-CSharp");
                    if (appMgrType != null)
                    {
                        var appMgr = UnityEngine.Object.FindFirstObjectByType(appMgrType, FindObjectsInactive.Include);
                        var mDock = appMgrType.GetMethod("SetVisorDockingAllowed", flags);
                        if (appMgr != null && mDock != null) mDock.Invoke(appMgr, new object[] { true });
                    }
                }
                catch { }
                KF21Compat035Plugin.Log?.LogInfo("[KF21HUD] Completed 8-module KF-21 avionics software loader & dismissed HUD box cleanly!");
            }
        }
    }
}
