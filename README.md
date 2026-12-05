# Dice Mania: Survivors (prototype)
A fusion of Vampire Survivors, dice rolls and bullet hell — the sequel to the PP Jam #8 game *Dice Mania*.

**Unity 6.6 (6000.6.2f1) · Entities (ECS) + Burst · Web (WebGL2)** · basic-shape prototype (visual pass comes later).

## Open & play
1. Open this folder in Unity Hub with **6000.6.2f1**. First import creates `Assets/_Game/Scenes/Main.unity` (or run `Dice Mania → Setup Project`).
2. Press **Play** in any scene — the game boots itself (`Bootstrap.cs`), no scene setup needed.
3. Web build: `Dice Mania → Build Web` → `Builds/Web` (or CLI: `-executeMethod DiceMania.EditorTools.WebBuild.BuildWeb`).
   Windows playtest build: `Dice Mania → Build Windows (playtest)` → `Builds/Win/DiceMania.exe` (CLI: `...WebBuild.BuildWindows`).

## Controls
WASD move · weapons auto-fire · **SPACE** (or click the die, bottom right) rolls · each die's face is an ability, shown as a
button in the **bottom-centre bar**: press **Q / E / R** (or **1 / 2 / 3**), **tap its button**, or click the battlefield (uses the
ringed one), then it recharges (ring around the button) · boss powers have their **own 3 slots**: **Z / X / C** (or
**4 / 5 / 6**), a second row above the dice buttons · Morph: hold on an enemy (slow motion, or hold its key and aim with the
mouse), release to dash into it, eat it and become it · 1/2/3 pick level-up cards · ESC pause · ENTER confirm · F5 (Editor) hot-reload data.
**Double / Triple Dice**: level-up cards (from level 6 / 14) and the Forge add a 2nd and 3rd die - one more ability at once each.
Default die: 1 Bullet · 2 Duplicate (drop a decoy of yourself that pulls enemies in and slashes them; up to 4, then boss forms) ·
3 Melee · 4 Heal · 5 Devour · 6 Refresh (refills rolls; Morph on the Mimic).
The hero always faces the mouse (the gun points there too). Heroes, enemies, clones and decoys **walk**: legs and arms swing
and the body bobs with the distance covered (`Presentation/WalkCycleSystem.cs` + the ink shader's `dmWalk`; limbs are tagged
in the meshes' UV2 by `InkMesh.SetLimb`).
**Heroes** each have their own figure (`Presentation/InkHeroes.cs`, prefabs `Models/Hero_<id>`): the Roller (student with
headphones and a die charm), the Gambler (card sharp in a fedora), the Bulwark (cricket keeper with helmet, shield and bat) and
the Mimic (cat-ear hoodie, split mask, goo arm). Clones and decoys wear your hero.

## Tutorial and codex
- **Guided tutorial:** the first run walks a new player through it one step at a time: move, auto-fire, roll, use the rolled
  ability, gems and level-ups, rolls left, the wave timer, then the Dice Forge. Each step waits until the player does it (or
  times out). A gold ring points at the part of the HUD the step is about. Until the first ability is used, enemies trickle
  in and the wave clock waits. **Skip tutorial** is on the card, and the **Tutorial** button on the main menu replays it.
  The logic is in `GameDirector.Tutorial.cs`, the card is `Panel_Tutorial` in the UI prefab.
- **Codex** (main menu, right-hand column): **Heroes** (portrait, stats, starting weapon, dice and what each face does, with
  Select / Unlock), **Enemies & Bosses** (portrait, role, stats, attacks, the waves you meet them, boss rewards, what Morph
  into them gives) and **Abilities** (every dice face, boss power, weapon, evolution, melee weapon, passive and relic, with every
  upgrade level). The text is built from the data sheets (`UI/CodexText.cs`), so it always matches the game.
  Portraits are rendered from the model prefabs by `Dice Mania → Setup → Bake Codex Portraits` into
  `Assets/_Game/Resources/Portraits` (re-run it after changing a model or adding a hero / enemy; until then the codex shows initials).
  **In action clips**: next to the portrait each hero, enemy, boss, dice face, boss power, weapon and melee weapon plays a short
  looping clip of it fighting (20 frames, 10 fps). They are recorded in play mode by the `CodexClipRecorder` test
  (`-runTests -testPlatform PlayMode -testFilter DiceMania.Tests.CodexClipRecorder`, about 5 minutes) into
  `Assets/_Game/Resources/CodexClips` as 5 x 4 frame sheets; re-run it after changing the cast or an ability. GIF copies for
  sharing: `python Tools/codex_gifs.py` → `Builds/CodexGifs`.
  The UI fits any screen shape: 16:9 and wider keep 720 units of height, narrower screens (16:10, 4:3) keep 1280 of width.
**Melee weapons**: the Melee face swings a weapon - you start with a Wooden Ruler; level-up cards offer others by rarity
(Common → Legendary: Jharu Broom, Umbrella, Cricket Bat, Hockey Stick, Frying Pan (stuns), Bamboo Lathi, Boti Blade (heals),
Plastic Chair (spin), Headmaster's Cane). Every player level and Melee face level makes the swing longer and wider.
**Duplicate upgrades** (level-up cards while Duplicate is on your dice): Extra Decoy (up to +4), Ranged Decoys (they shoot
homing missiles), or Decoys: <enemy> (they take the form of an enemy type you have killed 30 of and fire its attack, or hit
like it).
**Boss powers**: beat a boss and its power goes into the next free **boss slot (Z / X / C)** - Card Storm (Croupier), Snake
Bite (Snake Eyes), The House Wins (The House), Sandal Throw (Sandal Mom). Boss slots and dice slots never overlap: the dice
keep Q / E / R. Beating the same boss again levels its power up; with all three boss slots full you choose which to replace.
Boss powers can be used while the dice are rolling.
Shadow Clones: a passive from level-up cards or the Forge - clones that follow and shoot, up to 5, then they can take the
form of any enemy you have killed 100 of.
Touch: left thumb = joystick, tap an ability button = use it (aims at the nearest enemy), tap anywhere else = use the ringed one there,
tap a corner circle = roll.
Gamepad: left stick move · A / RB roll · X / Y / B use abilities 1 / 2 / 3 · LB / L3 / R3 use boss powers Z / X / C · RT (+ right stick) uses / aims the ringed one · D-pad picks cards · Start pause / continue.
Pause menu: sound, **screen shake** and **rumble** toggles.

**Dev Mode** (main menu, bottom right): draft a run to playtest - hero, 1-3 dice and every face on them (click a face to change
it), face level, start wave, boss, player level (you get the level-up picks), an extra weapon, Call Mom, God mode and free
rolls - then START DEV RUN. SHIFT + click steps a value back. Dev runs earn no chips and set no records.

**The Sandal Mom** (boss, wave 10 or Snake Eyes): throws a huge sandal at you - a ring shows where it lands and the shockwave
hits everything in it - and screams a stream of bullets that sweeps in from the side. Kill her and you get **Call Mom**: she
comes back as your clone every few seconds and throws sandals at the enemies; from Lv 2 a giant sandal also falls on them
every few seconds. She is a box for now (`Models/Enemy_mom`, the sandal is `Models/Sandal`).

**Dice Shields** (the weapon formerly "Orbiting Dice"): dice circle you as shields that block enemy bullets and hurt and bounce
back enemies that run into them.

## HUD
Laid out like the itch original: white "+" HP bar, `Wave: 01` + countdown, `Score:`, rolls in the bottom-left glass circle,
and the 3D die bottom right with the face fan and the ability cooldown ring (screenshots from the build's `-hudshots` mode):

![HUD](docs/media/hud_original_style.jpg)

The ability bar (bottom centre): one button per die, Q / E / R or 1 / 2 / 3 or a tap; the ringed one is what a click uses:

![Ability bar](docs/media/ability_bar.jpg)

## Game feel
Hit flash + squash + slight knockback, gun kick / muzzle flash / recoil / camera kick, shells and splats that stay on the floor,
kills that freeze then get thrown, hit-stop, damage numbers that pop, ability VFX (ice spikes, meteors, shockwaves…).
Research and the full mapping: [docs/04_GAME_FEEL.md](docs/04_GAME_FEEL.md). Every knob is in the CSV sheets.

## Performance
Everything that swarms is ECS: enemies, bullets, particles, pickups and zones are entities updated by Burst-compiled systems,
and collisions use a per-frame spatial hash (no physics engine). Drawing is GPU instancing (`Graphics.RenderMeshInstanced`,
up to 511 per call, one call per model), so a horde costs a handful of draw calls, not one per enemy.
- **Object pooling inside ECS** (`ECS/Pool.cs`): player bullets, enemy bullets and particles are never destroyed. A dead one is
  *parked* (its `Visual` and its `Projectile` / `EnemyShot` / `Particle` are enableable components, switched off: no structural
  change), `PoolSystem` lists the parked ones each frame and the next spawn reuses one. The pool is pre-warmed at boot
  (`PoolPlayerShots` / `PoolEnemyShots` / `PoolParticles` in Config.csv).
- **No per-frame garbage** from gameplay (about 1 KB a frame of HUD text), so the garbage collector does not cause hitches.
- **Models load at boot**, not when the first enemy of a new type appears mid-fight.
- **Pathfinding: a flow field** (`ECS/FlowField.cs`). The standard technique for a horde chasing one target, also called a
  Dijkstra map. Instead of one A* search per enemy, one Burst-compiled Dijkstra flood runs from the hero over a 1 m grid of
  the campus (buildings and ponds blocked, a small extra cost near walls so paths keep clear of corners). It reruns only
  when the hero steps into a new cell. Each enemy reads its cell's direction, so the cost per enemy is the same
  however big the horde. Enemies with a clear line to the hero (sphere-traced through the distance field) walk straight at
  them; only those cut off by a building follow the field. Test: zombies placed behind buildings reach the hero 20/20
  times with the field, 8/20 without it.
- **UI**: the panels that change every frame (damage numbers, screen flash, HUD) have their own nested Canvas so they
  re-mesh alone instead of the whole UI; damage numbers fade through the CanvasRenderer alpha (no text rebuild).
- Measured with `PerfStressTests` (≈380 enemies, constant fire, abilities, uncapped frame rate): ~1–2.5 ms average frame
  on the dev PC, the ECS simulation itself ≈0.25 ms (pathfinding included), and ~19,000 bullets/particles reused in 15 s with none created.

## Tests
- EditMode: dice logic, CSV parsing, sheet validation, spreadsheet round trip (xlsx ↔ CSV, incl. files saved by Excel), and
  that every copied enemy gun (Morph, clones, decoys) fires in bursts rather than every frame.
- PlayMode (`Assets/_Game/Tests/PlayMode`): a bot plays several waves (dice, abilities, Morph, level-ups, Forge, pause, death), a boss wave,
  click-to-use abilities with cooldowns, and a gallery that fires every dice face. Captures go to `Builds/Captures` (or `$DICEMANIA_CAPTURE_DIR`).
- Pathfinding (`PathfindingTests`): 20 zombies start behind buildings and ponds, run with and without the flow field.
- Tutorial / codex (`TutorialTests`): a fresh save gets the guided tutorial (steps advance, the clock waits, Skip works, the
  menu button replays it); the codex pages list every hero, enemy, boss and ability with portraits and every level.
- Perf (`PerfStressTests`): a ~380-enemy horde with the frame rate uncapped; logs frame-time percentiles, the costliest parts of the
  worst frames and pool reuse (`-testFilter DiceMania.Tests.PerfStressTests`).
- CLI: `Unity -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults results.xml`
- Build UI check: `Builds/Win/DiceMania.exe -hudshots <folder>` plays a short scripted run (roll, abilities, cooldown ring,
  Morph, two dice, death), saves HUD screenshots and quits; it uses its own save slot.

## Difficulty
Waves start slow and clean (a calm opening, few grunts with 20 HP, enemies walk in from just off screen and only shoot from
about the screen edge) and escalate with the wave **and your level**: from level 5 (`LevelScaleStart`) enemy HP / damage / speed,
spawn rate and elite chance grow a little per level (`Level*Growth` in Config), and stronger types (Lancer, Warden, Hexer,
Juggernaut, Reaper) join from level 10 / 14 / 18 / 22 / 26 (`MinLevel` / `LevelWeight` in the Enemies tab).

The cast is mostly melee, so later waves are a crowd to cut through rather than a screen of bullets: **Zombies**, **School
Bullies** (dash at you), **Creepy Dolls** (swarm) and **Cursed Dolls** (split into dolls), the heavy **Bloated Zombie**,
**Judgmental Uncle**, **Lecturing Uncle**, **Senior Bully** and **Zombie Giant** (big, slow, lots of HP, barely knocked back;
the uncles and zombies wind up a ground slam - a red ring shows where it lands, step out), **Betrayers** and
**Backstabbers** (circle round behind you, flash, then lunge). The shooters are the **Gossip Aunty**, **Nosy Aunty**,
**The Ex** and the **Toxic Ex**.

## Art style and arena
Hand-drawn look (ink outlines, cel shading, pencil hatching, marker-pen effects) on a map of the **Rajshahi University
central campus**: buildings and ponds are solid, buildings stop bullets. Built from OpenStreetMap data by
`Tools/Campus/build_campus.py` → see [docs/05_ART_STYLE_AND_CAMPUS.md](docs/05_ART_STYLE_AND_CAMPUS.md).

Map data © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors, available under the ODbL.

## Edit visuals and UI
- **Models:** every model is a prefab in `Assets/_Game/Resources/Models` (`Player`, `Gun`, `Clone`, `Decoy`, `Missile`,
  `Enemy_<id>`, `EnemyBullet`, `PlayerBullet`, `Xp`, `Gold`, `Heal`, `Chest`, `Shell`, `Sandal`, and `Shape_*` for everything else).
  Change a prefab's mesh, material or scale and the game draws it that way. New enemy in the sheet? Run
  `Dice Mania → Setup → Create Model Prefabs` (never overwrites existing prefabs). `Dice Mania → Setup → Apply Hand-Drawn
  Models` puts the hand-drawn cast into the prefabs (this one replaces their meshes).
- **UI:** `Assets/_Game/Resources/UI/GameCanvas.prefab` - a Canvas that scales with the screen (1280x720 reference) with one
  panel per screen: `Panel_HUD` (TopLeft / TopCenter / TopRight / BottomLeft / BottomRight groups, and BottomCenter = the
  ability bar with `Ability_1..3`), `Panel_Menu` (one `Page_*`
  per menu page, `Page_Dev` = Dev Mode, `Page_Heroes` / `Page_Bestiary` / `Page_Abilities` = the codex), `Panel_Tutorial`, `Panel_LevelUp`, `Panel_Forge`, `Panel_Pause`, `Panel_End`, `Panel_ScreenFx`, `Panel_Floaters`, `Panel_Banner`.
  Move and restyle anything; the code only fills in text, colours and bars through the `UiRefs` component on the root.
  Sprites are in `Assets/_Game/Art/UI`. Nothing is built at runtime. When a new version needs new UI, `Dice Mania → Setup →
  Add Missing UI to Prefab` adds only the missing parts and keeps your edits.

## Edit the game without code
Every ability, upgrade, enemy, wave and stat is in the spreadsheet **[`DiceMania_Data.xlsx`](DiceMania_Data.xlsx)** (one tab per sheet;
`Dice Mania → Data → Open Spreadsheet`). Save it with Unity open and the game data (`Assets/_Game/Resources/Data/*.csv`) updates,
live in Play mode → see [docs/03_DATA_SHEETS.md](docs/03_DATA_SHEETS.md).

## Docs
- [01 Original game analysis](docs/01_ORIGINAL_GAME_ANALYSIS.md)
- [02 Design & technical plan](docs/02_DESIGN_AND_TECH_PLAN.md)
- [03 Data sheets](docs/03_DATA_SHEETS.md)
- [04 Game feel](docs/04_GAME_FEEL.md)
- [05 Art style and the campus](docs/05_ART_STYLE_AND_CAMPUS.md)

## Code map (`Assets/_Game/Runtime`)
| Folder | |
|---|---|
| `Data/` | CSV reader + typed definitions (`GameDatabase`) |
| `ECS/` | Components and Burst systems: Player, Weapon, Enemy, Motion, Combat (spatial hash), Obstacle (campus walls), `FlowField` (pathfinding), `Pool` (bullet / particle pooling) |
| `Presentation/` | Procedural meshes, `InkMesh` / `InkModels` + `InkPeople` (the hand-drawn cast), `CampusView` (the campus arena), `InstancedRenderSystem` (RenderMeshInstanced, WebGL2-safe), camera, procedural SFX, `DiceView` (the 3D HUD dice) |
| `Game/` | `GameDirector` (state machine, waves, dice, abilities + cooldowns, Morph, level-ups, Dice Forge; `GameDirector.Powers` = boss powers, melee weapons, Duplicate upgrades), run state, meta save, ECS bridge |
| `UI/` | `GameUI` binds the authored canvas prefab through `UiRefs` (HUD laid out like the original, menus, level-up, Forge, pause, end) |

Editor (`Assets/_Game/Editor`): `DataWorkbook` + `SheetIO` (the spreadsheet sync), `UiPrefabBuilder` and `ModelPrefabBuilder` (create the UI / model prefabs once), builds, project setup.
