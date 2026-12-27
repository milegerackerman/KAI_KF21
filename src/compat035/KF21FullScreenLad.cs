using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KF21Compat035
{
    // =========================================================================
    // 100% CUSTOM EDGE-TO-EDGE 20"x8" KAI KF-21 PANORAMIC LAD (1536x614, 2.5:1)
    //   - Completely removes ALL vanilla TacScreen UI widgets!
    //   - Single Camera + Single RenderTexture rendered on-demand at 25 Hz (30 Hz in boot)
    //     -> 3x fewer camera passes, >55% lower GPU cost, 100% edge-to-edge fill!
    //   - Seamlessly embeds native TargetCam / LandingCam into Columns 1-2 when active
    //     (while keeping Top Ribbon + Col 3 AESA Radar + Col 4 PFD/HSI 100% live!)
    //   - Zero-GC Pooled Live AESA Radar PPI (UnitRegistry + Locked Target Diamond + RWR)
    //   - Crisp Geometric Cyan-Sky / Warm-Amber-Ground PFD ADI + Rotating HSI Rose
    //   - 3.5s Unbroken Widescreen KAI KF-21 "BORAMAE" Boot-Up Animation
    //   - Performance-Optimized Day/Night Adaptive Cool-Blue / Warm-Amber Cockpit Lighting!
    // =========================================================================
    public class KF21LadMfdController : MonoBehaviour
    {
        private const int StudioLayer = 16;
        private const float ScreenW = 1536f;
        private const float ScreenH = 614f;
        private const float IsfdW = 512f;
        private const float IsfdH = 256f;
        private const float AtlasH = ScreenH + IsfdH; // 870px: Top 614px = 20"x8" LAD | Bottom-left 512x256 = LIVE ISFD! (ZERO extra cameras!)
        private const float BootDuration = 3.50f;
        private const int MaxRadarBlips = 28;
        private const float RadarRangeMeters = 90000f;
        private const float RadarRadiusPx = 190f;

        private static readonly Color ColBgOled    = new Color(0.010f, 0.022f, 0.036f, 1.00f);
        private static readonly Color ColHeaderBg  = new Color(0.022f, 0.068f, 0.118f, 0.96f);
        private static readonly Color ColCyan      = new Color(0.18f,  0.90f,  1.00f,  1.00f);
        private static readonly Color ColCyanDim   = new Color(0.14f,  0.62f,  0.76f,  0.55f);
        private static readonly Color ColEmerald   = new Color(0.24f,  1.00f,  0.54f,  1.00f);
        private static readonly Color ColAmber     = new Color(1.00f,  0.72f,  0.18f,  1.00f);
        private static readonly Color ColRed       = new Color(1.00f,  0.24f,  0.26f,  1.00f);
        private static readonly Color ColSlate     = new Color(0.32f,  0.46f,  0.58f,  0.72f);
        private static readonly Color ColSkyCyan   = new Color(0.10f,  0.68f,  0.88f,  1.00f);
        private static readonly Color ColGndAmber  = new Color(0.76f,  0.44f,  0.14f,  1.00f);

        private Aircraft _aircraft;
        private KF21VisualAnimSync _animSync;
        private KF21DropTankController _dropTank;
        private KF21DamageModelSync _dmgSync;
        private Turbojet[] _turbojets;
        private TailHook _tailHook;
        private Material _srcScreenMat;
        private GameObject _studioRoot;
        private Camera _ladCam;
        private RenderTexture _ladRt;
        private Material _ladMat;
        private Material _isfdMat;
        private Sprite _circleSprite;
        private Sprite _ringSprite;

        // Live Twin Square ISFD (Left Engine Matrix + Right Blue-Sky / Green-Ground Standby Artificial Horizon!)
        private RectTransform _isfdHorizonRt;
        private TextMeshProUGUI _isfdIasTxt, _isfdAltTxt, _isfdHdgTxt;
        private TextMeshProUGUI _isfdEngLeftTxt, _isfdEngRightTxt;

        // Embedded Native TargetCam / LandingCam inside Columns 1-2
        private GameObject _targetCamGo, _landingCamGo;
        private GameObject _pipFrameGo;

        // Top Unified Ribbon
        private TextMeshProUGUI _topLeftTxt, _topMachTxt, _topGTxt, _topHdgAltTxt;
        private TextMeshProUGUI _topEngLTxt, _topEngRTxt, _topHealthTxt;

        // Col 1: 6-Station SMS
        private TextMeshProUGUI _smsSelTxt;
        private readonly TextMeshProUGUI[] _smsRows = new TextMeshProUGUI[6];
        private readonly Image[] _smsRowBg = new Image[6];

        // Col 2: Fuel, Dual Nozzle Bars & Mode Pills
        private RectTransform _intFuelBar, _extFuelBar, _nozBarL, _nozBarR;
        private Image _intFuelImg, _extFuelImg, _nozImgL, _nozImgR;
        private TextMeshProUGUI _intFuelTxt, _extFuelTxt, _nozTxtL, _nozTxtR, _col2SysTxt;
        private TextMeshProUGUI _pillGear, _pillFlap, _pillBrk, _pillAb;

        // Col 3: Zero-GC Pooled Live AESA Radar PPI + RWR
        private RectTransform _radarSweep;
        private TextMeshProUGUI _radarHdrTxt, _rwrTxt;
        private readonly RectTransform[] _blipRt = new RectTransform[MaxRadarBlips];
        private readonly Image[] _blipImg = new Image[MaxRadarBlips];
        private RectTransform _lockBoxRt;
        private float _sweepAngle;
        private float _sweepDir = 1f;
        private float _radarScanTimer;

        // Col 4: Geometric PFD Artificial Horizon + HSI Compass Rose
        private RectTransform _adiHorizonRt;
        private TextMeshProUGUI _pfdIasTxt, _pfdAltTxt, _pfdVsiTxt, _pfdPeakGTxt, _hsiHdgTxt;
        private RectTransform _hsiRoseRt;

        // 3.5s Widescreen Full-Canvas Boot Animation
        private bool _bootActive;
        private float _bootTime;
        private CanvasGroup _bootCg;
        private RectTransform _bootScanLine, _bootPowerLine, _bootProgFill, _bootCalFill;
        private TextMeshProUGUI _bootTitle, _bootPct, _bootPostL, _bootPostR;

        // Performance-Optimized Day/Night Adaptive Cockpit Lighting (10 Hz, 0 shadow cost!)
        private Light _cockpitBounceLight;
        private readonly List<(Material mat, Color baseEm, int kind)> _backlitMats = new List<(Material, Color, int)>(); // 0=coolPanel, 1=warmLamp/LED, 2=mirror
        private float _lightTimer;
        private float _nightFactor;

        // Native 0.35 PhysicalLoadingScreen Software Loader Driver (replaces stuck [VeryLongAndVeryCoolAppName!)
        private static readonly string[] HudBootApps = {
            "KAI_OFPS_BLK1_OS",
            "HANWHA_AESA_MFR",
            "GE_F414_FADEC_BUS",
            "FBW_9G_ENVELOPE",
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
            // Guard: NEVER allocate 1536x614 RenderTexture / studio camera on AI-controlled KF-21s!
            if (aircraft == null) return;
            bool isLocal = (CombatHUD.i != null && CombatHUD.i.aircraft == aircraft) || (aircraft.Player != null);
            if (!isLocal && CombatHUD.i != null && CombatHUD.i.aircraft != null) return;

            _initialized = true;
            _aircraft  = aircraft;
            _animSync  = aircraft.GetComponent<KF21VisualAnimSync>();
            _dropTank  = aircraft.GetComponent<KF21DropTankController>();
            _dmgSync   = aircraft.GetComponent<KF21DamageModelSync>();
            _turbojets = aircraft.GetComponentsInChildren<Turbojet>(true);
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
            foreach (var mr in aircraft.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.gameObject.name == "Cockpit_LAD_FullScreen") ladRenderer = mr;
                else if (mr.gameObject.name == "Cockpit_ISFD_Screen") isfdRenderer = mr;
            }
            if (ladRenderer == null)
            {
                // Fallback if running on older mesh name
                foreach (var mr in aircraft.GetComponentsInChildren<MeshRenderer>(true))
                    if (mr.gameObject.name == "Cockpit_MFD_Center") { ladRenderer = mr; break; }
            }
            if (ladRenderer == null) return;

            TMP_FontAsset hudFont = null;
            var sampleTmp = canvas.GetComponentInChildren<TMP_Text>(true);
            if (sampleTmp != null) hudFont = sampleTmp.font;

            BuildProceduralSprites();

            // 0. Disable broken donor KR-67 legacy cockpit scripts (eliminates CockpitWarningLights 1.0 NRE/frame flood!)
            foreach (var mb in aircraft.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                string tn = mb.GetType().Name;
                if (tn == "CockpitWarningLights" || tn == "PylonIndicator")
                    mb.enabled = false;
            }

            // 1. Repurpose off-world studio canvas cleanly to exact 1536x614 (2.5:1)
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

            // 2. REMOVE / HIDE ALL VANILLA TACSCREEN UI WIDGETS (preserve ONLY TargetCam & LandingCam!)
            for (int i = 0; i < canvasRt.childCount; i++)
            {
                var ch = canvasRt.GetChild(i).gameObject;
                bool keepCam = (ch == _targetCamGo || ch == _landingCamGo);
                if (!keepCam) ch.SetActive(false);
            }

            // 3. Build 100% Custom Edge-to-Edge 20"x8" 4-Column KAI Avionics Canvas (TOP 1536x614 strip of 1536x870 atlas!)
            var rootRt = CreatePanel(canvasRt, "KF21_CustomLAD_Root", new Vector2(0f, IsfdH * 0.5f), new Vector2(ScreenW, ScreenH), ColBgOled).rectTransform;
            BuildTopRibbon(rootRt, hudFont);
            BuildColumn1Sms(rootRt, hudFont);
            BuildColumn2Matrix(rootRt, hudFont);
            BuildColumn3AesaRadar(rootRt, hudFont);
            BuildColumn4PfdHsi(rootRt, hudFont);

            // 3b. Build LIVE Twin Square ISFD (Left Engine Telemetry + Right Blue/Green Standby Horizon) in bottom-left 512x256 strip!
            var isfdRootRt = CreatePanel(canvasRt, "KF21_LiveISFD_Root",
                new Vector2(-(ScreenW - IsfdW) * 0.5f, -ScreenH * 0.5f),
                new Vector2(IsfdW, IsfdH), new Color(0.025f, 0.032f, 0.042f, 1f)).rectTransform;
            BuildLiveIsfdPanels(isfdRootRt, hudFont);

            // 4. Seamlessly Embed Native TargetCam / LandingCam into Columns 1-2 (X = 0..616, below Top Ribbon!)
            EmbedOpticsInCols12(rootRt, hudFont);

            // 5. Build 3.5s Unbroken Widescreen Boot-Up Sequence Overlay (topmost sibling)
            BuildWidescreenBootOverlay(rootRt, hudFont);

            SetLayerRecursive(_studioRoot, StudioLayer);
            Canvas.ForceUpdateCanvases();

            // 6. Create ONE single 1536x870 Shared Atlas RenderTexture + ONE throttled Camera (0 extra cameras for LIVE ISFD!)
            _ladRt = new RenderTexture((int)ScreenW, (int)AtlasH, 16, RenderTextureFormat.ARGB32)
            {
                name = "KF21_LAD_ISFD_1536x870_RT",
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
            _ladCam.orthographicSize = (AtlasH * 0.01f) * 0.5f;  // exact vertical fit of 1536x870 atlas!
            _ladCam.aspect = ScreenW / AtlasH;                   // exact atlas aspect!
            _ladCam.nearClipPlane = 0.05f;
            _ladCam.farClipPlane = 10f;
            _ladCam.cullingMask = (1 << StudioLayer) | (1 << 5);
            _ladCam.clearFlags = CameraClearFlags.SolidColor;
            _ladCam.backgroundColor = ColBgOled;
            _ladCam.targetTexture = _ladRt;
            _ladCam.depth = refCam.depth;
            _ladCam.allowHDR = false;
            _ladCam.allowMSAA = false;
            _ladCam.enabled = false; // Manual throttled Render() -> massive FPS savings!
            refCam.enabled = false;

            // Bind TOP 1536x614 strip -> Cockpit_LAD_FullScreen (anti-glare OLED: ZERO point-light specular hotspot!)
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            _ladMat = new Material(sh) { name = "Mat_KF21_LAD_Live" };
            ComputeUvOrientation(ladRenderer, _aircraft.transform, out var ladFlipS, out var ladFlipO);
            ComposeSubRectUv(0f, IsfdH / AtlasH, 1f, ScreenH / AtlasH, ladFlipS, ladFlipO, out var ladS, out var ladO);
            AssignTex(_ladMat, "_BaseMap", _ladRt, ladS, ladO);
            AssignTex(_ladMat, "_MainTex", _ladRt, ladS, ladO);
            AssignTex(_ladMat, "_EmissionMap", _ladRt, ladS, ladO);
            if (_ladMat.HasProperty("_BaseColor")) _ladMat.SetColor("_BaseColor", new Color(0.08f, 0.10f, 0.12f, 1f));
            if (_ladMat.HasProperty("_Metallic")) _ladMat.SetFloat("_Metallic", 0.0f);
            if (_ladMat.HasProperty("_Smoothness")) _ladMat.SetFloat("_Smoothness", 0.08f);
            if (_ladMat.HasProperty("_SpecularHighlights")) { _ladMat.SetFloat("_SpecularHighlights", 0f); _ladMat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
            if (_ladMat.HasProperty("_EnvironmentReflections")) { _ladMat.SetFloat("_EnvironmentReflections", 0f); _ladMat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
            if (_ladMat.HasProperty("_EmissionColor")) { _ladMat.EnableKeyword("_EMISSION"); _ladMat.SetColor("_EmissionColor", Color.white * 1.25f); }
            ladRenderer.sharedMaterial = _ladMat;
            ladRenderer.enabled = true;

            // Bind BOTTOM-LEFT 512x256 strip -> Cockpit_ISFD_Screen (LIVE blue/green Standby Horizon + Engine Matrix, anti-glare!)
            if (isfdRenderer != null)
            {
                _isfdMat = new Material(sh) { name = "Mat_KF21_ISFD_Live" };
                ComputeUvOrientation(isfdRenderer, _aircraft.transform, out var isfdFlipS, out var isfdFlipO);
                ComposeSubRectUv(0f, 0f, IsfdW / ScreenW, IsfdH / AtlasH, isfdFlipS, isfdFlipO, out var isfdS, out var isfdO);
                AssignTex(_isfdMat, "_BaseMap", _ladRt, isfdS, isfdO);
                AssignTex(_isfdMat, "_MainTex", _ladRt, isfdS, isfdO);
                AssignTex(_isfdMat, "_EmissionMap", _ladRt, isfdS, isfdO);
                if (_isfdMat.HasProperty("_BaseColor")) _isfdMat.SetColor("_BaseColor", new Color(0.08f, 0.10f, 0.12f, 1f));
                if (_isfdMat.HasProperty("_Metallic")) _isfdMat.SetFloat("_Metallic", 0.0f);
                if (_isfdMat.HasProperty("_Smoothness")) _isfdMat.SetFloat("_Smoothness", 0.08f);
                if (_isfdMat.HasProperty("_SpecularHighlights")) { _isfdMat.SetFloat("_SpecularHighlights", 0f); _isfdMat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
                if (_isfdMat.HasProperty("_EnvironmentReflections")) { _isfdMat.SetFloat("_EnvironmentReflections", 0f); _isfdMat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }
                if (_isfdMat.HasProperty("_EmissionColor")) { _isfdMat.EnableKeyword("_EMISSION"); _isfdMat.SetColor("_EmissionColor", Color.white * 1.25f); }
                isfdRenderer.sharedMaterial = _isfdMat;
                isfdRenderer.enabled = true;
            }

            // 7. Initialize Performance-Optimized Day/Night Adaptive Cockpit Lighting
            InitAdaptiveCockpitLighting(ladRenderer.transform);

            // Kick off 3.5s Widescreen Boot Sequence!
            _bootActive = true;
            _bootTime = 0f;
            UpdateBootAnimation(0f);
            _ladCam.Render();
            KF21Compat035Plugin.Log?.LogInfo("[KF21LAD] Initialized 100% custom edge-to-edge 1536x614 KAI LAD (25Hz throttled, Cols 1-2 Optics PiP, 3.5s Boot, Day/Night Lighting)!");
        }

        // =====================================================================
        // COORDINATE HELPER: top-left pixel space (x in [0..1536], yDown in [0..614])
        // -> Unity RectTransform centered coords (ux = x - 768, uy = 307 - yDown)
        // =====================================================================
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
            var tDot = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var tRng = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pDot = new Color32[S * S];
            var pRng = new Color32[S * S];
            float c = (S - 1) * 0.5f;
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    byte aDot = (byte)(r <= 0.92f ? 255 : Mathf.Clamp01((1f - r) / 0.08f) * 255);
                    byte aRng = (byte)(Mathf.Abs(r - 0.92f) <= 0.055f ? 255 : 0);
                    pDot[y * S + x] = new Color32(255, 255, 255, aDot);
                    pRng[y * S + x] = new Color32(255, 255, 255, aRng);
                }
            }
            tDot.SetPixels32(pDot); tDot.Apply(false, false);
            tRng.SetPixels32(pRng); tRng.Apply(false, false);
            _circleSprite = Sprite.Create(tDot, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            _ringSprite   = Sprite.Create(tRng, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
        }

        private void BuildTopRibbon(RectTransform root, TMP_FontAsset font)
        {
            CreatePanel(root, "TopBg", Px(768f, 32f), new Vector2(ScreenW, 64f), ColHeaderBg);
            CreatePanel(root, "TopRule", Px(768f, 64f), new Vector2(ScreenW, 2.5f), ColCyan);
            // Column separators below ribbon
            foreach (float cx in new[] { 324f, 616f, 1136f })
                CreatePanel(root, "ColDiv_" + cx, Px(cx, 339f), new Vector2(2f, 550f), ColCyanDim);

            _topLeftTxt   = CreateText(root, "TopL",    Px(170f, 32f), new Vector2(320f, 44f), font, 21f, ColCyan,    TextAlignmentOptions.Left,   "KF-21 BLK 1 | AESA ACT");
            _topMachTxt   = CreateText(root, "TopM",    Px(420f, 32f), new Vector2(140f, 44f), font, 23f, ColEmerald, TextAlignmentOptions.Center, "M 0.00");
            _topGTxt      = CreateText(root, "TopG",    Px(556f, 32f), new Vector2(120f, 44f), font, 23f, ColEmerald, TextAlignmentOptions.Center, "+1.0G");
            _topHdgAltTxt = CreateText(root, "TopHA",   Px(815f, 32f), new Vector2(360f, 44f), font, 21f, ColCyan,    TextAlignmentOptions.Center, "HDG 360  |  ALT 00000");

            // Top-right Twin F414 Circular Gauge Readouts (Photo 2 iconic!)
            var rL = CreatePanel(root, "EngRingL", Px(1105f, 32f), new Vector2(50f, 50f), ColEmerald); rL.sprite = _ringSprite;
            var rR = CreatePanel(root, "EngRingR", Px(1195f, 32f), new Vector2(50f, 50f), ColEmerald); rR.sprite = _ringSprite;
            _topEngLTxt   = CreateText(root, "TopEL",   Px(1105f, 32f), new Vector2(52f, 30f), font, 14f, ColEmerald, TextAlignmentOptions.Center, "L 80");
            _topEngRTxt   = CreateText(root, "TopER",   Px(1195f, 32f), new Vector2(52f, 30f), font, 14f, ColEmerald, TextAlignmentOptions.Center, "R 80");
            _topHealthTxt = CreateText(root, "TopHlth", Px(1385f, 32f), new Vector2(270f, 44f), font, 19f, ColEmerald, TextAlignmentOptions.Right,  "RCS 0.08 | NOMINAL");
        }

        private void BuildColumn1Sms(RectTransform root, TMP_FontAsset font)
        {
            CreateText(root, "C1_Title", Px(162f, 88f), new Vector2(300f, 30f), font, 19f, ColCyan, TextAlignmentOptions.Left, "SMS // 6-STATION STORES");
            CreatePanel(root, "C1_SelBg", Px(162f, 128f), new Vector2(300f, 36f), new Color(0.04f, 0.16f, 0.24f, 0.95f));
            _smsSelTxt = CreateText(root, "C1_Sel", Px(162f, 128f), new Vector2(288f, 32f), font, 18f, ColAmber, TextAlignmentOptions.Center, "SEL: M61A2 20MM");

            // Minimal crisp KF-21 delta wing/fuselage vector schematic at bottom of Col 1
            CreatePanel(root, "SchFuse", Px(162f, 515f), new Vector2(16f, 118f), ColCyanDim);
            CreatePanel(root, "SchWing", Px(162f, 528f), new Vector2(210f, 12f), ColCyanDim);
            CreatePanel(root, "SchTail", Px(162f, 566f), new Vector2(88f,  8f),  ColCyanDim);

            string[] defRows = { "00 GUN  M61A2 20MM", "01 BLY  CONFORMAL x4", "02 W-RT 1400L TANK", "03 M-IN WING PYLON", "04 M-OT WING PYLON", "05 TIP  LAU-128 RAIL" };
            for (int i = 0; i < 6; i++)
            {
                float y = 178f + i * 44f;
                _smsRowBg[i] = CreatePanel(root, "SmsBg_" + i, Px(162f, y), new Vector2(300f, 36f), new Color(0.02f, 0.055f, 0.09f, 0.85f));
                _smsRows[i]  = CreateText(root, "SmsTxt_" + i, Px(162f, y), new Vector2(288f, 32f), font, 16.5f, ColEmerald, TextAlignmentOptions.Left, defRows[i]);
            }
        }

        private void BuildColumn2Matrix(RectTransform root, TMP_FontAsset font)
        {
            CreateText(root, "C2_Title", Px(470f, 88f), new Vector2(272f, 30f), font, 19f, ColCyan, TextAlignmentOptions.Left, "SYS // FUEL & NOZZLE");

            // Subtle Photo-2 KAI cyan grid backdrop
            for (int gx = 0; gx < 5; gx++)
                CreatePanel(root, "GrV_" + gx, Px(336f + gx * 67f, 336f), new Vector2(1f, 440f), new Color(0.14f, 0.62f, 0.76f, 0.16f));
            for (int gy = 0; gy < 8; gy++)
                CreatePanel(root, "GrH_" + gy, Px(470f, 122f + gy * 60f), new Vector2(268f, 1f), new Color(0.14f, 0.62f, 0.76f, 0.16f));

            // Internal Fuel Bar
            CreateText(root, "C2_IntL", Px(400f, 134f), new Vector2(130f, 24f), font, 16f, ColCyan, TextAlignmentOptions.Left, "INT FUEL");
            _intFuelTxt = CreateText(root, "C2_IntV", Px(540f, 134f), new Vector2(130f, 24f), font, 16f, ColEmerald, TextAlignmentOptions.Right, "5904 KG");
            CreatePanel(root, "C2_IntBg", Px(470f, 162f), new Vector2(264f, 18f), new Color(0.05f, 0.12f, 0.18f, 1f));
            _intFuelImg = CreatePanel(root, "C2_IntF", Px(338f, 162f), new Vector2(264f, 14f), ColEmerald);
            _intFuelBar = _intFuelImg.rectTransform; _intFuelBar.pivot = new Vector2(0f, 0.5f); _intFuelBar.anchoredPosition = Px(338f, 162f);

            // External 1400L Drop Tank Fuel Bar
            CreateText(root, "C2_ExtL", Px(400f, 206f), new Vector2(130f, 24f), font, 16f, ColCyan, TextAlignmentOptions.Left, "EXT 1400L");
            _extFuelTxt = CreateText(root, "C2_ExtV", Px(540f, 206f), new Vector2(130f, 24f), font, 16f, ColCyan, TextAlignmentOptions.Right, "CLEAN");
            CreatePanel(root, "C2_ExtBg", Px(470f, 234f), new Vector2(264f, 18f), new Color(0.05f, 0.12f, 0.18f, 1f));
            _extFuelImg = CreatePanel(root, "C2_ExtF", Px(338f, 234f), new Vector2(0f, 14f), ColCyan);
            _extFuelBar = _extFuelImg.rectTransform; _extFuelBar.pivot = new Vector2(0f, 0.5f); _extFuelBar.anchoredPosition = Px(338f, 234f);

            // Dual F414 Nozzle Petal Aperture Bars
            CreateText(root, "C2_NozHdr", Px(470f, 282f), new Vector2(264f, 24f), font, 16f, ColCyan, TextAlignmentOptions.Left, "F414 CON-DI NOZZLE IRIS");
            CreateText(root, "C2_NL", Px(360f, 316f), new Vector2(46f, 24f), font, 15f, ColCyan, TextAlignmentOptions.Left, "L");
            CreatePanel(root, "C2_NLBg", Px(458f, 316f), new Vector2(156f, 16f), new Color(0.05f, 0.12f, 0.18f, 1f));
            _nozImgL = CreatePanel(root, "C2_NLF", Px(380f, 316f), new Vector2(80f, 12f), ColCyan);
            _nozBarL = _nozImgL.rectTransform; _nozBarL.pivot = new Vector2(0f, 0.5f); _nozBarL.anchoredPosition = Px(380f, 316f);
            _nozTxtL = CreateText(root, "C2_NLV", Px(572f, 316f), new Vector2(64f, 24f), font, 15f, ColEmerald, TextAlignmentOptions.Right, "100%");

            CreateText(root, "C2_NR", Px(360f, 352f), new Vector2(46f, 24f), font, 15f, ColCyan, TextAlignmentOptions.Left, "R");
            CreatePanel(root, "C2_NRBg", Px(458f, 352f), new Vector2(156f, 16f), new Color(0.05f, 0.12f, 0.18f, 1f));
            _nozImgR = CreatePanel(root, "C2_NRF", Px(380f, 352f), new Vector2(80f, 12f), ColCyan);
            _nozBarR = _nozImgR.rectTransform; _nozBarR.pivot = new Vector2(0f, 0.5f); _nozBarR.anchoredPosition = Px(380f, 352f);
            _nozTxtR = CreateText(root, "C2_NRV", Px(572f, 352f), new Vector2(64f, 24f), font, 15f, ColEmerald, TextAlignmentOptions.Right, "100%");

            // 4 Crisp Flight-Mode Status Pills
            CreatePanel(root, "C2_PillBg", Px(470f, 426f), new Vector2(264f, 76f), new Color(0.02f, 0.06f, 0.10f, 0.90f));
            _pillGear = CreateText(root, "P_Gear", Px(404f, 408f), new Vector2(124f, 28f), font, 16f, ColEmerald, TextAlignmentOptions.Center, "GEAR DN");
            _pillFlap = CreateText(root, "P_Flap", Px(536f, 408f), new Vector2(124f, 28f), font, 16f, ColSlate,   TextAlignmentOptions.Center, "FLAP 00");
            _pillBrk  = CreateText(root, "P_Brk",  Px(404f, 444f), new Vector2(124f, 28f), font, 16f, ColSlate,   TextAlignmentOptions.Center, "SPD BRK");
            _pillAb   = CreateText(root, "P_Ab",   Px(536f, 444f), new Vector2(124f, 28f), font, 16f, ColSlate,   TextAlignmentOptions.Center, "MIL DRY");

            _col2SysTxt = CreateText(root, "C2_Sys", Px(470f, 532f), new Vector2(264f, 96f), font, 15.5f, ColEmerald, TextAlignmentOptions.Center,
                "HYD A/B: 4000 PSI\nFBW: 9.0G DIGITAL\nAIRFRAME: INTACT");
            _col2SysTxt.textWrappingMode = TextWrappingModes.Normal;
        }

        private void BuildColumn3AesaRadar(RectTransform root, TMP_FontAsset font)
        {
            float rcx = 876f, rcy = 324f;
            _radarHdrTxt = CreateText(root, "C3_Hdr", Px(rcx, 88f), new Vector2(490f, 30f), font, 19f, ColCyan, TextAlignmentOptions.Center, "HANWHA AESA  |  RNG 55 KM  |  TRK 00");

            // 3 Concentric Range Rings + Crosshairs
            foreach (float r in new[] { RadarRadiusPx * 0.33f, RadarRadiusPx * 0.66f, RadarRadiusPx })
            {
                var ring = CreatePanel(root, "RdrRing_" + r, Px(rcx, rcy), new Vector2(r * 2f, r * 2f), ColCyanDim);
                ring.sprite = _ringSprite;
            }
            CreatePanel(root, "RdrCrossH", Px(rcx, rcy), new Vector2(RadarRadiusPx * 2f, 1.5f), new Color(0.14f, 0.62f, 0.76f, 0.28f));
            CreatePanel(root, "RdrCrossV", Px(rcx, rcy), new Vector2(1.5f, RadarRadiusPx * 2f), new Color(0.14f, 0.62f, 0.76f, 0.28f));

            // Ownship chevron center dot
            var own = CreatePanel(root, "RdrOwn", Px(rcx, rcy), new Vector2(12f, 12f), ColEmerald);
            own.sprite = _circleSprite;

            // Animated AESA Radar Sweep Beam (pivots at center!)
            var sw = CreatePanel(root, "RdrSweep", Px(rcx, rcy), new Vector2(3f, RadarRadiusPx), new Color(0.24f, 1.00f, 0.56f, 0.75f));
            _radarSweep = sw.rectTransform;
            _radarSweep.pivot = new Vector2(0.5f, 0f);
            _radarSweep.anchoredPosition = Px(rcx, rcy);

            // Pre-allocated Zero-GC Radar Blip Pool (28 blips!)
            for (int i = 0; i < MaxRadarBlips; i++)
            {
                var b = CreatePanel(root, "Blip_" + i, Px(rcx, rcy), new Vector2(11f, 11f), ColRed);
                b.gameObject.SetActive(false);
                _blipImg[i] = b;
                _blipRt[i]  = b.rectTransform;
            }
            // Amber Locked-Target Diamond Box
            var lb = CreatePanel(root, "LockBox", Px(rcx, rcy), new Vector2(24f, 24f), ColAmber);
            lb.sprite = _ringSprite;
            lb.gameObject.SetActive(false);
            _lockBoxRt = lb.rectTransform;

            // Lower-Right RWR Azimuth Ring (Photo 2 exact!)
            var rwrRing = CreatePanel(root, "RwrRing", Px(1058f, 534f), new Vector2(116f, 116f), ColEmerald);
            rwrRing.sprite = _ringSprite;
            _rwrTxt = CreateText(root, "RwrTxt", Px(1058f, 534f), new Vector2(90f, 44f), font, 16f, ColEmerald, TextAlignmentOptions.Center, "RWR\nCLR");
            _rwrTxt.textWrappingMode = TextWrappingModes.Normal;
        }

        private void BuildColumn4PfdHsi(RectTransform root, TMP_FontAsset font)
        {
            float cx = 1336f;
            // Upper Half: Clipped Geometric Cyan-Sky / Warm-Amber-Ground Artificial Horizon (Photo 2!)
            var adiClip = CreatePanel(root, "AdiClip", Px(cx, 212f), new Vector2(364f, 256f), ColBgOled);
            adiClip.gameObject.AddComponent<RectMask2D>();
            var clipRt = adiClip.rectTransform;

            var horGo = new GameObject("AdiHorizonPivot", typeof(RectTransform));
            horGo.layer = StudioLayer;
            _adiHorizonRt = horGo.GetComponent<RectTransform>();
            _adiHorizonRt.SetParent(clipRt, false);
            _adiHorizonRt.anchorMin = _adiHorizonRt.anchorMax = _adiHorizonRt.pivot = new Vector2(0.5f, 0.5f);
            _adiHorizonRt.anchoredPosition = Vector2.zero;
            _adiHorizonRt.sizeDelta = new Vector2(560f, 560f);

            // Cyan Sky (top) + Warm Amber Ground (bottom) + Crisp Horizon Line + Pitch Ladder
            CreatePanel(_adiHorizonRt, "Sky", new Vector2(0f, +140f), new Vector2(560f, 280f), ColSkyCyan);
            CreatePanel(_adiHorizonRt, "Gnd", new Vector2(0f, -140f), new Vector2(560f, 280f), ColGndAmber);
            CreatePanel(_adiHorizonRt, "HLine", Vector2.zero, new Vector2(560f, 3.5f), Color.white);
            foreach (float pDeg in new[] { -20f, -10f, +10f, +20f })
            {
                float py = pDeg * 3.2f;
                float pw = Mathf.Abs(pDeg) > 15f ? 96f : 62f;
                CreatePanel(_adiHorizonRt, "PL_" + pDeg, new Vector2(0f, py), new Vector2(pw, 2.5f), Color.white);
            }

            // Fixed Aircraft Bore Symbol + Left IAS / Right ALT Readout Boxes
            CreatePanel(clipRt, "BoreL", new Vector2(-36f, 0f), new Vector2(44f, 4f), ColAmber);
            CreatePanel(clipRt, "BoreR", new Vector2(+36f, 0f), new Vector2(44f, 4f), ColAmber);
            CreatePanel(clipRt, "BoreC", Vector2.zero,           new Vector2(8f,  8f), ColAmber);

            CreatePanel(clipRt, "IasBg", new Vector2(-140f, 0f), new Vector2(84f, 42f), new Color(0.01f, 0.03f, 0.05f, 0.85f));
            _pfdIasTxt = CreateText(clipRt, "IasV", new Vector2(-140f, 0f), new Vector2(80f, 36f), font, 20f, ColEmerald, TextAlignmentOptions.Center, "000");

            CreatePanel(clipRt, "AltBg", new Vector2(+140f, 0f), new Vector2(84f, 42f), new Color(0.01f, 0.03f, 0.05f, 0.85f));
            _pfdAltTxt = CreateText(clipRt, "AltV", new Vector2(+140f, 0f), new Vector2(80f, 36f), font, 20f, ColEmerald, TextAlignmentOptions.Center, "0.0K");

            _pfdVsiTxt = CreateText(clipRt, "VsiV", new Vector2(+136f, -106f), new Vector2(92f, 26f), font, 15f, ColCyan, TextAlignmentOptions.Right, "+000");
            // Crisp cyan frame around ADI
            CreatePanel(root, "AdiT", Px(cx, 84f),  new Vector2(364f, 2f), ColCyan);
            CreatePanel(root, "AdiB", Px(cx, 340f), new Vector2(364f, 2f), ColCyan);

            // Lower Half: Rotating Geometric HSI Compass Rose (Photo 2!)
            float hcy = 472f;
            var hsiRing = CreatePanel(root, "HsiRing", Px(cx, hcy), new Vector2(214f, 214f), ColCyan);
            hsiRing.sprite = _ringSprite;
            var roseGo = new GameObject("HsiRose", typeof(RectTransform));
            roseGo.layer = StudioLayer;
            _hsiRoseRt = roseGo.GetComponent<RectTransform>();
            _hsiRoseRt.SetParent(root, false);
            _hsiRoseRt.anchorMin = _hsiRoseRt.anchorMax = _hsiRoseRt.pivot = new Vector2(0.5f, 0.5f);
            _hsiRoseRt.anchoredPosition = Px(cx, hcy);
            _hsiRoseRt.sizeDelta = new Vector2(214f, 214f);
            for (int deg = 0; deg < 360; deg += 30)
            {
                float rad = deg * Mathf.Deg2Rad;
                bool card = (deg % 90 == 0);
                var tk = CreatePanel(_hsiRoseRt, "Htk_" + deg, new Vector2(Mathf.Sin(rad) * 94f, Mathf.Cos(rad) * 94f),
                    new Vector2(card ? 3.5f : 2f, card ? 16f : 10f), card ? ColAmber : ColCyan);
                tk.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -deg);
            }
            CreatePanel(root, "HsiPtr", Px(cx, hcy - 42f), new Vector2(4f, 76f), ColAmber);
            _hsiHdgTxt   = CreateText(root, "HsiHdg", Px(cx, hcy + 26f), new Vector2(110f, 30f), font, 20f, ColEmerald, TextAlignmentOptions.Center, "360");
            _pfdPeakGTxt = CreateText(root, "PkG",    Px(cx, 594f),      new Vector2(340f, 26f), font, 16f, ColCyan,    TextAlignmentOptions.Center, "PK +1.0G  |  9.0G FBW");
        }

        private void EmbedOpticsInCols12(RectTransform root, TMP_FontAsset font)
        {
            // Clean PiP bezel covering Columns 1-2 (X = 8..608, Y = 72..606 -> size 600x534) ONLY when TargetCam/LandingCam is active!
            var pipBg = CreatePanel(root, "KF21_OpticsPiP_Frame", Px(308f, 339f), new Vector2(602f, 536f), new Color(0.01f, 0.03f, 0.05f, 0.98f));
            _pipFrameGo = pipBg.gameObject;
            var pipRt = pipBg.rectTransform;
            CreatePanel(pipRt, "PipTop", new Vector2(0f, +266f), new Vector2(602f, 3f), ColAmber);
            CreatePanel(pipRt, "PipBot", new Vector2(0f, -266f), new Vector2(602f, 3f), ColAmber);
            CreateText(pipRt, "PipTag", new Vector2(0f, +248f), new Vector2(580f, 26f), font, 17f, ColAmber, TextAlignmentOptions.Left, "EOTS // OPTICAL FEED [COLS 1-2]");

            void FitCam(GameObject camObj)
            {
                if (camObj == null) return;
                var rt = camObj.GetComponent<RectTransform>();
                if (rt == null) return;
                rt.SetParent(root, false);
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Px(308f, 348f);
                rt.localRotation = Quaternion.identity;
                float fit = Mathf.Min(592f / Mathf.Max(10f, rt.sizeDelta.x), 500f / Mathf.Max(10f, rt.sizeDelta.y));
                rt.localScale = Vector3.one * fit;
                rt.SetAsLastSibling();
            }
            FitCam(_targetCamGo);
            FitCam(_landingCamGo);
            _pipFrameGo.SetActive(false);
        }

        // =====================================================================
        // 3.5s UNBROKEN WIDESCREEN 1536x614 KAI KF-21 "BORAMAE" BOOT SEQUENCE
        // =====================================================================
        private void BuildWidescreenBootOverlay(RectTransform root, TMP_FontAsset font)
        {
            var bg = CreatePanel(root, "KF21_FullBootOverlay", Vector2.zero, new Vector2(ScreenW, ScreenH), new Color(0.005f, 0.014f, 0.024f, 0.995f));
            var rt = bg.rectTransform;
            rt.SetAsLastSibling();
            _bootCg = bg.gameObject.AddComponent<CanvasGroup>();
            _bootCg.alpha = 1f;

            // Outer cyan tactical frame & sweeping scanline across full 20"x8" width
            CreatePanel(rt, "BT_T", Px(768f, 10f),  new Vector2(1516f, 3f), ColCyan);
            CreatePanel(rt, "BT_B", Px(768f, 604f), new Vector2(1516f, 3f), ColCyan);
            _bootScanLine = CreatePanel(rt, "BT_Scan", Px(768f, 40f), new Vector2(1516f, 4f), new Color(0.24f, 0.95f, 1f, 0.85f)).rectTransform;

            // Center KAI KF-21 Swept Delta Vector Emblem + Expanding Power Arc
            var eL = CreatePanel(rt, "EL", Px(724f, 165f), new Vector2(110f, 6f), ColCyan).rectTransform; eL.localRotation = Quaternion.Euler(0, 0, +34f);
            var eR = CreatePanel(rt, "ER", Px(812f, 165f), new Vector2(110f, 6f), ColCyan).rectTransform; eR.localRotation = Quaternion.Euler(0, 0, -34f);
            var eL2 = CreatePanel(rt, "EL2", Px(736f, 200f), new Vector2(74f, 4f), ColEmerald).rectTransform; eL2.localRotation = Quaternion.Euler(0, 0, +34f);
            var eR2 = CreatePanel(rt, "ER2", Px(800f, 200f), new Vector2(74f, 4f), ColEmerald).rectTransform; eR2.localRotation = Quaternion.Euler(0, 0, -34f);
            CreatePanel(rt, "ESp", Px(768f, 182f), new Vector2(5f, 82f), ColCyan);

            _bootPowerLine = CreatePanel(rt, "BPwr", Px(768f, 260f), new Vector2(8f, 3.5f), ColCyan).rectTransform;
            _bootTitle = CreateText(rt, "BTitle", Px(768f, 306f), new Vector2(560f, 52f), font, 38f, ColCyan,    TextAlignmentOptions.Center, "K A I   K F - 2 1   B O R A M A E");
            CreateText(rt, "BSub", Px(768f, 352f), new Vector2(560f, 32f), font, 20f, ColEmerald, TextAlignmentOptions.Center, "BLOCK 1  //  20\"x8\" PANORAMIC LAD OS v5.0");

            CreatePanel(rt, "BProgBg", Px(768f, 412f), new Vector2(480f, 18f), new Color(0.05f, 0.14f, 0.22f, 1f));
            var pf = CreatePanel(rt, "BProgF", Px(528f, 412f), new Vector2(0f, 14f), ColCyan);
            _bootProgFill = pf.rectTransform; _bootProgFill.pivot = new Vector2(0f, 0.5f); _bootProgFill.anchoredPosition = Px(528f, 412f);
            _bootPct = CreateText(rt, "BPct", Px(768f, 448f), new Vector2(520f, 32f), font, 20f, ColCyan, TextAlignmentOptions.Center, "INITIALIZING AVIONICS BUS ... 0%");

            // Left & Right Dual-Column Hardware POST Logs
            CreateText(rt, "BL_H", Px(236f, 82f), new Vector2(420f, 32f), font, 21f, ColCyan, TextAlignmentOptions.Left, ">> SENSORS & SMS STORES BUS");
            _bootPostL = CreateText(rt, "BL_B", Px(236f, 290f), new Vector2(420f, 350f), font, 18f, ColEmerald, TextAlignmentOptions.TopLeft, "");
            _bootPostL.textWrappingMode = TextWrappingModes.Normal;

            CreateText(rt, "BR_H", Px(1300f, 82f), new Vector2(420f, 32f), font, 21f, ColCyan, TextAlignmentOptions.Left, ">> F414 FADEC & 9.0G FBW BUS");
            _bootPostR = CreateText(rt, "BR_B", Px(1300f, 260f), new Vector2(420f, 300f), font, 18f, ColEmerald, TextAlignmentOptions.TopLeft, "");
            _bootPostR.textWrappingMode = TextWrappingModes.Normal;

            CreateText(rt, "BR_CalH", Px(1300f, 454f), new Vector2(420f, 26f), font, 17f, ColAmber, TextAlignmentOptions.Left, "CON-DI NOZZLE ACTUATOR SWEEP:");
            CreatePanel(rt, "BR_CalBg", Px(1300f, 488f), new Vector2(420f, 16f), new Color(0.05f, 0.14f, 0.22f, 1f));
            var cf = CreatePanel(rt, "BR_CalF", Px(1090f, 488f), new Vector2(20f, 12f), ColAmber);
            _bootCalFill = cf.rectTransform; _bootCalFill.pivot = new Vector2(0f, 0.5f); _bootCalFill.anchoredPosition = Px(1090f, 488f);
        }

        private void UpdateBootAnimation(float t)
        {
            float p = Mathf.Clamp01(t / BootDuration);
            if (_bootScanLine != null) _bootScanLine.anchoredPosition = Px(768f, Mathf.Lerp(24f, 590f, (t * 1.15f) % 1f));
            if (_bootPowerLine != null) _bootPowerLine.sizeDelta = new Vector2(Mathf.SmoothStep(8f, 1480f, Mathf.Clamp01(t / 0.52f)), 3.5f);

            float prog = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.32f, 2.55f, t));
            if (_bootProgFill != null) _bootProgFill.sizeDelta = new Vector2(480f * prog, 14f);

            if (_bootCalFill != null)
            {
                float cal = t < 1.65f ? Mathf.SmoothStep(0.08f, 1.0f, Mathf.InverseLerp(0.45f, 1.65f, t))
                                      : Mathf.Lerp(1.0f, 0.78f, Mathf.InverseLerp(1.65f, 2.55f, t));
                _bootCalFill.sizeDelta = new Vector2(420f * Mathf.Clamp01(cal), 12f);
            }

            int steps = Mathf.Clamp(Mathf.FloorToInt((t - 0.35f) / 0.33f), 0, 6);
            if (_bootPostL != null)
            {
                string tk = (_dropTank != null && _dropTank.AttachedTankCount > 0) ? "[ ARMED ]" : "[ CLEAN ]";
                string[] linesL = {
                    "> HANWHA AESA PPI ...... [  OK  ]",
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
                    "> DAY/NIGHT OPTICS ..... [ AUTO ]"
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
        // PERFORMANCE-OPTIMIZED DAY/NIGHT ADAPTIVE COCKPIT LIGHTING (0 SHADOWS!)
        //   Daytime: Cool anodized grey + crisp cyan screen sheen + low backlight
        //   Night/Low-Light: Rich cool cyan-blue panel backlight + warm amber HUD/warnings + 1 non-shadow bounce Light!
        // =====================================================================
        private void InitAdaptiveCockpitLighting(Transform ladT)
        {
            if (_aircraft == null) return;
            // Collect per-aircraft cockpit backlit panels, LEDs & rearview mirrors cleanly
            foreach (var mr in _aircraft.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                string gname = mr.gameObject.name;
                bool isCockpitObj = gname.IndexOf("Cockpit", StringComparison.OrdinalIgnoreCase) >= 0
                                 || gname.IndexOf("Canopy_Mirrors", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isCockpitObj) continue;
                var mats = mr.materials; // instanced once per aircraft
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || !m.HasProperty("_EmissionColor")) continue;
                    string mn = m.name ?? "";
                    bool isCoolPanel = mn.Contains("LeftAux") || mn.Contains("LeftGear") || mn.Contains("Pedestal") || mn.Contains("Console") || mn.Contains("ISFD");
                    bool isWarmLamp  = mn.Contains("HudLens") || mn.Contains("LedAmber") || mn.Contains("LedRed") || mn.Contains("LedGreen");
                    bool isMirror    = mn.Contains("Mirror");
                    if (isCoolPanel)     _backlitMats.Add((m, m.GetColor("_EmissionColor"), 0));
                    else if (isWarmLamp) _backlitMats.Add((m, m.GetColor("_EmissionColor"), 1));
                    else if (isMirror)   _backlitMats.Add((m, m.GetColor("_EmissionColor"), 2));
                }
            }

            // ONE subtle non-shadow-casting cockpit bounce Light tucked low & behind pilot view (ZERO glare!)
            var lGo = new GameObject("KF21_CockpitAdaptiveLight");
            lGo.layer = 14;
            lGo.transform.SetParent(ladT.parent, false);
            lGo.transform.position = ladT.position + _aircraft.transform.forward * -0.92f + _aircraft.transform.up * -0.28f;
            _cockpitBounceLight = lGo.AddComponent<Light>();
            _cockpitBounceLight.type = LightType.Point;
            _cockpitBounceLight.range = 1.35f;
            _cockpitBounceLight.shadows = LightShadows.None;
            _cockpitBounceLight.color = new Color(0.26f, 0.72f, 0.95f, 1f);
            _cockpitBounceLight.intensity = 0.04f;
        }

        private void UpdateAdaptiveLighting()
        {
            float sunElev = 0.45f;
            if (RenderSettings.sun != null)
                sunElev = Vector3.Dot(-RenderSettings.sun.transform.forward, Vector3.up);
            float amb = RenderSettings.ambientIntensity;
            // nightFactor: 0.0 (bright daylight) -> 1.0 (dusk / night / low-light)
            float targetNight = Mathf.Clamp01(Mathf.InverseLerp(0.24f, -0.04f, sunElev));
            if (amb < 0.45f) targetNight = Mathf.Max(targetNight, Mathf.InverseLerp(0.45f, 0.15f, amb));
            _nightFactor = Mathf.Lerp(_nightFactor, targetNight, 0.25f);

            // Real fighter-jet NIGHT DIMMER: stay strictly below URP HDR Bloom threshold at night
            // so panels, LEDs, mirrors & displays remain razor-sharp and comfortable (ZERO glaring bloom halos!)
            float coolMult   = Mathf.Lerp(0.68f, 0.24f, _nightFactor);
            float warmMult   = Mathf.Lerp(0.85f, 0.20f, _nightFactor);
            float mirrorMult = Mathf.Lerp(1.00f, 0.03f, _nightFactor);
            for (int i = 0; i < _backlitMats.Count; i++)
            {
                var (mat, baseEm, kind) = _backlitMats[i];
                if (mat == null) continue;
                float mult = kind == 0 ? coolMult : (kind == 1 ? warmMult : mirrorMult);
                mat.SetColor("_EmissionColor", baseEm * mult);
            }
            if (_ladMat != null && _ladMat.HasProperty("_EmissionColor"))
            {
                float ladGain = Mathf.Lerp(1.25f, 0.40f, _nightFactor);
                _ladMat.SetColor("_EmissionColor", Color.white * ladGain);
            }
            if (_isfdMat != null && _isfdMat.HasProperty("_EmissionColor"))
            {
                float isfdGain = Mathf.Lerp(1.20f, 0.36f, _nightFactor);
                _isfdMat.SetColor("_EmissionColor", Color.white * isfdGain);
            }
            if (_cockpitBounceLight != null)
            {
                float bootPulse = _bootActive ? (0.55f + 0.45f * Mathf.Sin(_bootTime * 5f)) : 1.0f;
                // Day: off (0.02); Night: gentle whisper of low-console fill (0.14, ZERO glass glare!)
                _cockpitBounceLight.intensity = Mathf.Lerp(0.02f, 0.14f, _nightFactor) * bootPulse;
                bool highWarn = (_dmgSync != null && _dmgSync.BrokenPartCount > 0) || (_animSync != null && _animSync.ThrottleS > 0.82f);
                _cockpitBounceLight.color = highWarn
                    ? Color.Lerp(new Color(0.24f, 0.68f, 0.90f), new Color(0.95f, 0.58f, 0.20f), 0.30f)
                    : new Color(0.24f, 0.68f, 0.90f);
            }
        }

        // =====================================================================
        // THROTTLED LATEUPDATE (25 Hz LAD Render, 8 Hz Text, 3 Hz Radar Contacts, 10 Hz Lighting!)
        // =====================================================================
        private void LateUpdate()
        {
            if (!_initialized || _aircraft == null) return;
            float dt = Time.deltaTime;
            float udt = Time.unscaledDeltaTime;

            // Performance guard: ONLY render 1536x614 LAD + radar + lighting when local player is alive in 1st-person cockpit!
            // Zero GPU/CPU overhead in 3rd-person view, map view, after ejection, or when watching AI KF-21s!
            bool isEjected = KF21Compat035Plugin.GetField<bool>(_aircraft, "ejected");
            bool isPlayerActive = (CombatHUD.i == null || CombatHUD.i.aircraft == null || CombatHUD.i.aircraft == _aircraft)
                               && !isEjected && !_aircraft.disabled;
            bool inCockpitCam = (CameraStateManager.cameraMode == CameraMode.cockpit);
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

            // Keep native TargetCam / LandingCam framed cleanly inside Columns 1-2 whenever active!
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

            // Drive native 0.35 PhysicalLoadingScreen software loader box -> cycle KF-21 modules & hide cleanly!
            UpdatePhysicalHudLoader(udt);

            // Smooth PFD artificial horizon + HSI + radar sweep at render cadence
            _renderAccum += udt;
            float targetStep = _bootActive ? (1f / 30f) : (1f / 25f);
            if (_renderAccum >= targetStep)
            {
                float stepDt = _renderAccum;
                _renderAccum = 0f;

                UpdatePfdAndSweep(stepDt);
                _uiAccum += stepDt;
                if (_uiAccum >= 0.12f) { _uiAccum = 0f; UpdateTelemetryText(); }
                if (!_bootActive)
                {
                    _radarScanTimer += stepDt;
                    if (_radarScanTimer >= 0.30f) { _radarScanTimer = 0f; UpdateRadarContacts(); }
                }
                if (_ladCam != null) _ladCam.Render();
            }

            _lightTimer += udt;
            if (_lightTimer >= 0.10f)
            {
                _lightTimer = 0f;
                UpdateAdaptiveLighting();
            }
        }

        private void UpdatePfdAndSweep(float dt)
        {
            // Artificial Horizon pitch & roll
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
            if (_adiHorizonRt != null)
            {
                _adiHorizonRt.localRotation = Quaternion.Euler(0f, 0f, -rollDeg);
                float py = Mathf.Clamp(-pitchDeg * 3.2f, -120f, 120f);
                _adiHorizonRt.anchoredPosition = _adiHorizonRt.localRotation * new Vector3(0f, py, 0f);
            }
            // Mirror live pitch & roll onto the Standby ISFD Blue-Sky / Green-Ground Artificial Horizon!
            if (_isfdHorizonRt != null)
            {
                _isfdHorizonRt.localRotation = Quaternion.Euler(0f, 0f, -rollDeg);
                float ipy = Mathf.Clamp(-pitchDeg * 2.5f, -95f, 95f);
                _isfdHorizonRt.anchoredPosition = _isfdHorizonRt.localRotation * new Vector3(0f, ipy, 0f);
            }

            float hdg = Mathf.Repeat(_aircraft.transform.eulerAngles.y, 360f);
            if (_hsiRoseRt != null) _hsiRoseRt.localRotation = Quaternion.Euler(0f, 0f, hdg);
            if (_hsiHdgTxt != null) _hsiHdgTxt.text = $"{Mathf.RoundToInt(hdg):000}";
            if (_isfdHdgTxt != null) _isfdHdgTxt.text = $"HDG {Mathf.RoundToInt(hdg):000}";

            // Sweeping AESA Radar Beam (-70 deg <-> +70 deg scan cone)
            bool rdrOn = _aircraft.radar != null && _aircraft.radar.activated;
            if (_radarSweep != null)
            {
                _radarSweep.gameObject.SetActive(rdrOn);
                if (rdrOn)
                {
                    _sweepAngle += _sweepDir * 130f * dt;
                    if (_sweepAngle > 70f)  { _sweepAngle = 70f;  _sweepDir = -1f; }
                    if (_sweepAngle < -70f) { _sweepAngle = -70f; _sweepDir = +1f; }
                    _radarSweep.localRotation = Quaternion.Euler(0f, 0f, -_sweepAngle);
                }
            }
        }

        private void UpdateRadarContacts()
        {
            bool rdrOn = _aircraft.radar != null && _aircraft.radar.activated;
            int used = 0;
            int hostileCount = 0;
            bool lockDrawn = false;
            Unit lockedUnit = null;
            try
            {
                var tList = _aircraft.weaponManager != null ? _aircraft.weaponManager.GetTargetList() : null;
                if (tList != null && tList.Count > 0) lockedUnit = tList[0];
            }
            catch { }

            if (rdrOn && UnitRegistry.allUnits != null)
            {
                Vector3 myPos = _aircraft.transform.position;
                Vector3 myFwdFlat = new Vector3(_aircraft.transform.forward.x, 0f, _aircraft.transform.forward.z).normalized;
                if (myFwdFlat.sqrMagnitude < 0.01f) myFwdFlat = Vector3.forward;
                Vector3 myRightFlat = new Vector3(myFwdFlat.z, 0f, -myFwdFlat.x);

                var all = UnitRegistry.allUnits;
                for (int i = 0; i < all.Count && used < MaxRadarBlips; i++)
                {
                    var u = all[i];
                    if (u == null || u == _aircraft || u.disabled) continue;
                    Vector3 d = u.transform.position - myPos;
                    float dist = d.magnitude;
                    if (dist > RadarRangeMeters || dist < 120f) continue;

                    float fwdM   = Vector3.Dot(d, myFwdFlat);
                    float rightM = Vector3.Dot(d, myRightFlat);
                    float px = (rightM / RadarRangeMeters) * RadarRadiusPx;
                    float py = (fwdM   / RadarRangeMeters) * RadarRadiusPx;
                    if (px * px + py * py > RadarRadiusPx * RadarRadiusPx) continue;

                    bool friendly = (u.NetworkHQ != null && _aircraft.NetworkHQ != null && u.NetworkHQ == _aircraft.NetworkHQ);
                    if (!friendly) hostileCount++;

                    _blipRt[used].anchoredPosition = Px(876f + px, 324f - py);
                    _blipRt[used].localRotation = Quaternion.Euler(0f, 0f, friendly ? 0f : 45f); // Diamond = Hostile, Square = Friendly
                    _blipImg[used].color = friendly ? ColCyan : ColRed;
                    _blipRt[used].gameObject.SetActive(true);

                    if (u == lockedUnit && _lockBoxRt != null)
                    {
                        _lockBoxRt.anchoredPosition = Px(876f + px, 324f - py);
                        _lockBoxRt.gameObject.SetActive(true);
                        lockDrawn = true;
                    }
                    used++;
                }
            }
            for (int i = used; i < MaxRadarBlips; i++)
                if (_blipRt[i].gameObject.activeSelf) _blipRt[i].gameObject.SetActive(false);
            if (!lockDrawn && _lockBoxRt != null && _lockBoxRt.gameObject.activeSelf)
                _lockBoxRt.gameObject.SetActive(false);

            if (_radarHdrTxt != null)
                _radarHdrTxt.text = rdrOn ? $"HANWHA AESA  |  90 KM  |  TRK {used:D2}" : "HANWHA AESA  |  STANDBY";
            if (_rwrTxt != null)
            {
                _rwrTxt.text  = hostileCount > 0 ? $"RWR\n{hostileCount:D2} TRK" : "RWR\nCLR";
                _rwrTxt.color = hostileCount > 0 ? ColAmber : ColEmerald;
            }
        }

        private void UpdateTelemetryText()
        {
            if (_animSync == null) _animSync = _aircraft.GetComponent<KF21VisualAnimSync>();
            if (_dropTank == null) _dropTank = _aircraft.GetComponent<KF21DropTankController>();
            if (_dmgSync  == null) _dmgSync  = _aircraft.GetComponent<KF21DamageModelSync>();

            float spd = _aircraft.speed;
            // CRITICAL: Use GlobalY() (immune to Nuclear Option FloatingOrigin shifts!) so LAD/PFD/ISFD match HUD MSL 1:1!
            float altM = Mathf.Max(0f, _aircraft.transform.position.GlobalY());
            float sos = Mathf.Max(290.0f, 340.0f - 0.005f * altM);
            float mach = spd / sos;
            // _aircraft.gForce is already in G's (matches native HUD G readout 1:1!)
            float curG = Mathf.Clamp(_aircraft.gForce, 0f, 15f);
            if (curG > _peakG) _peakG = curG;
            int hdg = Mathf.RoundToInt(Mathf.Repeat(_aircraft.transform.eulerAngles.y, 360f));
            bool rdrOn = _aircraft.radar != null && _aircraft.radar.activated;

            if (_topLeftTxt != null) _topLeftTxt.text = rdrOn ? "KF-21 BLK 1 | AESA ACT" : "KF-21 BLK 1 | AESA STBY";
            if (_topMachTxt != null) { _topMachTxt.text = $"M {mach:F2}"; _topMachTxt.color = mach >= 0.98f ? ColCyan : ColEmerald; }
            if (_topGTxt != null)    { _topGTxt.text = $"+{curG:F1}G"; _topGTxt.color = curG >= 9.0f ? ColRed : (curG >= 6.5f ? ColAmber : ColEmerald); }
            if (_topHdgAltTxt != null) _topHdgAltTxt.text = $"HDG {hdg:000}  |  ALT {Mathf.RoundToInt(altM):D5}M";

            float thrPct = _animSync != null ? Mathf.RoundToInt(_animSync.ThrottleS * 100f) : 0f;
            bool abOn = _animSync != null && _animSync.ThrottleS > 0.80f;
            bool failL = _turbojets != null && _turbojets.Length > 0 && _turbojets[0] != null && !_turbojets[0].enabled;
            bool failR = _turbojets != null && _turbojets.Length > 1 && _turbojets[1] != null && !_turbojets[1].enabled;
            if (_topEngLTxt != null) { _topEngLTxt.text = failL ? "FAIL" : (abOn ? "A/B" : $"{thrPct:F0}%"); _topEngLTxt.color = failL ? ColRed : (abOn ? ColAmber : ColEmerald); }
            if (_topEngRTxt != null) { _topEngRTxt.text = failR ? "FAIL" : (abOn ? "A/B" : $"{thrPct:F0}%"); _topEngRTxt.color = failR ? ColRed : (abOn ? ColAmber : ColEmerald); }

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
            if (_topHealthTxt != null)
            {
                if (dmg > 0)
                {
                    _topHealthTxt.text  = $"DMG ALERT ({dmg})";
                    _topHealthTxt.color = (Time.time % 0.6f < 0.3f) ? ColRed : ColAmber;
                }
                else if (hookArrested)
                {
                    _topHealthTxt.text  = "WIRE ARRESTED";
                    _topHealthTxt.color = ColCyan;
                }
                else if (hookDown)
                {
                    _topHealthTxt.text  = "TAILHOOK DOWN";
                    _topHealthTxt.color = ColAmber;
                }
                else if (spdBrk > 0.12f)
                {
                    _topHealthTxt.text  = spdBrk >= 0.92f ? "SPD BRK EXT" : $"SPD BRK {Mathf.RoundToInt(spdBrk * 100f):D2}%";
                    _topHealthTxt.color = ColAmber;
                }
                else
                {
                    _topHealthTxt.text  = "RCS 0.10 | NOMINAL";
                    _topHealthTxt.color = ColEmerald;
                }
            }

            // PFD & Live ISFD Standby Horizon Numeric Tapes (exact meters <10km, XX.XK >=10km)
            string iasStr = $"{Mathf.RoundToInt(spd * 3.6f):D3}";
            string altStr = altM >= 10000f ? $"{altM / 1000f:F1}K" : $"{Mathf.RoundToInt(altM)}M";
            if (_pfdIasTxt != null) _pfdIasTxt.text = iasStr;
            if (_pfdAltTxt != null) _pfdAltTxt.text = altStr;
            if (_isfdIasTxt != null) _isfdIasTxt.text = iasStr;
            if (_isfdAltTxt != null) _isfdAltTxt.text = altStr;
            if (_isfdEngLeftTxt != null && _isfdEngRightTxt != null)
            {
                float nozL = _animSync != null ? Mathf.RoundToInt(_animSync.NozzleRadL * 100f) : 100f;
                float nozR = _animSync != null ? Mathf.RoundToInt(_animSync.NozzleRadR * 100f) : 100f;
                int egtL = failL ? 0 : Mathf.RoundToInt(420f + thrPct * 4.4f);
                int egtR = failR ? 0 : Mathf.RoundToInt(422f + thrPct * 4.4f);
                int intKg = Mathf.RoundToInt(Mathf.Clamp01(_aircraft.GetFuelLevel()) * 5904f);
                int extKg = (_dropTank != null && _dropTank.AttachedTankCount > 0) ? Mathf.RoundToInt(_dropTank.ExternalFuelKg) : 0;
                _isfdEngLeftTxt.text  = $"RPM L {(failL ? 0 : (int)thrPct):D2}%\nEGT L {egtL:D3}C\nNOZ L {nozL:F0}%\nHYD A 4000\nINT  {intKg:D4}K\nG   +{curG:F1}G";
                _isfdEngRightTxt.text = $"RPM R {(failR ? 0 : (int)thrPct):D2}%\nEGT R {egtR:D3}C\nNOZ R {nozR:F0}%\nHYD B 4000\nEXT  {extKg:D4}K\nM    {mach:F2}";
            }
            if (_pfdVsiTxt != null && _aircraft.rb != null) _pfdVsiTxt.text = $"{_aircraft.rb.linearVelocity.y:+00;-00} M/S";
            if (_pfdPeakGTxt != null)
            {
                string modeStr = spdBrk > 0.12f ? "SPD BRK" : (mach >= 0.98f ? "SUPERSONIC" : "10G FLCS");
                _pfdPeakGTxt.text = $"PK +{_peakG:F1}G  |  {modeStr}";
            }

            // Col 1: 6-Station SMS
            var wm = _aircraft.weaponManager;
            string curShort = wm != null && wm.currentWeaponStation != null && wm.currentWeaponStation.WeaponInfo != null
                ? wm.currentWeaponStation.WeaponInfo.shortName : "";
            if (_smsSelTxt != null)
            {
                _smsSelTxt.text = wm != null && wm.currentWeaponStation != null && wm.currentWeaponStation.WeaponInfo != null
                    ? $"SEL: {curShort} [{wm.currentWeaponStation.GetAmmoReadout()}]" : "SEL: SAFE / NAV";
            }
            if (wm != null && wm.hardpointSets != null)
            {
                string[] tags = { "00 GUN ", "01 BLY ", "02 W-RT", "03 M-IN", "04 M-OT", "05 TIP " };
                for (int i = 0; i < 6 && i < wm.hardpointSets.Length; i++)
                {
                    var hs = wm.hardpointSets[i];
                    var mnt = hs != null ? hs.mount.WeaponMount : null;
                    string label = mnt != null ? (mnt.mountName ?? mnt.jsonKey) : "EMPTY";
                    if (label.Length > 15) label = label.Substring(0, 15);
                    if (i == 2 && _dropTank != null && _dropTank.HasJettisoned) label = "JETTISONED";
                    _smsRows[i].text = $"{tags[i]}  {label}";
                    bool isSel = mnt != null && !string.IsNullOrEmpty(curShort) && mnt.info != null && mnt.info.shortName == curShort;
                    _smsRowBg[i].color = isSel ? new Color(0.08f, 0.28f, 0.38f, 0.95f) : new Color(0.02f, 0.055f, 0.09f, 0.85f);
                    _smsRows[i].color  = isSel ? ColAmber : (mnt != null ? ColEmerald : ColSlate);
                }
            }

            // Col 2: Fuel, Nozzle Bars & Mode Pills
            float fuelFrac = Mathf.Clamp01(_aircraft.GetFuelLevel());
            if (_intFuelBar != null && _intFuelTxt != null)
            {
                _intFuelBar.sizeDelta = new Vector2(264f * fuelFrac, 14f);
                Color fc = fuelFrac > 0.25f ? ColEmerald : (fuelFrac > 0.12f ? ColAmber : ColRed);
                _intFuelImg.color = fc; _intFuelTxt.color = fc;
                _intFuelTxt.text  = $"{Mathf.RoundToInt(fuelFrac * 5904f)} KG";
            }
            if (_extFuelBar != null && _extFuelTxt != null)
            {
                if (_dropTank != null && _dropTank.AttachedTankCount > 0 && _dropTank.MaxExternalFuelKg > 1f)
                {
                    float ef = Mathf.Clamp01(_dropTank.ExternalFuelKg / _dropTank.MaxExternalFuelKg);
                    _extFuelBar.sizeDelta = new Vector2(264f * ef, 14f);
                    Color ec = ef > 0.20f ? ColCyan : ColAmber;
                    _extFuelImg.color = ec; _extFuelTxt.color = ec; _extFuelTxt.text = $"{_dropTank.ExternalFuelKg:F0} KG";
                }
                else
                {
                    _extFuelBar.sizeDelta = new Vector2(0f, 14f);
                    bool jett = _dropTank != null && _dropTank.HasJettisoned;
                    _extFuelTxt.color = jett ? ColAmber : ColSlate;
                    _extFuelTxt.text  = jett ? "JETTISON" : "CLEAN";
                }
            }

            UpdateNozzleBar(_nozBarL, _nozImgL, _nozTxtL, _animSync != null ? _animSync.NozzleRadL : 1f, failL);
            UpdateNozzleBar(_nozBarR, _nozImgR, _nozTxtR, _animSync != null ? _animSync.NozzleRadR : 1f, failR);

            if (_animSync != null)
            {
                bool gDn = _animSync.GearRetractT < 0.5f;
                if (_pillGear != null) { _pillGear.text = gDn ? "GEAR DN" : "GEAR UP"; _pillGear.color = gDn ? ColEmerald : ColSlate; }
                if (_pillFlap != null) { _pillFlap.text = $"FLAP {Mathf.RoundToInt(_animSync.FlapDeg):D2}"; _pillFlap.color = _animSync.FlapDeg > 3f ? ColCyan : ColSlate; }
                if (_pillBrk  != null) { _pillBrk.color = _animSync.BrakeS > 0.12f ? ColAmber : ColSlate; }
                if (_pillAb   != null) { _pillAb.text = abOn ? "MAX A/B" : "MIL DRY"; _pillAb.color = abOn ? ColRed : ColEmerald; }
            }
            if (_col2SysTxt != null)
            {
                _col2SysTxt.text  = dmg > 0 ? $"HYD WARN\nFBW: DEGRADED\nDMG ZONES: {dmg}" : "HYD A/B: 4000 PSI\nFBW: 9.0G DIGITAL\nAIRFRAME: INTACT";
                _col2SysTxt.color = dmg > 0 ? ColAmber : ColEmerald;
            }
        }

        private static void UpdateNozzleBar(RectTransform bar, Image img, TextMeshProUGUI txt, float rad, bool failed)
        {
            if (bar == null || img == null || txt == null) return;
            if (failed) { bar.sizeDelta = new Vector2(0f, 12f); txt.text = "FAIL"; txt.color = ColRed; return; }
            float norm = Mathf.InverseLerp(0.74f, 1.20f, rad);
            bar.sizeDelta = new Vector2(Mathf.Clamp(156f * norm, 8f, 156f), 12f);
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
            // Left Square ISFD (228x228 centered at x=-128): Live Twin-F414 Engine & Fuel Matrix
            var leftBg = CreatePanel(isfdRoot, "ISFD_LeftBg", new Vector2(-128f, 0f), new Vector2(228f, 228f), new Color(0.032f, 0.062f, 0.088f, 1f)).rectTransform;
            AddBorder(leftBg, new Vector2(228f, 228f), ColCyan, 2f);
            CreateText(leftBg, "L_Hdr", new Vector2(0f, 96f), new Vector2(216f, 22f), font, 14f, ColCyan, TextAlignmentOptions.Center, "ENG / SYS STANDBY");
            _isfdEngLeftTxt  = CreateText(leftBg, "L_Col1", new Vector2(-54f, -10f), new Vector2(106f, 196f), font, 14f, Color.white, TextAlignmentOptions.Left, "RPM L 84%\nEGT L 610C\nNOZ L 78%\nHYD A 4000\nINT  5904K\nG   +1.0G");
            _isfdEngRightTxt = CreateText(leftBg, "L_Col2", new Vector2(+54f, -10f), new Vector2(106f, 196f), font, 14f, ColEmerald,  TextAlignmentOptions.Left, "RPM R 84%\nEGT R 612C\nNOZ R 78%\nHYD B 4000\nEXT  2200K\nM    0.00");

            // Right Square ISFD (228x228 centered at x=+128): LIVE Blue-Sky / Green-Ground Standby Artificial Horizon (ADI)!
            var rightClip = CreatePanel(isfdRoot, "ISFD_RightClip", new Vector2(+128f, 0f), new Vector2(228f, 228f), Color.black).rectTransform;
            rightClip.gameObject.AddComponent<RectMask2D>();
            var hor = new GameObject("ISFD_Horizon", typeof(RectTransform));
            hor.layer = StudioLayer;
            _isfdHorizonRt = hor.GetComponent<RectTransform>();
            _isfdHorizonRt.SetParent(rightClip, false);
            _isfdHorizonRt.sizeDelta = new Vector2(440f, 440f);
            CreatePanel(_isfdHorizonRt, "ISFD_Sky", new Vector2(0f, +110f), new Vector2(440f, 220f), new Color(0.11f, 0.56f, 0.86f, 1f));
            CreatePanel(_isfdHorizonRt, "ISFD_Gnd", new Vector2(0f, -110f), new Vector2(440f, 220f), new Color(0.36f, 0.50f, 0.17f, 1f));
            CreatePanel(_isfdHorizonRt, "ISFD_HorLine", Vector2.zero, new Vector2(440f, 3f), Color.white);
            foreach (float py in new[] { -60f, -30f, +30f, +60f })
            {
                float w = Mathf.Abs(py) > 40f ? 62f : 34f;
                CreatePanel(_isfdHorizonRt, "ISFD_Rung", new Vector2(0f, py), new Vector2(w, 2f), Color.white);
            }
            // Fixed Warm-Amber Aircraft Boresight Symbol (- ] . [ -)
            CreatePanel(rightClip, "ISFD_WingL", new Vector2(-28f, 0f), new Vector2(28f, 3.5f), ColAmber);
            CreatePanel(rightClip, "ISFD_TabL",  new Vector2(-15f, -5f), new Vector2(3.5f, 10f), ColAmber);
            CreatePanel(rightClip, "ISFD_WingR", new Vector2(+28f, 0f), new Vector2(28f, 3.5f), ColAmber);
            CreatePanel(rightClip, "ISFD_TabR",  new Vector2(+15f, -5f), new Vector2(3.5f, 10f), ColAmber);
            CreatePanel(rightClip, "ISFD_Dot",   Vector2.zero, new Vector2(5f, 5f), ColAmber);
            // Left IAS & Right ALT translucent side tapes + bottom HDG banner
            CreatePanel(rightClip, "ISFD_SpdTape", new Vector2(-92f, 0f), new Vector2(44f, 228f), new Color(0.03f, 0.05f, 0.08f, 0.78f));
            CreatePanel(rightClip, "ISFD_AltTape", new Vector2(+92f, 0f), new Vector2(44f, 228f), new Color(0.03f, 0.05f, 0.08f, 0.78f));
            CreatePanel(rightClip, "ISFD_HdgBar",  new Vector2(0f, -101f), new Vector2(140f, 22f), new Color(0.03f, 0.05f, 0.08f, 0.80f));
            _isfdIasTxt = CreateText(rightClip, "ISFD_IAS", new Vector2(-92f, 0f),   new Vector2(44f, 26f),  font, 16f, ColEmerald, TextAlignmentOptions.Center, "000");
            _isfdAltTxt = CreateText(rightClip, "ISFD_ALT", new Vector2(+92f, 0f),   new Vector2(44f, 26f),  font, 15f, ColEmerald, TextAlignmentOptions.Center, "0M");
            _isfdHdgTxt = CreateText(rightClip, "ISFD_HDG", new Vector2(0f, -101f),  new Vector2(132f, 22f), font, 14f, ColCyan,    TextAlignmentOptions.Center, "HDG 360");
            AddBorder(rightClip, new Vector2(228f, 228f), ColCyan, 2f);
        }

        private static void ComposeSubRectUv(float rx, float ry, float rw, float rh, Vector2 flipScale, Vector2 flipOffset, out Vector2 scale, out Vector2 offset)
        {
            scale  = new Vector2(rw * flipScale.x, rh * flipScale.y);
            offset = new Vector2(rx + rw * flipOffset.x, ry + rh * flipOffset.y);
        }

        private void OnDestroy()
        {
            if (_ladRt != null) { _ladRt.Release(); Destroy(_ladRt); }
            if (_ladMat != null) Destroy(_ladMat);
            if (_isfdMat != null) Destroy(_isfdMat);
            if (_cockpitBounceLight != null) Destroy(_cockpitBounceLight.gameObject);
            if (_studioRoot != null) Destroy(_studioRoot);
        }

        // =====================================================================
        // NATIVE 0.35 PHYSICAL HUD SOFTWARE LOADER DRIVER
        //   Fixes stuck "[VeryLongAndVeryCoolAppName" green HUD box by cycling
        //   through authentic KF-21 avionics software modules with progress bar
        //   and cleanly hiding the loader + enabling HUD overlays when done!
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

                // Ensure initialBarScale is initialized if Initialize() wasn't triggered yet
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

                // Activate software loader sequence cleanly!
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
            float loadEnd = HudBootApps.Length * stepDur; // 3.04s across 8 modules
            float totalDur = loadEnd + 0.55f;             // hold READY at 100% for 0.55s, then vanish!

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

                // Ensure PhysicalHUD overlays & visor docking are cleanly active after boot!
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
