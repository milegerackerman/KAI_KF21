# KAI KF-21 Boramae — Nuclear Option 0.35 Flagship Mod

[![Game](https://img.shields.io/badge/Nuclear%20Option-0.35.4%20(Unity%206)-0b6bcb)](#installation--安装说明)
[![Blueprinter](https://img.shields.io/badge/Blueprinter-2.2.1-2ea44f)](#installation--安装说明)
[![Release](https://img.shields.io/badge/Release-KF21__1.3.0-orange)](https://github.com/milegerackerman/KAI_KF21/releases)

Playable **KAI KF-21 Boramae (Block 1)** 4.5-generation twin-engine stealth multirole fighter mod for **Nuclear Option 0.35**, featuring a 34-part physical breakup airframe with 3D internal structure, a DCS-grade day/night 3D cockpit with an edge-to-edge panoramic LAD touchscreen, 6× 4K PBR liveries, custom digital C* FLCS, carrier operations, and soft-dependency support for 3rd-party weapon packs.

面向 **Nuclear Option 0.35** 的高完成度 **KAI KF-21 猎鹰（Boramae）** 四代半双发隐身多用途战机 Mod：对标原版 KR-67 的 34 部件真物理细分解体与 3D 航空内构、DCS 级昼夜自适应 3D 座舱与全景触控大屏（LAD）、6 套 4K PBR 涂装、自研数字飞控（FLCS）、航母起降尾钩以及第三方武器包自动贴合适配。

---

## Showcase / 预览图

| Airframe & 4K PBR / 整机与涂装 | 34-Part Physical Breakup & 3D Internals / 34 部件拆解与内构 |
| :---: | :---: |
| ![Airframe](docs/preview_airframe.png) | ![34-Part Exploded](docs/preview_34part_exploded.png) |

| DCS-Grade 3D Cockpit & Panoramic LAD / 座舱与全景大屏 | Conformal Wing Pylons / 随色共形翼下挂架 |
| :---: | :---: |
| ![Cockpit](docs/preview_cockpit.png) | ![Pylons](docs/preview_pylons_livery.png) |

---

## Key Features / 核心特性

### 1. 34-Part Ultra-Granular Physical Breakup & 3D Internals / 34 部件超细分物理解体与 3D 内构
- Mapped **1:1 to all 34 native PhysX `UnitPart` RigidBodies** (radome, detachable cockpit pod with canopy + nose gear, forward spine, belly 4-missile keel, left/right LERX, DSI intakes + spinning fans, main gear bays, aft spine, tail sting, twin F414 engine nacelles, nozzles, canted vertical tails, stabilators, 3-stage wings + swept leading edges + flaps/ailerons).
- `BVHTree`-verified recessed aerospace bulkheads, titanium I-beam spars, perforated wing ribs, twin GE F414 engine cores, and Hanwha AESA radar array with **zero exterior poke-through**.
- Native `Shader Graphs/AircraftSkin` per-part progressive battle damage (scorch → bullet perforations → full 34-part physical tumbling), with conformal pylons and missiles tumbling attached to broken wings.

### 2. DCS-Grade Day/Night 3D Cockpit & Panoramic LAD / DCS 级昼夜座舱与 1536×614 全景大屏
- Custom **1536×614 edge-to-edge KAI LAD** (`25 Hz` throttled, rendered only in local 1st-person cockpit for zero AI/3rd-person FPS cost) with live **Optics PiP** embedded in Columns 1–2, AESA radar, RWR, stores map, ISFD artificial horizon, and an 8-module software boot loader.
- Physically-lit transparent canopy & HUD glass (zero night auto-exposure whiteout, zero curved-glass reflection orbs) paired with a fighter-jet **Night Dimmer** keeping backlit consoles, warning LEDs, rearview mirrors, and screens crisp and bloom-free at night.
- Fully animated stick, dual throttle, gear lever, rudder pedals, canopy jettison, and HMD cockpit blanking.

### 3. Flight Dynamics, Twin GE F414 Propulsion & Audio / 飞控、双发动力与音效
- Authentic twin **GE F414-GE-400K** thrust (**198 kN total** = 64 kN dry + 35 kN AB × 2, Mach 1.81 dash), articulated nozzle iris petals, rotating intake compressor fans, buried afterburner glow, and supersonic Mach cone / high-G LERX vortex condensation VFX.
- Dedicated **Digital C* 10G Nz + AoA Hybrid FLCS**: zero-windup 1G hands-off auto-trim (Flight Assist ON) and bumpless Post-Stall / Cobra aerobatics (Flight Assist OFF).
- Tuned **M61A2 20mm Vulcan** (6,000 RPM, 480 rds), **RCS 0.10**, **Hanwha AESA Radar** (`70°` cone, `90 km` range), synced Unity 6 twin-jet audio, and custom takeoff music.

### 4. Conformal Pylons, Optional Carrier Tail Hook & 3rd-Party Weapon Packs / 共形挂架、航母尾钩与武器包适配
- **7 Hardpoint Sets**: internal M61A2 cannon, 4× semi-recessed conformal belly AAMs (with drop-launch animation), 4× wing-conformal livery-matched pylon stations (including jettisonable **1400L Drop Tanks** with Rearm reset), and **Set 6 Optional Tail Hook** for Hyperion (`FleetCarrier1`) carrier landings & fighter-bay spawns (`hangar_R1/R2/R3`).
- Zero-crash soft-dependency support for **ErogeWeaponPack (0.3.6+)** and **AryxWeaponsPack (1.1.3+)** with a **3D 8-corner Bounds Auto-Alignment Engine** (`KF21MountAutoFitter`) and heavy-AGM landing gear suspension compensation.
- **6× 4K 3D-Projected Seamless PBR Liveries**: BDF Ghost, PALA Splinter, ROKAF Block 1, Obsidian Stealth, Arctic Aggressor, Desert Viper.

---

## Installation / 安装说明

### Prerequisites / 前置依赖
1. **Nuclear Option `0.35.4+`**
2. **[BepInEx 5.4.x](https://github.com/BepInEx/BepInEx/releases)**
3. **Blueprinter `2.2.1+`**
4. *(Optional / 可选)* `ErogeWeaponPack` & `AryxWeaponsPack` — automatically detected and aligned if installed; not required.

### Install Steps / 安装步骤
1. Download **`KAI_KF21_1.3.0.zip`** from the [Releases](https://github.com/milegerackerman/KAI_KF21/releases) page.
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
├── docs/                           # Preview renders / 预览图
└── src/
    ├── compat035/
    │   ├── KF21Compat035Plugin.cs  # BepInEx/Harmony 0.35 runtime plugin (FLCS, 34-part damage, audio, weapon auto-fitter, carrier hooks)
    │   └── KF21FullScreenLad.cs    # 1536x614 panoramic LAD, live Optics PiP, 8-module boot loader & Day/Night dimmer
    └── unity/
        └── KF21ModBuilder.cs       # Unity 2022.3.62f2 + Blueprinter 2.2.1 headless .nobp builder
```

> **Note**: Binary `.nobp` (`~80 MB`) and compiled `.dll` files are distributed via **GitHub Releases** rather than committed into Git history.

---

## License / 开源协议
Source code under `src/` is released under the [MIT License](LICENSE).
