# Full Oracle of Ages Port Plan (100% parity on DX-HD)

Snapshot: **2026-11-30**. Status: **audit complete, execution not approved**.
This document is the master plan for replacing incremental Oracle patches with
a systematic, literal port of *Oracle of Ages* onto the single
`Links-Awakening-DX-HD` runtime. No implementation is included here.

Related documents:

- `ARCHITECTURE.md` section 9: target runtime ownership.
- `STATUS.md`: current coverage and gate.
- `ENEMY_MAPPING.md`: Oracle-vs-DX-HD enemy classification.
- `AUDIT.md`, `COVERAGE.md`, `CLEANUP.md`: legacy audit details.
- `PROJECT_PRINCIPLES.md`: source hierarchy and fidelity rules.

---

## 0. Non-negotiable rules

1. **Oracle fidelity wins.** Oracle timing, state machines, room semantics,
   text, save layout and progression are authoritative. DX-HD conveniences
   (widescreen, 60 fps, smooth camera, editor) are kept only when they do not
   change Oracle gameplay.
2. **One engine.** No Godot runtime, no second ECS, renderer, collision system,
   save system, dialogue VM or audio mixer.
3. **Data first.** Every enemy, animation, script, text string, room object and
   stat is generated from source tables. No per-ID, per-room or per-subid
   hardcode in the runtime.
4. **Literal logic.** Species behaviour is translated from
   `oracles-disasm`/`oracles-decomp` (cross-checked with `ooa-godot`). DX-HD
   supplies components; Oracle supplies decisions and timings.
5. **Mods survive.** Generated content stays in DX-HD's data formats (`.map`,
   `.atlas`, `.ani`, `.lng`, `Data/`, object templates) so maps/sprites/texts
   can still be edited without recompiling. Oracle IDs are namespaced.

### 0.1 Correction to a planning assumption

The current DX-HD checkout is **WindowsDX / Direct3D 11 only**
(`ProjectZ.csproj:4-9,31-33`; `Game1.cs:161`). It does not contain DX12, Vulkan
or OpenGL backends. Multiplatform parity is a separate backend project and is
not part of the Oracle content port. The plan preserves engine boundaries so a
backend can be added later without duplicating gameplay.

---

## 1. Executive summary

The asset layer is far ahead of the runtime layer:

| Layer | Current state |
|---|---|
| Maps | 2 stitched overworlds (196/196 rooms each), 7 room-specific maps, 36 present + 16 past interiors, 456 dungeon-group rooms; 517 generated maps (dungeon `$0e` unavailable in the source) |
| Placements | 1,198 typed rows: 789 enemy, 145 part, 264 item |
| Native enemies | **1 species, 8 instances** (`$09` Octorok); 0 bosses/minibosses |
| Animations | 1 default animation per interaction, 4 Octorok cardinal poses + PART18; no attack/hurt/death sets |
| Scripts | 23 opcodes, 4 scripts, 2 bindings, 995 no-op room-effect rows |
| Text | 0 of 2,824 Ages text IDs imported |
| Systems | 0 rings, 0 seeds, 0 Harp, 0 Oracle minimap, 0 `$550` save, 0 Oracle audio |

The gap is not “missing maps”; it is the **entity/behaviour/content layer**. The
plan therefore starts with a bulk data import (Block A), then one generic entity
adapter (Block B), then species logic in families (Block C), then scripts/text/
progression (Block D), then dungeons/UI/save/audio (Block E). Each block has a
hard gate; no block starts before the previous gate is green.

The `ooa-godot` importer is the accelerator, not the authority:
`oracles-disasm` provides data/assets/text/rooms/scripts;
`oracles-decomp` provides routine-level logic; `top` provides format and
language extraction rules; `ooa-godot` provides a working C# reconstruction and
its importer.

---

## 2. Evidence baseline (2026-11-30)

### 2.1 Source inventory

| Source | Content |
|---|---|
| `oracles-disasm` | Ages/Seasons data, rooms, object code, scripts, text.yaml, gfx, palettes; 657 object-code files; 125 script opcode slots / 93 handlers / 110 macros; 2,824 Ages text IDs |
| `oracles-decomp` | Native C transliteration: 6,866 Ages hooks, 5,514 Seasons hooks; TAS-validated logic; **no data/assets** |
| `ooa-godot` | 1,813 C# files; 173 enemy files; 64 species classes; 248 interaction files; 190 importer scripts (185 stages); Ages playable, Seasons WIP |
| `top` | Emulator-based reference; `ROM_DATA_FORMATS.md`; EU/JP/PL text extraction; no assets |
| `Links-Awakening-DX-HD` | Single MonoGame/WindowsDX engine; components, map/atlas/ani editors, shadows/lights, save/audio/UI |

### 2.2 Current generated content

| Item | Count |
|---|---:|
| Stitched overworld maps | 2 (groups 0/1) |
| Room-specific maps | 7 (6 in g0, 1 in g1) |
| Present interiors | 36 |
| Past interiors | 16 |
| Dungeon-group rooms | 456 |
| Total generated maps | 517 |
| Large rooms generated | 0 |
| Placement rows | 1,198 |
| Enemy placements | 789 (245 random, 544 deterministic) |
| Part placements | 145 |
| Item placements | 264 |
| Distinct enemy id/subid pairs | 153 (82 IDs, 72 deterministic species) |
| Native-hosted species | 1 (`$09`) |
| Hosted instances | 8 |
| Enemy source files | 108 (37 Ages + 71 common) |
| Part source files | 86 (41 Ages + 45 common) |
| Item source files | 25 (22 Ages + 3 common) |
| Interaction source files | 215 (152 Ages + 63 common) |
| Interaction atlas frames | 616 from 300 id/subid pairs / 80 IDs |
| Enemy atlas entries | 31 (30 Octorok + 1 PART18) |
| Script commands emitted | 46, in 4 scripts / 2 bindings |
| Room-effect rows | 995; 8 handlers currently no-op |
| Text imported | 0 |

Doc drift is expected; these numbers come from the current generated output and
source scan, not from the older `VERIFICATION.md` tables.

### 2.3 Why enemies do not appear today

The failure is a chain, not one bug:

1. `EnemyAtlas.EnsureBuilt` composes only `$09:$00..02`
   (`Tools/OracleAssetBuilder/EnemyAtlas.cs:40-44`).
2. `AddPlacements` skips every `Random` enemy (`:140-141`) and every enemy
   without an atlas entry (`:142-143`), so non-Octorok enemies are **dropped**,
   not rendered as `oracleSprite`.
3. `EnemyStatsTable` only creates stat rows for Octorok (`EnemyStats.cs:124-136`).
4. The host path discards `conditionMask`, `roomFlagMask`, `roomFlagValue` and
   `var03` (`EnemyAtlas.cs:159-180`), so gated placements lose their conditions.
5. Random enemy opcode `$f6` parsing drops the spawn flags
   (`RoomObjects.cs:248-256`; `RoomEnemy` has no flags field).
6. Parts and items are counted but never emitted as runtime objects
   (`InteriorBuilder.cs:62-63`, `OverworldBuilder.cs:172-173`,
   `DungeonBuilder.cs:71-72`).
7. `ObjOracleSprite` has no `InteractComponent`, so even placed NPCs cannot be
   talked to (`ObjOracleSprite.cs:156-188`).
8. `obj_Condition` masks are stored but not evaluated (`RoomObjects.cs:142-147`).

The fix is not “add more Octorok-like classes”; it is a catalog-driven factory
plus a generic host, fed by a complete import.

---

## 3. Gap analysis (100% Ages)

### 3.1 Entities and combat

#### 3.1.1 Enemy catalog

`oracles-disasm/constants/common/enemies.s` defines 100 named enemy IDs.
`ooa-godot` implements **64 `EnemyCharacter` subclasses** and **64 handler
kinds**, across 173 shared enemy files plus 88 Ages files. The complete
id-by-id classification is in `ENEMY_MAPPING.md`; the plan treats it as the
working catalog. Current hosting: **1/64 species**.

Families that must be ported:

| Family | Examples | Current |
|---|---|---|
| Ground walkers | Octorok, Moblin, Darknut, Stalfos, Gibdo, Rope, Leever, Zol/Gel, LikeLike, Armos, IronMask, PolsVoice | 1 hosted, rest dropped |
| Fliers | Keese, FireKeese, Crow, Ghini, Peahat, FlyingTile, Winged Octorok | 0 |
| Ranged/special | RiverZora, Boomerang/Arrow Moblin, Wizzrobe, Beamos, BladeTrap, SpikedBeetle, HardhatBeetle | 0 |
| Aquatic/terrain | CheepCheep, WaterTektite, SandCrab, Floormaster, Podoboo, Thwomp/Thwimp | 0 |
| Split/transform | Zol→Gel, Vire→bats, BuzzBlob, GiantGhini | 0 |
| NPC-like/Ages-only | Tokay, Deku Scrub, Subrosian, Goron, animal companions, Maple | 0 |
| Minibosses | GiantGhini, Subterror, Swoop, AnglerFish, ArmosWarrior, BlueStalfos, Smasher | 0 |
| Bosses | Aquamentus, KingMoblin, PumpkinHead, HeadThwomp, ShadowHag, Eyesoar, Smog, Plasmarine, Ramrock, Octogon, PossessedNayru, Veran, Twinrova, Ganon | 0 |

#### 3.1.2 Parts, projectiles and drops

- 86 part source files (41 Ages + 45 common) and 145 part placements.
- Projectile families already identified in `ooa-godot`: Octorok rock, Zora
  fire, Stalfos bone, Moblin boomerang/arrow, Vire/Wizzrobe projectiles,
  Aquamentus, Twinrova, Ganon, HeadThwomp/PumpkinHead/Plasmarine/Smog/
  BlueStalfos/Veran, SpikedBall, beam, orb, flame, falling fire.
- Only `PART18` (Octorok rock) is composed/instantiated.
- Drops: 264 item placements, 25 item source files, treasure/drop tables
  (`treasureAndDrops`, `chestData`, `treasureObjectData`) are not wired.
- No chest, door, key, boss-key, map/compass, fairy, heart, rupee, seed or ring
  host is emitted from Oracle placements.

#### 3.1.3 Octorok current defects (why its AI is “incomplete”)

The existing host is a useful vertical slice, but it is not the template for
bulk work:

- Hardcoded anchor `pos+8,+8`, radius 6/6, shot offsets, 1.75 knockback for
  180 ms, `_loopStart = 0` (`ObjOracleOctorok.cs:98-110,408-409`).
- Only three states, no hole/death/drop/room-clear/respawn behaviour; hole
  absorb is empty (`:439-443`).
- Wall collision reverses direction instead of the native random-cardinal
  re-angle (`:422-437`).
- No death animation, enemy-defeated flag, drop roll or respawn.
- Room gate is based on the current `OracleSession.Room`; this is correct for
  firing, but the full native screen lifecycle (spawn/despawn/reset) is not
  ported.

Block C replaces this with the generic host + a literal `OctorokCharacter`
brain; the existing class becomes a thin species adapter, not a special case.

#### 3.1.4 Entity acceptance criteria

- All 108 enemy source files / 153 id-subid pairs either have a handler row
  (`implemented`, `dynamic-special`, `deliberately-unsupported`) or an explicit
  audit row; 0 silently dropped placements.
- All 517 maps spawn their fixed, random, parameter and part rows according to
  the native stream and RNG; no `oracleSprite` fallback for a supported species.
- 0 bosses/minibosses left without a host at the end of Block C.
- Every enemy shows idle/walk/attack/hurt/death frames from imported animations.
- No runtime branch keyed by room number or hardcoded coordinate.

---

### 3.2 Animations and presentation

Current state:

- Interaction atlas: 616 entries / 300 pairs / 80 IDs, but only the **default**
  animation per interaction (`InteractionSprites.cs:110-112`;
  `EntityAtlas.cs:66-68`).
- Enemy atlas: 31 entries; Octorok only.
- `ScriptAnimation` is stored but never read by rendering
  (`OracleScriptRuntime.cs:300-317`).
- No Oracle file uses `Animator`/`AnimationComponent`; each actor has a private
  frame timer (`ObjOracleSprite.cs:191-205`, Octorok, shot, portal).
- No damage, death, attack, cutscene, transition or special-state frames;
  no item/part animation atlas.

Target:

1. Import **every** animation set for every enemy, interaction, part and item:
   default, cardinal walk, attack, shoot, hurt, death, special, script
   animations, plus terminal frame parameters (emerge/split/despawn).
2. One `OracleAnimationSet` per `(kind, id, subid)`, with:
   frame IDs, per-frame duration, anchor/offset, source rect, hitbox/collision
   rectangle if present, loop point, terminal action.
3. One runtime `OracleAnimationSink` over DX-HD `BaseAnimationComponent` /
   `AnimationComponent` / `CSprite`; no private timers.
4. One OAM/palette compositor for all content, including part/item/effect
   atlases; honor sprite palette 6/7 and grayscale inversion.
5. Batch composition with dedupe and atlas budget checks; the importer fails
   if any advertised animation cannot be composed.
6. Script `setanimation` selects the imported script animation; movement
   selects cardinal walk; combat selects hurt/death.

Acceptance: the atlas contains every animation referenced by the handler
catalog, and the runtime can play any of them by ID without knowing the species.

---

### 3.3 Scripts, cutscenes, text and events

Current state:

- Native vocabulary: 125 opcode slots (`0x80–0xFC`), 93 handlers, 110 macros.
- Current runner: 23 opcodes (`CutsceneCommandCatalog.cs:12-37`), 4 scripts,
  2 hand-written bindings (`ScriptImporter.cs:23-29`).
- `showtext` is a no-op; `playsound`/music are skipped; only memory address 1
  is supported; 5 `asm15` helpers exist, the rest throw.
- Room effects: 995 rows, 8 handlers execute empty branches; music/minimap/
  death/respawn/Maku do nothing.
- Story state: only intro flag and two script flags; no essences, dungeon
  items, boss flags, Maku disappearance, animal companion or linked secrets.
- Text: `text/ages/text.yaml` has 2,824 IDs; 0 imported; runtime still loads LA
  `.lng`.

Target:

1. Generate the complete command catalog from `code/scripting.s` and
   `include/script_commands.s`; implement all opcodes/handlers, including
   memory/room/global branches, actor movement/animation, item grants,
   text/sound/music, camera, spawn/delete, and `asm15` families.
2. Import all per-interaction scripts and cutscenes, not just two bindings;
   bind them through the object stream, not room numbers.
3. Import `text.yaml` with control codes, dictionary compression, names,
   colours, choices and positions; one Oracle textbox front-end over DX-HD's
   textbox renderer.
4. Implement every room-effect handler (music, minimap, death/respawn, Maku,
   palette, tile changes, etc.) as data-driven room events.
5. Port the Ages progression graph: 8 essences, dungeon items, boss flags,
   Maku seed, Room of Rites, animal companion, linked secrets, Harp time travel.
6. Acceptance: a scripted walkthrough reaches the endgame with the same flags,
   text and room transitions as the reference.

---

### 3.4 Game systems

| System | Current | Required |
|---|---|---|
| Rings/appraisal | 0 runtime references | 64 rings, 64 unappraised slots, box capacity 1/3/5, appraisal, duplicates, random tiers |
| Seed satchel/shooter | 0 references; portal gate always true | 5 seeds, BCD counts, Pegasus timer, underwater/raft rejection, shooter, seed trees, Gasha |
| Harp of Ages | 0 references | 3 tunes, portal/past masks, `ApplyHarpTimeWarp`, instrument input/UI |
| Minimap/map screen | LA hardcoded 16×16; Oracle handlers no-op | Oracle map geometry, visited floors, dungeon maps, Gale trees |
| Dungeon maps/keys | LA overlay | Oracle dungeon map/compass/key/boss-key state |
| Shops/minigames | LA shop objects | Business Scrub, Syrup, Vasu, Lynna/Tokay/Advance shops, shooting gallery, Wild Tokay, Goron Dance, target carts, fairy hiding |
| Inventory/HUD | LA A/B/X/Y, ocarina, photos | Oracle status bar, ring menu, seeds, essences, dungeon items, 2 face buttons |
| Save | LA key/value, 4 slots, 0 `$550` | `$550` WRAM image, 3 slots + backup, explicit save points, flags/rings/maps/companion/linked data |
| Audio | LA `awakening.gbs` only | Oracle sound banks/room music/223 songs+SFX, 4 CGB voices/8 channels, 44.1 kHz |
| Transitions | fade/instant only | walk-off/edge scroll, stairs, falls, large rooms, screen-boundary rules |
| Terrain | water/hole/lava simplified | swimming/diving, side-scroll, currents, ice, quicksand, clouds, mine carts |
| Large rooms | 0 generated | 15×11 playable, large-room camera/layout |
| Multi-floor dungeons | same-floor neighbours only | stairs/falls/floor routing, dungeon layouts |

These are not optional “polish”; several are required for the critical path
(e.g. Harp, seeds, save, dungeon items).

---

### 3.5 Current completion estimate

| Track | Estimate | Basis |
|---|---:|---|
| Ages asset layer | ~75-80% | maps/tilesets/palettes/collisions/terrain and first atlas; missing all room gfx, all non-Octorok sprites/anims, text/audio |
| Ages runtime | ~15-20% | movement/camera/collision/scripts skeleton; missing entity system, combat, UI, save, audio |
| Ages content | ~3-5% | 1 enemy species, 2 NPC scripts, 0 bosses/items/progression |
| Seasons | ~5% | tables only |

The plan deliberately measures **content parity**, not map count.

---

## 4. DX-HD capabilities and mod preservation

### 4.1 Native features to preserve

| Feature | DX-HD implementation | Oracle use |
|---|---|---|
| Dynamic shadows | shadow RT + blur + composite (`GameManager.cs:252-279`) | every actor; room shadow setters |
| Light/darkness | light RT + `LightShader`, four layers, `dungeonBlacker`, `roomDarkener` | dungeons, torches, dark rooms |
| Water/grass | field states, animated tiles, splash particles, cuttable grass | Oracle terrain, secrets, swimming |
| Particles | `ObjAnimator` + `.ani` | hits, deaths, dust, splashes |
| Continuous camera | smooth follow + stitched maps | overworld/interiors; must still honor Oracle screen rules |
| Editor | in-game map/object/animation/atlas/tileset editors | keep modding; Oracle maps editable |
| Languages | `.lng` discovery/fallback | Oracle text tables; add stable IDs |
| Settings | controls/video/audio/language | keep; map Oracle options |
| Save UI | slots/copy/delete/autosave | Oracle save slots/adapter |
| Audio | GBS player + SFX XNB | Oracle APU/PCM adapter |
| 2D rooms | `ObjLink2d`, 2D water/doors | side-scroll Oracle rooms |
| Mods | Data replacement, templates, editor | keep file formats/namespacing |

### 4.2 Mod loading matrix

| Content | Replaceable without recompile? | Constraint |
|---|---|---|
| Maps `.map`/`.map.data` | Yes | template names embedded; missing template = object disappears |
| Tilesets/PNGs/atlases | Yes | first atlas ID wins; no override order |
| Animations `.ani` | Yes | sprite filename must exist |
| Languages `.lng` | Yes | duplicate keys throw; filename selects language |
| Scripts `scripts.zScript` | Yes | LA action set only |
| Music/SFX | Partially | GBS hardcoded; SFX XNB compiled |
| Object types/templates | No | C# registration; exact constructor contract |
| Items | No | 95 hardcoded LA items |
| HUD/inventory/maps | No | LA-shaped code |
| Save schema | No | LA keys, unversioned |

### 4.3 Structure we must keep

- `GameObjectTemplates` + `ObjectSpawner` reflection contract:
  constructor `(Map, int posX, int posY, ...)` with scalar/Rectangle defaults.
- `.map` v3 + `.map.data`, `.atlas`, `.ani`, `.lng` formats and the in-game
  editors.
- Namespaced Oracle template IDs (`oracle*`) and a versioned Oracle map
  metadata section; never reuse an LA template ID.
- Oracle-specific parameters encoded as int/string/bool/Rectangle, with
  enums/arrays packed in strings if needed, so the editor and maps remain
  authorable.
- One catalog lookup for template/behaviour; no switch on room number.

### 4.4 Where Oracle fidelity overrides DX-HD

| Conflict | Decision |
|---|---|
| Seamless overworld camera vs Oracle screen-at-a-time secrets | Oracle room/scroll semantics win; smooth camera is visual only |
| LA 16×16 map overlay vs Oracle map | Replace overlay/UI; keep renderer |
| LA save slots vs `$550` | Oracle save image authoritative; DX-HD UI optional |
| LA item definitions vs Oracle items/rings | Oracle data-driven items; keep generic inventory UI shell |
| LA audio tracks vs Oracle audio | Oracle APU/data; keep output device |
| WindowsDX only | Do not claim multiplatform; isolate backend |

---

## 5. Single integration architecture

### 5.1 Layers

```
oracles-disasm / oracles-decomp / ooa-godot / top
                    |
                    v
        [Bulk import pipeline]  (offline, deterministic)
                    |
                    v
 Data/Oracle/generated/*  (TSV/BIN/PNG + manifests)
                    |
                    v
 [OracleAssetBuilder transform]  -> Data/Maps, atlases, .ani, .lng, catalogs
                    |
                    v
 Oracle runtime adapters (pure C# simulation)
                    |
                    v
 DX-HD GameObjects/components (Body, Draw, Shadow, AI, Hittable, ...)
```

The runtime never reads assembly, ROM bytes or Godot scenes.

### 5.2 Data contracts

One versioned catalog per concern, generated once and consumed by factories:

| Contract | Contents |
|---|---|
| `oracle_ages_entity_catalog.tsv` | kind, id, subid, handler, collision mode, sprites, tile base, palette, radii, damage, health, speed, flags, source |
| `oracle_ages_animation_catalog.tsv` | kind, id, subid, animation name, frames, durations, offsets, hitboxes, loop, terminal action |
| `oracle_ages_object_streams.tsv` | ordered native placements, opcode, condition/room flags, random/parameter flags, source |
| `oracle_ages_text.tsv` | text ID, control-coded payload, group, source |
| `oracle_ages_script_catalog.tsv` | opcode, handler, macro, operands, semantics |
| `oracle_ages_scripts.tsv` + bindings | interaction/actor scripts and entry guards |
| `oracle_ages_save_layout.tsv` | `$550` offsets, fields, widths, defaults |
| `oracle_ages_rings.tsv`, seeds, harp, maps, audio | system tables |
| `oracle_ages_dungeons.tsv` | floors, layouts, stairs, doors, keys, bosses |

All catalogs carry `source path + line` and a SHA-256 manifest. Counts are
validated against the source before the build proceeds.

### 5.3 Runtime adapter contracts

Pseudo-interfaces (names may change; ownership does not):

```csharp
interface IOracleActorHost
{
    Vector2 Position { get; set; }
    Vector2 Velocity { get; set; }
    float Z { get; set; }
    int Direction { get; set; }
    bool IsVisible { get; set; }
    bool IsDead { get; set; }
    Rectangle BodyBox { get; }
    void SetAnimation(OracleAnimationId id, bool restart = true);
    void SetCollision(OracleCollisionMode mode, int radiusY, int radiusX);
    void SpawnPart(int partId, Vector2 position, int angle, int speed);
    void SpawnDrop(int dropId, Vector2 position);
    void PlaySound(int soundId);
    bool RoomFlag(int flag);
    bool GlobalFlag(int flag);
}

interface IOracleActorBrain
{
    void Init(IOracleActorHost host, OracleEntityDefinition definition);
    void Update(IOracleActorHost host, OracleWorldQuery world, float dt);
    void OnHit(IOracleActorHost host, OracleHitInfo hit);
    void OnRoomEnter(IOracleActorHost host, OracleRoomContext room);
}

interface IOracleWorldQuery
{
    OracleActorRef Player { get; }
    bool TryGetActor(int slot, out OracleActorRef actor);
    bool IsSolid(Vector2 position, OracleCollisionMode mode);
    int Random();
    OracleRoomContext Room { get; }
}
```

The adapter maps Oracle primitives to DX-HD components:

| Oracle primitive | DX-HD owner |
|---|---|
| position/velocity/Z | `CPosition` + `BodyComponent` |
| body/radius/collision mode | `BodyComponent`, `BodyCollisionComponent`, `Map.IsSolid` |
| sprite/animation | `CSprite` + `BaseAnimationComponent`/`AnimationComponent` |
| hitbox/damage | `HittableComponent`, `DamageFieldComponent`, `AiDamageState` |
| push/block | `PushableComponent`, `InteractComponent` |
| shadow | `BodyDrawShadowComponent`/`DrawShadowCSpriteComponent` |
| light/lamp | `LightDrawComponent`, `ILamp` |
| projectile/part | generic `ObjOraclePart` host + `BodyComponent` |
| door/chest/teleporter | native `ObjDoor`/`ObjChest`/`ObjOverworldTeleporter` + Oracle data |
| script actor | `ObjOracleSprite` + `IOracleActorHost` |
| save/flags | `OracleSessionState` + `OracleSaveData` |
| text/UI | one Oracle textbox over DX-HD textbox renderer |
| audio | Oracle APU/PCM sink |

### 5.4 Direct importer (single converter)

`OracleAssetBuilder` is the only converter. It reads `external/oracles-disasm`
directly in C#; no `ooa-godot` pack or PowerShell pre-conversion is a build
step. The one-time ooa-godot import that bootstrapped Block A is historical and
must not be reintroduced as a dependency.

1. Extend the existing C# extractors (`EnemyStats`, `InteractionSprites`,
   `RoomObjectStreams`, `ScriptImporter`, `TextCatalog`, `OracleDungeons`,
   `ItemCatalog`, `SeedCatalog`) when a new table is needed.
2. Cross-check critical tables against `ooa-godot`/`oracles-decomp`/`top` as
   references, never as runtime inputs.
3. Fail the build on: missing ID, missing animation, unexplained placement,
   count mismatch, duplicate template, non-deterministic output.
4. Never copy Godot runtime code. Port pure C# simulation classes behind the
   adapter.

### 5.5 No parallel systems

- No second save/text/audio/script VM.
- No second entity/ECS or renderer.
- No Godot `Node2D` types in `Oracles-HD`.
- No “temporary” per-enemy classes that bypass the catalog.

---

## 6. Execution blocks

Each block is gated. A block is not “done” until its acceptance and
verification commands pass.

### Block A — Bulk deterministic import

**Status: complete (2026-11-30), self-contained since `refactor(tools)`.** The
only converter is `OracleAssetBuilder` reading `external/oracles-disasm`.
`blocka --game ages` emits 123 direct enemy rows, 2,236 unique spawnable
placements (4,336 raw upstream records including alias groups and terminators),
29 direct system tables, 995 room effects, 535 enemy / 285 part / 12 item /
5,017 interaction animation sets, 2,824 text ids and 125 opcodes / 110 macros.
The outputs are deterministic; manifests are committed. No ooa-godot pack,
PowerShell importer or `.ani` file is required. Palette 6/7 frames use a
palette-0 placeholder until Block D applies room palettes.

**Goal:** all source data, sprites, animations, text, scripts and system tables
are generated in one pass.

Tasks:

- A1 pin disasm/decomp/ooa-godot/top commits and SHA-256 manifests.
- A2 run the ooa-godot importer for Ages/common; cache outputs.
- A3 import all enemy/interaction/part/item OAM animations into atlases;
  compose every animation, not one per ID.
- A4 import `text.yaml` (2,824 IDs) + control codes/dictionary into
  `oracle_ages_text.tsv`.
- A5 generate the complete 125-slot script catalog/93 handlers from
  `code/scripting.s` + macros; import all scripts/cutscenes.
- A6 emit complete entity/part/item/object-stream catalogs with conditions,
  random flags, subids, drops.
- A7 emit rings, seeds, harp, maps, audio, save-layout tables.
- A8 validate counts, hashes, missing IDs, atlas capacity.

Acceptance:

- 0 missing IDs in the catalogs; every placement maps to a catalog row.
- 100% of advertised animations composed; no silent `continue`.
- Text count = 2,824 Ages IDs (US); script count matches source labels.
- Re-running produces byte-identical manifests.
- No runtime code added yet.

### Block B — Generic entity adapter and complete spawn

**Status: complete and live-verified (2026-11-30).** Static coverage after full
map regeneration: 563 enemy, 226 item, 126 part and 496 NPC/interaction
placements. `ObjOracleEnemy` uses the native component stack and catalog
animation; NPCs expose `InteractComponent`; parts/items use `ObjOracleProp`.
Treasure ids resolve through `treasureObjectData.s` -> interaction `$60` OAM
(96 sets). Octoroks use all four cardinal animations. The atlas packer was
changed to shelf packing to avoid an invalid 2048x131072 texture. Random
enemies use the nearest-walkable fallback until Block C's native RNG.

**Goal:** every placement exists as a native DX-HD object with body, draw,
shadow, animation, collision and interaction as required.

Tasks:

- B1 implement `IOracleActorHost`/`OracleEntityAdapter` over DX-HD.
- B2 catalog-driven `OracleEntityFactory`; delete per-species branches.
- B3 spawn fixed/random/parameter enemies, NPCs, parts, items, drops, chests,
  doors, keys, map/compass, fairy/heart/rupee/seed objects.
- B4 one animation sink; script animations/facing.
- B5 native room lifecycle/RNG/screen spawn/despawn/reset.
- B6 migrate Octorok to the generic host + `OctorokCharacter` brain.

Acceptance:

- All 517 maps load; 0 dropped placements; 0 errors in entity audit.
- Every object has a body/shadow/interaction where the source requires it.
- No `oracleSprite` fallback for a supported type.
- Random enemies respect the native 256-draw RNG/placement budget.
- Visual smoke: one map per family shows correct sprites/shadows/Y-sort.

### Block C — Literal AI and combat

**Goal:** all enemies, minibosses, bosses, parts and drops behave like Ages.

**Hito C.1 status (2026-11-30): complete.** Generic `IOracleActorBrain`
registry, native RNG/placement, combat/damage/knockback/death, native drops,
hostile parts and the surface brains (Octorok, both Moblins, Leever, Tektite,
Zol, Peahat) are implemented. `docs/AUDIT.md` section 10 records the body/
anchor/Y-sort audit and the one deferred static interaction-patch issue. C.2
(rest of the catalog) is not started.

Tasks:

- C1 port `ooa-godot` species classes in families (ground, flyer, ranged,
  aquatic, splitter, special) to `IOracleActorBrain`; use disasm/decomp as
  truth and keep `ooa-godot` as cross-check.
- C2 generic combat: hit types, damage, knockback, invulnerability, death,
  drops, room-clear flags, respawn.
- C3 generic part/projectile host: movement, bounce, terrain collision,
  lifetime, reflection, damage.
- C4 bosses/minibosses: state machines, phases, arena doors, rewards.
- C5 Octorok regression: all subids, cardinal facing, projectiles, death/drop.
- C6 cleanup: no per-ID AI switches.

Acceptance:

- 64 species classes (or documented deliberately-unsupported rows) ported.
- 0 bosses without a host; each boss has a scripted arena test.
- Damage/knockback/death/drop match reference traces for a sampled matrix.
- No actor updates outside the active room/screen.
- Performance: 60 fps with the maximum native enemy slot count.

### Block D — Scripts, text, cutscenes and progression

**Goal:** all story content and room events run.

Tasks:

- D1 complete 125-opcode runner, memory/room/global/actor/camera commands.
- D2 textbox front-end over DX-HD text renderer; all control codes/choices.
- D3 room-event handlers (music, minimap, death/respawn, Maku, palette, tiles).
- D4 cutscene tables/actors/camera/music; all 117 generated paths.
- D5 progression: essences, dungeon items, boss flags, Maku, Room of Rites,
  animal companion, linked secrets, Harp time travel.
- D6 remove LA script/text keys from the Oracle path.

Acceptance:

- Script catalog covers 125 opcodes; 0 unimplemented handlers.
- All 2,824 text IDs reachable; no LA `.lng` lookup in Oracle mode.
- Room-effect audit: 995/995 rows handled (or explicitly no-op with source
  citation).
- A full critical-path walkthrough reaches the endgame with correct flags.

### Block E — Dungeons, UI, save and audio

**Goal:** the remaining systems and 100% parity gate.

Tasks:

- E1 large rooms, multi-floor stairs/falls, dungeon layouts, doors/keys.
- E2 dungeon maps/compass/boss keys/miniboss portals.
- E3 HUD/status bar, inventory, ring menu/appraisal, seed satchel, essences.
- E4 `$550` save: 3 slots + backup, save points, copy/delete, linked secrets.
- E5 Oracle audio: sound banks/room music/APU sink.
- E6 shops/minigames/Gasha/Maple/animal companion.
- E7 final parity matrix, cleanup LA fallback.

Acceptance:

- All 16 dungeons playable floor-to-floor with correct items/keys/bosses.
- Save/load round-trips the `$550` image exactly; no LA keys in Oracle saves.
- Audio matches track IDs/room assignments; no LA GBS fallback.
- Rings/seeds/Harp/minimap/shops/minigames verified.
- Final gate: a complete Ages playthrough with 100% items, essences, bosses and
  credits, checked against reference traces.

---

## 7. Cross-cutting engineering rules

1. **No per-room/per-ID hardcode.** A reviewer must be able to add a species by
   adding a catalog/brain, not editing a switch.
2. **Fixed timestep.** Oracle logic runs at the native 60 Hz; presentation may
   interpolate. Randomness uses the imported native RNG sequence.
3. **Source citations.** Every catalog row and non-obvious branch cites
   `file:line`.
4. **Determinism.** Import and generated maps/atlases are reproducible; manifests
   record input/output hashes.
5. **No silent drops.** Importer/factory fail on missing frames, stats,
   templates or scripts.
6. **Mod namespace.** Oracle templates/IDs use `oracle*`; never collide with LA
   IDs. Map metadata is versioned.
7. **One owner per concern.** Save, text, audio, script, combat, entity, render.
8. **Cleanup after replacement.** LA fallback remains only until its Oracle
   equivalent is green; then delete it (`CLEANUP.md`).
9. **Performance budgets.** Map load, entity update, atlas memory and audio
   latency measured per block; no regression from the DX-HD baseline.
10. **Verification.** Each block adds reproducible commands and golden
    screenshots/traces to `VERIFICATION.md`.

---

## 8. Risks and decisions required

| Risk | Impact | Mitigation |
|---|---|---|
| Godot entanglement (291 `Node2D` files) | Logic port cost | Port simulation classes, not nodes; adapter owns transforms/draw |
| Seasons WIP in ooa-godot | Ages can finish first | Gate Seasons behind Ages parity |
| DX-HD is WindowsDX only | No Linux/macOS | Separate backend project; do not duplicate gameplay |
| Decomp is transliteration, no data | Logic readability | Use disasm data + decomp as behavior oracle |
| EU/JP text absent from disasm | Language parity | `top` extraction rules + original ROM only for those languages |
| Save format conflicts | Data loss | Oracle `$550` authoritative; adapter/versioning |
| Atlas capacity | Import failure | Dedupe/paging/budget validation in Block A |
| Scope | Multi-month effort | Hard gates; no block skipping |

Decisions needed before Block A:

1. Pin exact commits for all five sources.
2. Confirm ooa-godot importer outputs as the upstream data contract (vs a new
   importer).
3. Confirm `$550` save as authoritative and DX-HD save UI as optional.
4. Confirm WindowsDX scope for this phase; defer other backends.
5. Confirm Oracle namespacing (`oracle*`) and no LA template reuse.
6. Confirm Ages-first, Seasons after the Ages gate.

---

## 9. Approval gate

No Block A work starts until the plan and the six decisions in section 8 are
approved. The next action after approval is a read-only import spike (counts and
hashes only), not runtime code.

## Appendix A — Oracle enemy IDs (source catalog)

The full per-ID table is maintained in `ENEMY_MAPPING.md`. Source defines 100
named IDs in `constants/common/enemies.s`; the table below is the working
index. Status: **H** hosted, **D** direct DX-HD candidate, **A** adapt,
**O** Oracle-only, **B** boss/script, **S** stub/unused.

| ID | Name | Status | ID | Name | Status |
|---|---|---|---|---|---|
| 00 | STUB_00 | S | 40 | WIZZROBE | D |
| 01 | MERGED_TWINROVA | B | 41 | CROW | D |
| 03 | TWINROVA | B | 43 | GEL | D |
| 04 | GANON | B | 45 | PINCER | D |
| 08 | RIVER_ZORA | D | 48 | SWORD_DARKNUT | D |
| 09 | OCTOROK | **H** | 49 | SWORD_SHROUDED_STALFOS | A |
| 0a | BOOMERANG_MOBLIN | A | 4a | SWORD_MASKED_MOBLIN | A |
| 0b | LEEVER | D | 4b | BALL_AND_CHAIN_SOLDIER | O |
| 0c | ARROW_MOBLIN | A | 4c | BLUE_CROW | D |
| 0d | LYNEL | O | 4d | HARDHAT_BEETLE | D |
| 0e | BLADE_TRAP | D | 4e | ARM_MIMIC | D |
| 10 | ROPE | D | 4f | MOLDORM | A |
| 12 | GIBDO | D | 50 | FIREBALL_SHOOTER | A |
| 13 | SPARK | D | 51 | BEETLE | D |
| 14 | SPIKED_BEETLE | D | 52 | FLYING_TILE | D |
| 15 | BUBBLE | A | 53 | DRAGONFLY | O |
| 16 | BEAMOS | D | 57 | STUB_57 | S |
| 17 | GHINI | D | 58 | BUSH_OR_ROCK | B |
| 18 | BUZZBLOB | D | 59 | ITEM_DROP_PRODUCER | B |
| 19 | WHISP | O | 5a | SEEDS_ON_TREE | B |
| 1a | SAND_CRAB | D | 5d | TWINROVA_ICE | B |
| 1b | SPINY_BEETLE | D | 5e | TWINROVA_BAT | B |
| 1c | IRON_MASK | D | 60 | GANON_REVIVAL_CUTSCENE | B |
| 1d | ARMOS | D | 65-6f | STUB_65..6f | S |
| 1e | PIRANHA | D | 75 | VIRE | D |
| 20 | MASKED_MOBLIN | A | | | |
| 21 | ARROW_DARKNUT | A | | | |
| 22 | ARROW_SHROUDED_STALFOS | A | | | |
| 23 | POLS_VOICE | D | | | |
| 24 | LIKE_LIKE | D | | | |
| 25 | GOPONGA_FLOWER | D | | | |
| 27 | DEKU_SCRUB | O | | | |
| 28 | WALLMASTER | O | | | |
| 29 | PODOBOO | D | | | |
| 2a | GIANT_BLADE_TRAP | A | | | |
| 2c | CHEEP_CHEEP | D | | | |
| 2d | PODOBOO_TOWER | A | | | |
| 2e | THWIMP | D | | | |
| 2f | THWOMP | A | | | |
| 30 | TEKTITE | D | | | |
| 31 | STALFOS | D | | | |
| 32 | KEESE | D | | | |
| 33 | BABY_CUCCO | O | | | |
| 34 | ZOL | D | | | |
| 35 | FLOORMASTER | A | | | |
| 36 | CUCCO | O | | | |
| 37 | BUTTERFLY | O | | | |
| 38 | GREAT_FAIRY | B | | | |
| 39 | FIRE_KEESE | A | | | |
| 3a | WATER_TEKTITE | D | | | |
| 3b | GIANT_CUCCO | O | | | |
| 3d | SWORD_MOBLIN | D | | | |
| 3e | PEAHAT | D | | | |

Unlisted IDs are unused in the common Ages tables; see `ENEMY_MAPPING.md` for
notes and source rows.

## Appendix B — Boss/miniboss roster to port

Minibosses: GiantGhini, Subterror, Swoop, AnglerFish, ArmosWarrior,
BlueStalfos, Smasher, and the 9 Ages miniboss portal pairs.

Bosses/final actors: Aquamentus, KingMoblin, PumpkinHead, HeadThwomp,
ShadowHag, Eyesoar, Smog, Plasmarine, Ramrock, Octogon, PossessedNayru,
Veran (fairy/spider/final), Twinrova, MergedTwinrova, Ganon, GanonRevival.

## Appendix C — Part/projectile roster (`constants/*/parts.s`)

The importer must generate all rows from `partData.s`/`partCodeTable.s`; this
list is the completeness checklist. "Common" parts are shared with Seasons;
Ages-only parts are marked.

| Common | Name | Common | Name |
|---|---|---|---|
| 01 | ITEM_DROP | 29 | BEAM |
| 02 | ENEMY_DESTROYED | 2a | SPIKED_BALL |
| 03 | ORB | 30 | GREAT_FAIRY_HEART |
| 04 | BOSS_DEATH_EXPLOSION | 31 | GOPONGA_PROJECTILE |
| 05 | SWITCH | 3a | VIRE_PROJECTILE |
| 06 | LIGHTABLE_TORCH | 3f | KING_MOBLIN_BOMB |
| 07 | SHADOW | 4b | RED_TWINROVA_PROJECTILE |
| 08 | DARK_ROOM_HANDLER | 4c | TWINROVA_FLAME |
| 09 | BUTTON | 4d | BLUE_TWINROVA_PROJECTILE |
| 0b | MOVING_ORB | 4e | TWINROVA_SNOWBALL |
| 0c | BRIDGE_SPAWNER | 50 | GANON_TRIDENT |
| 0e | DETECTION_HELPER | 51 | PART_51 |
| 0f | RESPAWNABLE_BUSH | 52 | PART_52 |
| 10 | SEED_ON_TREE | 53 | BLUE_ENERGY_BEAD |
| 11 | VOLCANO_ROCK | | |
| 12 | BURNING_ENEMY | | |
| 13 | OWL_STATUE | | |
| 14 | ITEM_FROM_MAPLE | | |
| 15 | ITEM_FROM_MAPLE_2 | | |
| 17 | GASHA_TREE | | |
| 18 | OCTOROK_PROJECTILE | | |
| 19 | ZORA_FIRE | | |
| 1a | ENEMY_ARROW | | |
| 1b | LYNEL_BEAM | | |
| 1c | STALFOS_BONE | | |
| 1d | ENEMY_SWORD | | |
| 1e | DEKU_SCRUB_PROJECTILE | | |
| 1f | WIZZROBE_PROJECTILE | | |
| 20 | FIRE | | |
| 21 | MOBLIN_BOOMERANG | | |
| 22 | CUCCO_ATTACKER | | |
| 23 | FALLING_FIRE | | |
| 25 | WALL_ARROW_SHOOTER | | |
| 27 | LIGHTNING | | |
| 28 | SMALL_FAIRY | | |

| Ages-only | Name | Ages-only | Name |
|---|---|---|---|
| 0a | STUB_0a | 38 | BALL |
| 0d | STUB_0d | 39 | HEAD_THWOMP_FIREBALL |
| 16 | JABU_JABUS_BUBBLES | 3b | PART_3b |
| 24 | GROTTO_CRYSTAL | 3c | HEAD_THWOMP_CIRCULAR_PROJECTILE |
| 26 | SPARKLE | 3d | BLUE_STALFOS_PROJECTILE |
| 2b | TIMEWARP_ANIMATION | 3e | PART_3e |
| 2c | DONKEY_KONG_FLAME | 40 | HEAD_THWOMP_BOMB_DROPPER |
| 2d | VERAN_FAIRY_PROJECTILE | 41 | SHADOW_HAG_SHADOW |
| 2e | SEA_EFFECTS | 42 | PUMPKIN_HEAD_PROJECTILE |
| 2f | BABY_BALL | 43 | PLASMARINE_PROJECTILE |
| 32 | SUBTERROR_DIRT | 44 | TINGLE_BALLOON |
| 33 | ROTATABLE_SEED_THING | 45 | FALLING_BOULDER_SPAWNER |
| 34 | RAMROCK_SEED_FORM_LASER | 46 | SEED_SHOOTER_EYE_STATUE |
| 35 | RAMROCK_GLOVE_FORM_ARM | 47 | BOMB |
| 36 | CANDLE_FLAME | 48 | OCTOGON_DEPTH_CHARGE |
| 37 | VERAN_PROJECTILE | 49 | BIGBANG_BOMB_SPAWNER |
| | | 4a | SMOG_PROJECTILE |
| | | 4f | RAMROCK_SEED_FORM_ORB |
| | | 54 | ROOM_OF_RITES_FALLING_BOULDER |
| | | 55 | OCTOGON_BUBBLE |
| | | 56 | VERAN_SPIDERWEB |
| | | 57 | VERAN_ACID_POOL |
| | | 58 | VERAN_BEE_PROJECTILE |
| | | 59 | BLACK_TOWER_MOVING_FLAMES |
| | | 5a | TRIFORCE_STONE |

Boss projectiles not present in the part table are handled by their boss
classes (Aquamentus, Twinrova attack parts, Ganon attack parts, Black Tower
suction, etc.), but are still imported from source data.

## Appendix D — Interactions, items and drops

`ooa-godot` has **248 interaction files** in 32 folders. The categories that are
not hosted today include:

| Category | Files | Category | Files |
|---|---:|---|---:|
| Dungeons (levers, bridges, orbs, statues, boss keys, portals) | 83 | Family/Farore | 10/10 |
| Core interactions | 11 | Items | 3 |
| Chests | 4 | Keys | 6 |
| Seeds / seed trees / Gasha | 6/5/5 | Ground treasures | 7 |
| Shops / Vasu / Business Scrub | 3/1/3 | Push blocks | 6 |
| Bombs / Bombchus / Boomerang | 6/6/6 | Bracelet / Shovel | 8/5 |
| Dark rooms | 8 | Owl statues | 2 |
| Signs / Scripts / StoryState | 1/5/4 | World traversal | 5 |
| Decorations / Effects / Tiles | 6/3/3 | Falling boulders | 3 |
| Companions | 6 | Biggoron sword | 5 |

Drops/treasure: 264 item placements, 25 item source files, 134 Ages chests,
`treasureAndDrops.s`, `chestData.s`, `treasureObjectData.s`, 16 Gasha spots,
seed-tree refills and ring tiers. None are emitted as native chest/item/drop
objects yet.

## Appendix E — DX-HD feature checklist

| Feature | Keep | Oracle integration |
|---|---|---|
| Shadow RT/blur | Yes | all actors |
| Light RT/shader | Yes | torches, dark rooms, lamps |
| Water/grass field states | Yes | Oracle terrain, secrets |
| Particles/`.ani` | Yes | hits/deaths/splashes |
| Continuous camera | Visual only | Oracle screen rules override |
| Editor | Yes | Oracle maps/objects/atlases/animations |
| `.lng` system | Adapt | Oracle text IDs/namespacing |
| Controls/video/audio settings | Yes | add Oracle options |
| GBS player | Adapt | Oracle APU/PCM sink |
| Save UI | Adapt | `$550` image |
| WindowsDX | Current only | defer other backends |

## Appendix F — Source authority

| System | Authority |
|---|---|
| Tables/stats/rooms/warps/chests/dungeons | `oracles-disasm` |
| Object logic/timing | `oracles-decomp` (cross-check disasm) |
| Data contract/importer reference | `ooa-godot` |
| Formats/runtime readers/EU text | `top` |
| Engine/components/editor | `Links-Awakening-DX-HD` |
