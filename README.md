# KAI KF-21 Boramae — Nuclear Option 0.35 Flagship Mod

[![Game](https://img.shields.io/badge/Nuclear%20Option-0.35.4%20(Unity%206)-0b6bcb)](#installation--安装说明)
[![Blueprinter](https://img.shields.io/badge/Blueprinter-2.2.1-2ea44f)](#installation--安装说明)
[![Release](https://img.shields.io/badge/Release-KF21__1.4.3-orange)](https://github.com/milegerackerman/KAI_KF21/releases)

Playable **KAI KF-21 Boramae (Block 1)** 4.5-generation twin-engine stealth multirole fighter mod for **Nuclear Option 0.35**, featuring a 34-part physical breakup airframe with 3D internal structure, a master-grade DCS MIL-STD-1787 3D cockpit with a B-Scope panoramic LAD touchscreen & self-contained holographic HUD + HMD, canopy fracture & loss-of-control cockpit FX, 6× 4K PBR liveries, custom digital C* FLCS, carrier operations, and soft-dependency support for 3rd-party weapon packs.

面向 **Nuclear Option 0.35** 的高完成度 **KAI KF-21 猎鹰（Boramae）** 四代半双发隐身多用途战机 Mod：对标原版 KR-67 的 34 部件真物理细分解体与 3D 航空内构、大师级精细化 3D 座舱与 DCS 军规 B-Scope 全景触控大屏（LAD）、全息 HUD 玻璃显示 + 离轴头瞄无缝切换、座舱玻璃 4 阶段破损与失控演出的深度沉浸体验、6 套 4K PBR 涂装、自研数字飞控（FLCS）、航母起降尾钩以及第三方武器包自动贴合适配。

---

## Showcase / 预览图

| Airframe & 4K PBR / 整机与涂装 | 34-Part Physical Breakup & 3D Internals / 34 部件拆解与内构 |
| :---: | :---: |
| ![Airframe](docs/preview_airframe.png) | ![34-Part Exploded](docs/preview_34part_exploded.png) |

| Master 3D Cockpit & DCS B-Scope LAD / 大师级座舱与军规大屏 | Conformal Wing Pylons / 随色共形翼下挂架 |
| :---: | :---: |
| ![Cockpit](docs/preview_cockpit.png) | ![Pylons](docs/preview_pylons_livery.png) |

---

## Key Features / 核心特性

### 1. Master-Grade 3D Cockpit, DCS MIL-STD-1787 LAD & Display-Only HUD / 大师级座舱、军规大屏与全息 HUD
- **DCS MIL-STD-1787 1536×614 Panoramic LAD** (`25 Hz` throttled, rendered only in local 1st-person cockpit for zero AI/3rd-person FPS cost) backed by an embedded anti-aliased 2K military vector backdrop:
  - **Left 50% — Square B-Scope AESA FCR**: True azimuth (`-70°..+70°`) × range (`20 / 45 / 90 km`) tactical grid, live **velocity vector tails** on every airborne contact & missile, bottom sliding azimuth scan caret, left elevation caret, right **Dynamic Launch Zone (DLZ: `Rmax` / `Rne` / `Vc`)** on lock, and `100m`-resolution altitude tags.
  - **Mid-Right — Live Twin F414 Engine & KF-21 Fuel Panel**: 4× rotating 240° arc dials (`N1 L/R`, `EGT L/R`), monotonic per-engine vertical `NOZ L/R` bars synced to live `Turbojet` thrust/RPM ratios, real orthographic **KF-21 Boramae fuel silhouette** with internal & L/R 1400L external tank fills, and 5 discrete status annunciators.
  - **Far-Right — Pure Wireframe 12-Station SMS**: 12 symmetrical vector ordnance silhouettes on swept-wing & belly pylon ticks, double-rule selected weapon box, 2×3 inventory matrix, and live `FLARE / ECM / BAY / GUN / HOOK` status.
- **Self-Contained Holographic HUD Glass + Seamless HMD (头瞄)**: Crisp alpha-blended HDR laser-green HUD strictly inside `Cockpit_HUD_Glass` (daylight readable over sunlit mountains, night-dimmed for zero bloom), hiding floating outer gauges forward while automatically restoring off-boresight HMD visor gauges when looking aside.
- **GCAS `PULL UP` Terrain Warning**: Integrated native `TerrainWarningSystem` + Betty voice alert with flashing HUD Break-X (`╲╱`) & `PULL UP` warning.
- **Canopy Fracture & Loss-of-Control Cockpit FX**: 4-stage night-safe canopy cracks + 3D shattering glass shards, cracked OLED glitch/brownout synced to native `PhysicalHUDRoot`, HOTAS buffet/hydraulic-failure pull, electrical sparks, and soft radial smoke.
- **Master Cockpit Geometry**: Rebuilt ergonomic KF-21 standard sidestick, high-detail side consoles/pedestal/eyebrow bezels, missile-lock-triggered red cockpit warning glow, and night-safe physically-lit glass & dimmed mirrors.

### 2. 34-Part Ultra-Granular Physical Breakup & 3D Internals / 34 部件超细分物理解体与 3D 内构
- Mapped **1:1 to all 34 native PhysX `UnitPart` RigidBodies** with `BVHTree`-verified recessed bulkheads, titanium I-beam spars, perforated wing ribs, twin GE F414 engine cores, and Hanwha AESA radar array.
- Realistic missile/combat structural breakup (progressive battle-damage joint weakening so missile hits cleanly tear off wings/tails/fuselage instead of tanking hits) and wreckage-released 1400L drop tanks (zero floating tanks after destruction).
- Exact `0.0 mm` nose wheel oleo ground-lock synced to native `LandingGear` suspension.

### 3. Flight Dynamics, Twin GE F414 Propulsion & Audio / 飞控、双发动力与音效
- Authentic twin **GE F414-GE-400K** thrust (**198 kN total**, Mach 1.81 dash), articulated nozzle iris petals, rotating intake compressor fans, buried afterburner glow, and supersonic Mach cone / high-G LERX vortex condensation VFX.
- Dedicated **Digital C* 10G Nz + AoA Hybrid FLCS**: zero-windup 1G hands-off auto-trim (Flight Assist ON) and bumpless Post-Stall / Cobra aerobatics (Flight Assist OFF).
- Tuned **M61A2 20mm Vulcan** (6,000 RPM, 480 rds), **RCS 0.10**, **Hanwha AESA Radar** (`70°` cone, `90 km` range), synced Unity 6 twin-jet audio, and custom takeoff music.

### 4. Conformal Pylons, Optional Carrier Tail Hook & 3rd-Party Weapon Packs / 共形挂架、航母尾钩与武器包适配
- **7 Hardpoint Sets**: internal M61A2 cannon, 4× semi-recessed conformal belly AAMs, 4× wing-conformal livery-matched pylon stations (including jettisonable **1400L Drop Tanks** with Rearm reset), and **Set 6 Optional Tail Hook** for Hyperion (`FleetCarrier1`) carrier landings & fighter-bay spawns (`hangar_R1/R2/R3`).
- Zero-crash soft-dependency support for **ErogeWeaponPack (0.3.6+)** and **AryxWeaponsPack (1.1.3+)** with a **3D 8-corner Bounds Auto-Alignment Engine** (`KF21MountAutoFitter`).
- **6× 4K 3D-Projected Seamless PBR Liveries**: BDF Ghost, PALA Splinter, ROKAF Block 1, Obsidian Stealth, Arctic Aggressor, Desert Viper.

---

## Installation / 安装说明

### Prerequisites / 前置依赖
1. **Nuclear Option `0.35.4+`**
2. **[BepInEx 5.4.x](https://github.com/BepInEx/BepInEx/releases)**
3. **Blueprinter `2.2.1+`**
4. *(Optional / 可选)* `ErogeWeaponPack` & `AryxWeaponsPack` — automatically detected and aligned if installed; not required.

### Install Steps / 安装步骤
1. Download **`KAI_KF21_1.4.3.zip`** from the [Releases](https://github.com/milegerackerman/KAI_KF21/releases) page.
2. Extract both files into your game's `BepInEx\plugins\` folder:
   ```text
   <Nuclear Option>\BepInEx\plugins\
     ├── KF21_Boramae_1.0.0.nobp
     └── KF21_Compat035.dll
   ```
3. Launch Nuclear Option and select **KF-21 Boramae** at any airbase hangar or Hyperion (`FleetCarrier1`) fighter deck.
   *(Tip: Select the **"Naval Carrier CAP (Tail Hook)"** preset or equip **Tail Hook** in Set 6 for arrested carrier landings!)*

---

## Repository Layout / 仓库结构

```text
├── README.md
├── CHANGELOG.md
├── LICENSE
├── docs/                              # Preview renders / 预览图
└── src/
    ├── compat035/
    │   ├── KF21Compat035Plugin.cs     # BepInEx/Harmony 0.35 runtime plugin (FLCS, 34-part damage, audio, nose-gear lock, carrier hooks, weapon auto-fitter)
    │   ├── KF21FullScreenLad.cs       # DCS MIL-STD-1787 1536x614 B-Scope LAD, Holographic HUD + HMD, GCAS PULL UP & Day/Night dimmer
    │   ├── KF21CockpitDamageFX.cs     # 4-stage canopy fracture, 3D glass shards, OLED glitch/brownout, HOTAS buffet & cockpit sparks/smoke
    │   └── KF21_LAD_MilBackdrop.png   # Embedded 2K anti-aliased MIL-STD-1787 vector LAD backdrop
    └── unity/
        └── KF21ModBuilder.cs          # Unity 2022.3.62f2 + Blueprinter 2.2.1 headless .nobp builder
```

> **Note**: Binary `.nobp` (`~91 MB`) and compiled `.dll` files are distributed via **GitHub Releases** rather than committed into Git history.

---

## License / 开源协议
Source code under `src/` is released under the [MIT License](LICENSE).
