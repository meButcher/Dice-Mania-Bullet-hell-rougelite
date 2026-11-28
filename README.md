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
ringed one), then it recharges (ring around the button) · Morph: hold on an enemy (slow motion, or hold its key and aim with the
mouse), release to dash into it, eat it and become it · 1/2/3 pick level-up cards · ESC pause · ENTER confirm · F5 (Editor) hot-reload data.
**Double / Triple Dice**: level-up cards (from level 6 / 14) and the Forge add a 2nd and 3rd die - one more ability at once each.
Default die: 1 Bullet · 2 Duplicate (drop a decoy of yourself that pulls enemies in and slashes them; up to 4, then boss forms) ·
3 Melee · 4 Heal · 5 Devour · 6 Refresh (refills rolls; Morph on the Mimic).
Shadow Clones: a passive from level-up cards or the Forge - clones that follow and shoot, up to 5, then they can take the
form of any enemy you have killed 100 of.
Touch: left thumb = joystick, tap an ability button = use it (aims at the nearest enemy), tap anywhere else = use the ringed one there,
tap a corner circle = roll.
Gamepad: left stick move · A / RB roll · X / Y / B use abilities 1 / 2 / 3 · RT (+ right stick) uses / aims the ringed one · D-pad picks cards · Start pause / continue.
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

## Tests
- EditMode: dice logic, CSV parsing, sheet validation, spreadsheet round trip (xlsx ↔ CSV, incl. files saved by Excel).
- PlayMode (`Assets/_Game/Tests/PlayMode`): a bot plays several waves (dice, abilities, Morph, level-ups, Forge, pause, death), a boss wave,
  click-to-use abilities with cooldowns, and a gallery that fires every dice face. Captures go to `Builds/Captures` (or `$DICEMANIA_CAPTURE_DIR`).
- CLI: `Unity -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults results.xml`
- Build UI check: `Builds/Win/DiceMania.exe -hudshots <folder>` plays a short scripted run (roll, abilities, cooldown ring,
  Morph, two dice, death), saves HUD screenshots and quits; it uses its own save slot.

## Difficulty
Waves start slow and clean (a calm opening, few grunts with 20 HP, enemies walk in from just off screen and only shoot from
about the screen edge) and escalate with the wave **and your level**: from level 5 (`LevelScaleStart`) enemy HP / damage / speed,
spawn rate and elite chance grow a little per level (`Level*Growth` in Config), and stronger types (Lancer, Warden, Hexer,
Juggernaut, Reaper) join from level 10 / 14 / 18 / 22 / 26 (`MinLevel` / `LevelWeight` in the Enemies tab).

## Edit visuals and UI
- **Models:** every model is a prefab in `Assets/_Game/Resources/Models` (`Player`, `Gun`, `Clone`, `Decoy`, `Missile`,
  `Enemy_<id>`, `EnemyBullet`, `PlayerBullet`, `Xp`, `Gold`, `Heal`, `Chest`, `Shell`, `Sandal`, and `Shape_*` for everything else).
  Change a prefab's mesh, material or scale and the game draws it that way. New enemy in the sheet? Run
  `Dice Mania → Setup → Create Model Prefabs` (never overwrites existing prefabs).
- **UI:** `Assets/_Game/Resources/UI/GameCanvas.prefab` - a Canvas that scales with the screen (1280x720 reference) with one
  panel per screen: `Panel_HUD` (TopLeft / TopCenter / TopRight / BottomLeft / BottomRight groups, and BottomCenter = the
  ability bar with `Ability_1..3`), `Panel_Menu` (one `Page_*`
  per menu page, `Page_Dev` = Dev Mode), `Panel_LevelUp`, `Panel_Forge`, `Panel_Pause`, `Panel_End`, `Panel_ScreenFx`, `Panel_Floaters`, `Panel_Banner`.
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

## Code map (`Assets/_Game/Runtime`)
| Folder | |
|---|---|
| `Data/` | CSV reader + typed definitions (`GameDatabase`) |
| `ECS/` | Components and Burst systems: Player, Weapon, Enemy, Motion, Combat (spatial hash) |
| `Presentation/` | Procedural meshes, `InstancedRenderSystem` (RenderMeshInstanced, WebGL2-safe), camera, procedural SFX, `DiceView` (the 3D HUD dice) |
| `Game/` | `GameDirector` (state machine, waves, dice, abilities + cooldowns, Morph, level-ups, Dice Forge), run state, meta save, ECS bridge |
| `UI/` | `GameUI` binds the authored canvas prefab through `UiRefs` (HUD laid out like the original, menus, level-up, Forge, pause, end) |

Editor (`Assets/_Game/Editor`): `DataWorkbook` + `SheetIO` (the spreadsheet sync), `UiPrefabBuilder` and `ModelPrefabBuilder` (create the UI / model prefabs once), builds, project setup.
