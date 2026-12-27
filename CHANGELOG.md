# Changelog — KAI KF-21 Boramae Mod

## KF21_1.4.0 (2026-12-27) — Master 3D Cockpit, DCS MIL-STD-1787 MFD, Holo HUD + HMD & Combat Immersion Update
- **DCS MIL-STD-1787 Panoramic LAD Overhaul**: Replaced card-style UI with an embedded 2K anti-aliased military vector backdrop (`1536×614`), featuring a 50%-width Square B-Scope AESA FCR (velocity vector tails, bottom sliding scan caret, left elevation caret, right DLZ `Rmax/Rne/Vc` launch scale, `100m` altitude tags), 4× rotating 240° F414 engine arc dials + monotonic per-engine `NOZ L/R` bars reading live `Turbojet` thrust/RPM, authentic orthographic KF-21 Boramae fuel silhouette, and a pure wireframe 12-station SMS.
- **Master 3D Cockpit & Standard KF-21 Sidestick**: Rebuilt the entire cockpit with higher-density beveled side consoles, pedestal/eyebrow details, ergonomic standard KF-21 sidestick, accurate `KF21_StatusPartMap` damage decal alignment, and missile-lock-triggered red cockpit lighting (no longer triggered by flares).
- **Display-Only Holographic HUD Glass + Seamless Off-Boresight HMD**: Zoned all forward flight/combat telemetry strictly inside `Cockpit_HUD_Glass` using crisp daylight-readable alpha-blended HDR laser-green (with night dimmer & dimmed canopy mirrors), automatically hiding floating outer gauges forward while seamlessly restoring HMD visor gauges when looking off-boresight.
- **GCAS `PULL UP` Terrain Warning**: Hooked native `TerrainWarningSystem` + Betty voice alert with flashing HUD Break-X (`╲╱`) + `PULL UP` banner and LAD/eyebrow warnings.
- **Canopy Destruction & Loss-of-Control Cockpit FX**: Added 4-stage night-safe canopy fracture textures, 3D shattering glass shards, soft radial smoke & sparks (zero error flood), HOTAS buffet/hydraulic-failure pull, and OLED glitch/brownout synced to native `PhysicalHUDRoot`.
- **Nose Wheel Ground-Lock, Realistic Combat Breakup & Floating Drop Tank Fix**: Fixed nose wheel sinking via live `partLookup` oleo stroke compensation, tuned `PartJoint` break thresholds + quadratic battle-damage weakening so missile hits realistically break apart the airframe, and fixed 1400L drop tanks floating in midair after aircraft destruction.

## KF21_1.3.0 (2026-12-27) — Night Cockpit, Hyperion Carrier & Clean .nobp Release
- **Night Canopy & HUD Glass Fix**: Switched `Mat_KF21_CanopyGlass` and `Mat_KF21_HUD_Glass` from `URP/Unlit` to physically-lit `URP/Lit` Transparent (`_Metallic=0`, `_Smoothness=0`, `_SpecularHighlights=0`, `_EnvironmentReflections=0`, `_EmissionColor=black`), eliminating both +8 EV night auto-exposure whiteout and circular curved-glass light orbs.
- **Fighter-Jet Night Dimmer**: Reversed night emission scaling so backlit panels (`0.24×`), warning LEDs (`0.20×`), 3 canopy rearview mirrors (`0.03×`), LAD/ISFD displays (`0.40× / 0.36×`), and under-seat fill (`0.14`) stay crisp and comfortable below URP HDR Bloom threshold at night.
- **Hyperion (`FleetCarrier1`) Fighter Hangar Fix & Deck Stability**: Blocked helipad `FleetCarrier1/hangar_F` at runtime (`Hangar.Awake` + `Hangar.CanSpawnAircraft`) and in `OpAddAircraftToHangars`, ensuring KF-21 spawns strictly in KR-67 fighter bays (`hangar_R1 / R2 / R3`) with matched landing gear suspension damping (`<= 1.65×`).
- **Optional Tail Hook Repositioned & Auto-Deploy Fixed**: Moved Set 6 Tail Hook forward `+0.60 m` (`Z: -3.10 → -2.50`, clear of exhaust nozzle collars), fixed `TailHook.Start()` initialization, and added carrier-approach auto-deploy (`5–160 m` AGL, gear down, `< 425 km/h`).
- **Clean `.nobp` Build**: Mapped all internal hydraulic/avionics materials (`Mat_KF21_InnerDark`, `Mat_KF21_PipeRed`, `Mat_KF21_PipeYellow` — zero unmapped warnings), baked fixed `_BasecolorDmg.a` polarity into all 6× 4K liveries, and baked night-safe glass natively into `KF21_Boramae_1.0.0.nobp`.

## KF21_1.2.0 (2026-12-26)
- 34/34 native KR-67 `UnitPart` ultra-granular physical breakup + `BVHTree` zero-clipping 3D internal structure.
- Fixed inverted `_BasecolorDmg.a` polarity (12.7 mm skin disappearance bug) + per-renderer material isolation.
- Fixed Unity 6 engine audio regression (`playOnAwake` + rolloff curves), 1400L Drop Tank zombie `JammingPod` visual bug, and FLCS post-turn pitch-up integrator windup / Assist-OFF trim preservation.
- Balanced `PartJoint` reinforcement (`4.5× / 380k`, `solverIterations = 16`).
