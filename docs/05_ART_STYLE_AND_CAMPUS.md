# 05 Hand-drawn art style and the Rajshahi University campus (branch `artstyle-1`)

The arena is the **central campus of Rajshahi University** (the Central Library, the Senate building, Paris Road, Shabash
Bangladesh, the Martyred Intellectual Memorial, the Central Shaheed Minar and the stadium), drawn like a small illustrated
city: painted paper ground, inked outlines, buildings with windows, round trees. The hero, enemies, bosses and effects use the
same ink-and-marker look.

Map data © OpenStreetMap contributors, available under the Open Database Licence (ODbL), https://www.openstreetmap.org/copyright.
The credit is shown on the main menu (`Panel_Menu/MapCredit`) and must stay in any build that uses the campus.

## How the campus is made

1. `Tools/Campus/fetch_campus.py out.json` downloads the campus area from OpenStreetMap (Overpass API). The extract is kept
   in `Tools/Campus/osm.json`, so you only need this to refresh the map.
2. `Tools/Campus/build_campus.py [osm.json] [out.json] [preview.png]` (Python 3 with `shapely` 2.x and `numpy`; `Pillow` for
   the preview) turns it into `Assets/_Game/Resources/Campus/Campus.json`:
   - a 760 m square around the central campus becomes the 110 x 110 unit arena (`ArenaHalfSize` 55, about 6.9 m per unit);
     scenery is drawn out to 80 units beyond that, behind a low brick wall. North is +z (up the screen).
   - the origin moves to the nearest open spot (the hero spawns there), currently the lawn south of the Library.
   - ground layers (lawns, pitches, woods, paths, plazas, roads, ponds) as triangles, ink lines along their edges, building
     footprints with heights from `building:levels` (or a guess from the building type and size), the stadium as stands with
     four gates, trees (mapped ones plus rows along the campus roads), the three landmarks, and two collision grids.
   Trees keep a whole crown's width (0.85 units) clear of buildings and ponds, stay off roads, landmarks and the arena wall,
   and the wall itself (`wall` in the JSON) is broken wherever it would cross a pond, a building or the stands.
   Run it again after changing the plot (`CENTER`, `SIZE_M`) or the palette; the game picks up the new file.
3. `CampusView` (Runtime/Presentation) builds the meshes at startup; without `Campus.json` the old neon arena is used.

## Collision

`Campus.json` carries two signed-distance grids (0.5 units per cell): **walk** (buildings, stands, monuments and ponds) and
**shot** (no ponds: bullets fly over water). `ObstacleSystem` (Burst) pushes the hero, enemies, decoys and clones out of walls,
lets chasing enemies slide around corners toward the hero, and stops bullets from both sides at walls with a puff of plaster
dust. Scenery between the camera and the hero dissolves (dithered), so the hero is never hidden.

## Shaders (`Assets/_Game/Resources/Shaders`)

| Shader | Look |
|---|---|
| `DMInstanced` (DiceMania/Instanced) | two-band cel shading with a cool shadow, pencil hatching in shadow, a boiling ink outline (inverted hull along smoothed normals in UV3, 8 fps wobble), building windows from UV1, see-through near the hero for scenery |
| `DMGlow` (DiceMania/Glow) | marker blobs and tapered brush strokes (flashes, halos, trails, sparks): pale core, darker rim, edges redrawn at 8 fps |
| `DMAdditive` (DiceMania/Additive) | zones and rings: light wash with drifting hatching and an inked rim |
| `DMPaper` (DiceMania/Paper) | campus ground and ink lines: paper grain, grass ticks, mown stripes, water ripples, brick paving |
| `DMInk.cginc` | shared helpers (noise, dither, cel shading, the see-through cut-out) |

Colour conventions: opaque `Visual.Color.a` of 0.8 or more draws flat (the white hit flash); marker meshes use `a` as opacity.
Model vertex colours: rgb = paint, alpha = how much the entity colour replaces it (1 = body takes the enemy's colour from the
Enemies sheet, 0 = fixed paint such as eyes, skin and hair).

## Characters (`InkModels`)

`Dice Mania → Setup → Apply Hand-Drawn Models` writes the models to `Assets/_Game/Art/Meshes/Ink` and puts them into the prefabs
in `Resources/Models` (unlike Create Model Prefabs, this one replaces the prefabs' meshes):

| Prefab | Model |
|---|---|
| Player, Clone, Decoy | a student with a backpack (body takes the hero colour) |
| grunt / fatzombie / juggernaut | Zombie / Bloated Zombie / Zombie Giant: arms out, X eye, torn shirt (`InkPeople.Zombie`) |
| swarmer / splitter | Creepy Doll / Cursed Doll: big porcelain head, button eyes, stitched smile, yarn pigtails |
| rusher / seniorbully | School Bully / Senior Bully: backwards cap, jacket, fists up |
| brute / warden | Judgmental Uncle (pot belly, moustache, wagging finger) / Lecturing Uncle (prayer cap, rolled newspaper) |
| gunner / spinner | Gossip Aunty (hand at her mouth, handbag) / Nosy Aunty (tea cup, binoculars) |
| lancer / reaper | Betrayer (hood, knife behind the back) / Backstabber (half-mask, two knives) |
| sniper / hexer | The Ex (sunglasses, phone, broken-heart badge) / Toxic Ex (arms crossed, cracked green heart) |
| other ids by Shape | the older blob / golem / imp models |
| The Croupier | a dealer in a waistcoat, green visor and a fan of cards |
| Snake Eyes | a coiled snake whose eyes are two dice showing one pip |
| The House | a casino house with glowing window eyes and a door mouth |
| The Sandal Mom | in a sari, hair in a bun, one sandal raised |
| Sandal, Gold, Chest, Heal | a rubber sandal, a coin, a treasure chest, a heart |

All models fit a unit box centred on the origin and face +x, so sizes and facing in the game are unchanged.

## Tools and licences

The Pocket City skill (installed in `E:\Claude-Skills\pocket-city`) inspired this pipeline, but it is licensed PolyForm
Noncommercial: none of its code or output is in this project. The campus scripts and all shaders here are original.
