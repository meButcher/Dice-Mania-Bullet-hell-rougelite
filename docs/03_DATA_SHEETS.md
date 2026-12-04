# Design Spreadsheet (the game's single source of truth)

**The spreadsheet is [`DiceMania_Data.xlsx`](../DiceMania_Data.xlsx)** in the project folder: one Excel workbook with a
README tab and one tab per sheet below (frozen headers, filters, colour-coded tabs). In Unity: `Dice Mania → Data → Open Spreadsheet`.

The game itself reads the same data as CSV files in **`Assets/_Game/Resources/Data/*.csv`** (one per tab), so nothing is hard-coded.
While the Unity editor is open the workbook and the CSVs stay in sync **both ways**:

- **Save the workbook** (Excel, LibreOffice, or Google Sheets → Download .xlsx) → a moment later the changed tabs are written to their
  CSVs; if the game is running in Play mode it reloads them on the spot.
- **A CSV changes** (a code change, `git pull`, a text editor) → the workbook is rewritten from the CSVs (close it in Excel first; Unity
  says so in the Console if it is locked).
- **Both edited the same tab** → neither is overwritten; the Console names the tab and auto-sync pauses until you pick
  `Dice Mania → Data → Spreadsheet: Import (spreadsheet wins)` or `Spreadsheet: Export (CSVs win)`.
- Command line: `-executeMethod DiceMania.EditorTools.DataWorkbook.ImportBatch` / `.ExportBatch`. An EditMode test fails if the
  committed workbook and CSVs ever disagree.

**Workflow**
1. Edit a tab in `DiceMania_Data.xlsx` and save (or edit a CSV directly: comma or semicolon separated, UTF-8 both work).
2. In Play mode the game reloads by itself after a spreadsheet save; **F5 during Play** reloads by hand.
3. `Dice Mania → Data → Validate Sheets` lists typos (unknown ids, non-numbers, missing columns). The main menu also shows a warning count.
4. Rows starting with `#` are ignored (use them for notes). Column order doesn't matter; column **names** do.

| Sheet | What it controls |
|---|---|
| `Config.csv` | Global tuning: XP curve, rolls, combos, Copy rules, gold/interest, spawn limits, chips… |
| `Characters.csv` | Playable characters: HP, speed, start weapon, rolls, **starting dice** (`face|face|…;second die`) |
| `Faces.csv` | Dice faces (abilities). `Value/Count/Radius/Duration` + `…PerLevel`, unlock cost, shop weight |
| `Weapons.csv` | Auto weapons + evolutions (`EvolvesFrom` + `EvolveRequires` passive id) |
| `Passives.csv` | Level-up passive items: which stat and how much per level |
| `Relics.csv` | Forge relics (permanent run bonuses) |
| `Shop.csv` | Dice Forge offer types: weight, base cost, cost growth per wave, first wave |
| `Enemies.csv` | Enemy stats, behaviour, bullet pattern, drops, splitting, boss phases, **what you get when you Copy them** |
| `Patterns.csv` | Bullet patterns (Aimed / Spread / Ring / Spiral / Random / Summon / Stream / Sandal) |
| `Waves.csv` | Each wave: duration, spawn rates, enemy mix (`id:weight|…`), elites, HP/damage scaling, boss, spawn events |
| `Meta.csv` | Permanent upgrades bought with chips between runs |

## Column reference

### Faces.csv
The face you roll becomes your **ability**: click / tap to use it (aimed at the cursor or touch), then it recharges.
Level N value = `Value + ValuePerLevel × (N−1)` (same for Count / Radius / Duration / Cooldown). `Count` rounds down.
Description placeholders: `{value} {count} {radius} {duration} {hpcost} {cooldown}`.

| Column | Meaning |
|---|---|
| `Cooldown` / `CooldownPerLevel` | Seconds between uses (per-level change, usually negative). 0 = no cooldown |
| `Uses` | How many uses before the ability is spent (0 = unlimited until the next roll). Refresh / Magnet / Gold Rush are 1 |
| `Auto` | 1 = keeps using it while the button is held (Bullet, Melee); 0 = one use per click |

Default die (Characters → `Dice`): **1 Bullet · 2 Duplicate · 3 Melee · 4 Heal · 5 Devour · 6 Refresh** (the Mimic has Morph on 6).

| Face | Value | Count | Radius | Duration |
|---|---|---|---|---|
| bolt (Bullet) | missile damage | missiles per click | – | – |
| melee (Melee) | slash damage | – | reach of the slash arc | – |
| copy (Morph) | damage multiplier for copied attacks | – | target snap radius around the cursor | seconds you stay transformed |
| mend (Heal) | HP healed per second | – | ring radius | seconds |
| twin (Duplicate) | decoy slash damage | decoys at once (max 4) | slash reach | decoy life |
| devour | damage per 0.25s tick (+ eats bullets) | – | max dome radius | seconds (`HpCost` = HP paid) |
| reroll (Refresh) | – | extra rolls on top of the refill (0 = refill to full) | – | slow-mo seconds |
| meteor | damage | meteors | blast radius | – |
| frost | damage | – | radius | freeze seconds |
| aegis | aura damage | – | aura radius | invulnerable seconds |
| goldrush | – | – | – | seconds every kill drops gold |

Adding a **new face** needs one line of code in `GameDirector.Dice.cs → ActivateFace` (the switch on `Id`). Everything else (numbers, shop, unlocks, dice) is data.

### Enemies.csv - escalation and models
| Column | Meaning |
|---|---|
| `MinLevel` / `LevelWeight` | From player level `MinLevel` on, the enemy joins every wave's mix with this weight (+`LevelEnemyWeightGrowth` per level above). 0 = only in the waves that list it |
| `Model` | Prefab in `Resources/Models` to draw it with (empty = `Enemy_<Id>`, falling back to `Shape`) |
| `Reward` | Weapon id given when you kill it (or levelled up if you have it) - the Sandal Mom gives `mom` (Call Mom) |

Config keys for the curve: `LevelScaleStart` (no level scaling before this level), `LevelHpGrowth` / `LevelDamageGrowth`
(compounding per level past it), `LevelSpawnGrowth`, `LevelMaxAliveGrowth`, `LevelEliteGrowth`, `LevelSpeedGrowth` (linear per
level past it), `FirstWaveGrace`, `SpawnViewMargin`
(enemies spawn this far beyond the screen edge), `EnemyFireMaxDistance` (non-boss enemies only shoot from this close).
Waves `EventShape` is always a pack walking in from off screen.

### Double / Triple Dice
Each die is one ability slot (max 3): after a roll every die's face is its own ability, used with Q / E / R, 1 / 2 / 3 or its
button in the HUD's bottom-centre bar. Faces shown by several dice get the combo power in each slot.
- Level-up card: `DoubleDiceLevel` (6) and `TripleDiceLevel` (14) = first level the card can show, `ExtraDieCardWeight` = how often.
- Forge: the `ExtraDie` row in `Shop.csv`. `MaxDice` (3) caps both. A new die copies your first die's faces at Lv 1.

### The Sandal Mom (boss) and Call Mom
- **Enemies → `mom`** (wave 10 is her or Snake Eyes: `Boss` = `mom|snakeeyes` picks one). `BossPatterns` cycles
  `sandal` (a huge sandal thrown at where you stand: a ring shows where it lands, the shockwave hits you and every enemy in the
  ring), `scream` (a stream of bullets that sweeps in from one side and tracks you), `sandal3` (three at once) and rusher summons.
- **Patterns**: `Sandal` - `Count` sandals, `Spread` = blast radius, `Cooldown`; damage = `BulletDamage` × `SandalDamageMult`.
  `Stream` - `Count` bullets per volley in a `Spread`-degree cone that turns at most `Spin` degrees per volley toward you;
  damage per bullet = `BulletDamage` × `StreamDamageMult`.
- **Weapons → `mom` (Call Mom, Kind `Mom`, Weight 0 = only from killing her)**: every `Cooldown` s she comes back as your clone
  for `Life` s and throws `Count` sandals (radius `Area`, damage `Damage`) at the nearest enemies every `MomThrowEvery` s;
  enemies within `MomTaunt` go for her. From level `MomBigSandalLevel` (2) a giant sandal (`MomBigSandalRadiusMult` ×
  radius, `MomBigSandalDamageMult` × damage) also falls every `MomBigSandalEvery` s. Its upgrades show on level-up cards
  with weight `RewardUpgradeWeight`.
- The thrown sandal is the `Sandal` model prefab and the boss is `Enemy_mom` - both boxes for now, swap in the real models there.

### Dice Shields (Weapons → `orbit`)
Dice circle you as flat shields: any enemy bullet that touches one is blocked, and enemies that run into one take `Damage` and
bounce back (`Knockback`). `Count` = shields, `Speed` = spin (rad/s), `Area` = distance.

### Splitters
`SplitSpawnGrace` (s) - split-offs pop out stunned and harmless; `SplitChildHpMult` - their HP multiplier.

### Clones and decoys
- **Weapons → `clones` (Shadow Clones, Kind `Clones`)**: Count = clones (1 + 1 per level, max 5), Damage / Cooldown = their shot.
  At max level, level-up cards (and the Forge's `Clones` offer) let them take the form of any enemy with
  `CloneFormKills` (100) lifetime kills - they then fire that enemy's `CopyPattern`.
- **Faces → `twin` (Duplicate)**: click drops a decoy at your feet. Count = decoys standing at once (plus Extra Decoy cards,
  capped by `DecoyMaxCount`, 8), Value = slash damage, Radius = slash reach, Duration = life. Levels past 4 turn decoys into the
  strongest boss you have beaten. Config: `DecoyLife`, `DecoyHp`, `DecoyTaunt`, `DecoyInterval`.
  Level-up cards (weight `DecoyUpgradeCardWeight`): **Extra Decoy** (+1, up to +4), **Ranged Decoys** (from Duplicate level
  `DecoyRangedLevel` or player level 8; homing missiles for Duplicate damage x `DecoyShotDamageMult`) and **Decoys: <enemy>**
  (an enemy type with `DecoyFormKills` lifetime kills: its look and its `CopyPattern`, or for melee enemies x`CopyContactMult`
  slash damage and 1.3x reach). Ranged and enemy form replace each other.
- **Morph**: `MorphDashSpeed`, `MorphDashTimeScale` (the dash into the locked enemy), `CopyAimTimeScale` (slow motion while aiming).

### MeleeWeapons.csv (what the Melee face swings)
`Rarity` = `Common | Uncommon | Rare | Epic | Legendary` (odds: Config `RarityWeight...`; Luck and bosses beaten push them up).
`Damage`, `Reach`, `Cooldown` multiply the Melee face's own numbers; `Arc` = swing width in degrees at Lv 1 (360 = all round);
`Swings` = hits per click (a beat apart); `Special` = `none | stun | lifesteal`; `Weight` = odds within its rarity.
The swing grows with you: reach x(1 + `MeleeReachPerLevel` x (player level - 1)), width + `MeleeArcPerFaceLevel` per Melee face
level and + `MeleeArcPerLevel` per player level. A level-up card (weight `MeleeWeaponCardWeight`) offers one rolled weapon
while Melee is on your dice; runs start with the `ruler`.

### BossAbilities.csv (boss powers)
Same columns as Faces, plus `Boss` (the enemy id). Beat that boss and the level-up panel asks which slot (Q / E / R) gets its
power; dice then fill the other slots. Beating the same boss again levels the power up. Ids with code: `cardstorm`,
`snakebite`, `housewins`, `sandalthrow`.

### Weapons.csv
`Kind` = `PipShot | Orbit | Cannon | CardFan | ChipRing | Aura | Clones | Mom`. Per-level growth: Damage (+DamagePerLevel), Cooldown (×(1 − CooldownReductionPerLevel×(L−1))), Count, Pierce, Area. For **Orbit**, `Speed` = spin (rad/s) and `Area` = orbit distance. For **Aura**, `Area` = radius and `Cooldown` = tick time. Rows with `EvolvesFrom` are evolutions (offered when the base weapon is max level and you own the `EvolveRequires` passive).

**Feel columns** (how a volley *feels*, see [04_GAME_FEEL.md](04_GAME_FEEL.md)):

| Column | Meaning | Pip Shot | Cannon |
|---|---|---|---|
| `Knockback` | How far a hit shoves the enemy. Keep bullets small (they should cut through), explosions big | 0.6 | 2 |
| `Recoil` | Speed the hero is pushed back per volley (dies off in ~0.1 s) | 1.6 | 7 |
| `Kick` | Camera kick opposite the shot | 0.14 | 0.65 |
| `Shake` | Short screen vibration + gamepad rumble per volley | 0.12 | 0.45 |
| `Shell` | Casing ejected per volley: 0 none, 1 small, 2 big | 1 | 2 |

### Feel keys in Config.csv
| Key | Default | Meaning |
|---|---|---|
| `HitStopHurt` | 0.08 | Freeze frames when the player gets hit |
| `HitStopKill` | 0.02 | Tiny freeze on a kill (skipped during hordes, rate-limited by `HitStopCooldown`) |
| `HitStopElite` / `HitStopBoss` | 0.06 / 0.35 | Freeze when an elite / boss dies |
| `HitStopCooldown` | 0.3 | Minimum gap between small freezes |
| `CorpseFreeze` | 0.07 | Seconds a killed enemy hangs as a white silhouette before it's thrown |
| `CorpseThrow` | 13 | Speed the body is thrown along the killing hit |
| `SplatLife` / `ShellLife` | 14 / 8 | Seconds splats and shells stay on the floor |
| `ScreenShake`, `CameraKick`, `Recoil`, `Rumble` | 1 | Global multipliers (0 = off) |
| `DamageNumbers` | 1 | 0 hides damage numbers |

### Stats (used by Passives / Relics / Meta `Stat` columns)
`MaxHP, MoveSpeed, Might, Cooldown, Area, ProjectileCount, ProjectileSpeed, Duration, PickupRadius, Armor, Regen, Luck, Growth, Greed, RollCharges, RollRecharge, FacePower, Thorns, Revival, Interest, DoublesChance`.
Percent stats use fractions (`0.1` = +10%). `Luck` = crit chance. `DoublesChance` = chance a rolled face fires twice ("Echo").

### Enemies.csv
- `Behaviour`: `Chaser | Keeper | Turret | Rusher | Swarm | Boss | Bruiser | Flanker`. `PreferredRange` is used by Keeper/Turret/Boss.
  - **Bruiser** (heavy melee): walks up; in reach it winds up and slams the ground. `PreferredRange` = slam radius,
    `FireCooldown` = seconds between slams, `BulletDamage` = slam damage. A red ring shows where it lands.
  - **Flanker** (betrayers): circles behind the hero (away from where they look), flashes, then lunges. `FireCooldown` = seconds between lunges.
  - Big enemies are hard to knock back (knockback / (Size x 0.75)).
- `Shape`: `Sphere | Cube | Diamond`. `Size` = diameter.
- `Pattern` = a `Patterns.csv` id. `FireCooldown`, `BulletSpeed` (× pattern `SpeedMult`), `BulletDamage`, `Range`.
- `SplitInto` + `SplitCount`: spawn enemies on death.
- `BossPatterns`: `patternId:seconds|patternId:seconds|…`, cycled. Below 50% HP bosses enrage (faster).
- **Copy columns**: `CopyPattern` (the attack you get), `CopyDamageMult`, `CopyContactMult` (body-slam damage), `CopySpeedMult`, `CopyArmor`.

### Waves.csv
`Duration = 0` means "until the boss dies". `SpawnRateStart → SpawnRateEnd` (enemies/second, ramps over the wave), `MaxAlive`, `Mix` (`grunt:6|rusher:2`), `EliteChance`, `HpMult/DamageMult/SpeedMult`, `Boss` (`a|b` = one of them at random), and periodic events (`EventEvery` seconds, `EventEnemy` × `EventCount` in a `ring` around you or a `pack`). After `FinalWave` (Config) the run goes endless and reuses the last wave with growing HP.
