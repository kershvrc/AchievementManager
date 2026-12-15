# VRChat Modular Achievement Board & Powerup Shop

A modular **VRChat UdonSharp** achievement progression system and points-based powerup shop featuring a hybrid `.txt` catalog (`AchievementsAndPowerups.txt`), Unity Editor generation and sync tools, `PlayerData` persistence, a head-locked World Space toast HUD for VR and Desktop, and per-instance gimmick toggle support.

---

## Features

- **5-Tier Progression & Points Economy:** Multi-tier achievements (`Tier : X / Y`), live single-line progress readouts, and an EXP-style horizontal fill bar (`Image.Type.Filled`) that updates in real time.
- **Hybrid `.txt` + Editor Sync Workflow:** Edit titles, descriptions, tier thresholds, point rewards, point costs, and powerup modifiers in `AchievementsAndPowerups.txt`, then sync to scene/prefab definitions via **Tools > Sync Achievements & Powerups From TXT** without recompiling code or wiping assigned `Sprite`, `AudioClip`, or `GameObject` references.
- **Built-In & Coordinate Tracking:** Tracks jumps, distance, vertical climb, fall distance, sprint time, airborne time, peak altitude (`y_high_altitude`), world ceiling (`y_ceiling`), death plane (`y_death_plane`), respawns, playtime, session time, instance crowd size (`lonewolf` / `socialite`), stillness, head nods, eye gaze/side-eye, time-of-day triggers, VR vs. Desktop platform detection, and custom/interaction events.
- **Powerups, Auras & World Toggles:** Supports double/triple jump, air dash, fall speed capping, movement/gravity/jump multipliers, player-following auras with optional bobbing and scaling, and enabling/disabling scene objects or doors.
- **VR & Desktop Head-Locked Toast HUD:** World-space toast notifications anchored to `VRCPlayerApi.TrackingDataType.Head` with queued popups, animations, and unlock audio.
- **Multi-Instance & Gimmick Support:** Designed for worlds with duplicated instance copies, keeping `PlayerData` persistence and head-locked toasts centralized while scoping per-player gimmick toggles to the active instance root.

---

## Folder Structure

```text
Assets/!!!Admin System/AchievementManager/
├── AchievementsAndPowerups.txt
├── AchievementDefinition.cs
├── PowerupDefinition.cs
├── AchievementManager.cs
├── AchievementPowerupShop.cs
├── ShopRowProxy.cs
├── AchievementStatReporter.cs
└── Editor/
    ├── AchievementsTxtSyncTool.cs
    └── ModularAchievementShopGenerator.cs
```

> Adjust paths if your project stores scripts under a different directory.

---

## Setup & Usage

1. **Configure the Catalog:** Edit `AchievementsAndPowerups.txt` using `ACH | ...` and `PWR | ...` lines to adjust names, descriptions, tier thresholds, point values, and movement/aura settings.
2. **Generate the UI & Prefab:** In Unity (`2022.3 LTS` with UdonSharp and TextMeshPro), run **Tools > Generate Achievement Board + Powerup Shop** to build the board, shop, row templates, and toast HUD.
3. **Sync Definitions:** Run **Tools > Sync Achievements & Powerups From TXT** after editing the `.txt` catalog to create or update `AchievementDefinition` and `PowerupDefinition` components while keeping assigned sprites, audio clips, and scene object references intact.
4. **Hook Up Props & Coordinates:**
   - Adjust `Ceiling Y` and `Death Plane Y` on `AchievementManager` to match your world bounds.
   - Attach `AchievementStatReporter` (or use pickup/grab tracking) on interactive props/pickups to increment `interactions` or custom stat IDs.
   - Assign aura meshes/VFX or door/barrier objects to `PowerupDefinition` / `AchievementDefinition` as needed.

---

## Multi-Instance & Icon Notes

- **Multiple UI Copies in One World:** Keep a single active `AchievementManager` + `AchievementPowerupShop` running `PlayerData` loading/tracking and a single active `toastHudAnchor` so popups and stat writes do not duplicate across instance copies. Wire each duplicated board/shop copy to its own UI containers and keep row templates inactive (`SetActive(false)`).
- **Per-Instance Gimmick Toggles:** Keep gimmick toggle state local (`BehaviourSyncMode.None`) per player and resolve target objects relative to the player's current instance root (`SetActiveInstance(...)`) so toggles only affect that player and that instance copy.
- **Transparent UI Icons:** Ensure PNG icon assets have true alpha transparency (not a baked-in background color), import with **Texture Type: Sprite (2D and UI)**, **Alpha Is Transparency** enabled, and **Filter Mode: Point (no filter)** for pixel art, and keep row `Icon` and `Fill` `Image` components configured with valid sprites and white (`#FFFFFF`) tinting.

---

## Testing Checklist

- [ ] Run **Tools > Sync Achievements & Powerups From TXT** and **Tools > Generate Achievement Board + Powerup Shop** with zero UdonSharp or C# Console errors.
- [ ] Test in Unity Play Mode / ClientSim to confirm `Tier : X / Y`, single-line counts, and EXP progress bars update live across ticks, jumps, and stat events.
- [ ] Verify `Fill` and `Icon` sprites render cleanly with transparency and without unintended clipping or background boxes.
- [ ] Verify pickups/interactions, coordinate triggers (`y_ceiling` / `y_death_plane`), shop purchases/toggles, and multi-instance behavior behave as expected.
	
## License

MIT License

Copyright (c) 2026 kershvrc

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.