# Changelog — KAI KF-21 Boramae Mod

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
