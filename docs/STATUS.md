# Progress and parity tracker

Snapshot: **2026-11-30**, full-port audit superseding the P0.1/P0.2/P1.1
snapshot (2 stitched overworlds, 7 room-specific maps, 36 present + 16 past
interiors, 456 dungeon rooms, 7 surface species via typed brains). Base
Links-Awakening-DX-HD v2.0.6
(`2e68849`). Master plan: `FULL_PORT_PLAN.md`.

Status legend:

- **Done** - implemented and verified for the stated scope.
- **Partial** - implemented for a subset, or verified only visually.
- **Not started** - no implementation.
- **Blocked** - needs a decision or missing source data.

## 0. Full-port baseline (2026-11-30)

The detailed audit and execution plan are in `FULL_PORT_PLAN.md`. The short
version:

| Area | Current | Target |
|---|---|---|
| Maps | 517 generated (2 overworlds, 7 room-specific, 52 interiors, 456 dungeon-group rooms) | same, plus large rooms/stairs/floors |
| Enemy placements | 2,236 typed rows; 563 enemy / 226 item / 126 part / 496 NPC | all instantiated from source |
| Native enemy hosts | 7 surface species via typed brains; 143 catalog rows | 64 species classes + bosses/parts |
| Animations | all 535 enemy / 285 part / 12 item / 5,901 interaction sets imported | every animation for every actor |
| Scripts | 23 opcodes, 4 scripts, 2 bindings | 125 opcodes/93 handlers, all content |
| Text | 0 of 2,824 Ages IDs | full text.yaml import |
| Systems | 0 rings/seeds/Harp/minimap/`$550` save/Oracle audio | full parity |

### Block A complete (2026-11-30)

`blocka --game ages` now produces the deterministic data layer:

| Catalog | Rows |
|---|---:|
| Enemy catalog | 123 |
| Unique spawnable placements | 2,236 (4,336 raw records incl. aliases/terminators) |
| Direct system tables | 29 |
| Room effects | 995 |
| Enemy animation sets | 535 |
| Part animation sets | 285 |
| Item animation sets | 12 |
| Interaction animation sets | 5,017 |
| Text IDs | 2,824 |
| Script opcodes / macros | 125 / 110 |

`blocka` is self-contained: it reads only `external/oracles-disasm` and works
with `Data/Oracle` absent. Source pins, catalogs, coverage and SHA-256 manifests
are committed. No `.ani` files are generated. Palette 6/7 frames use a
deterministic palette-0 placeholder until Block D applies the room palette.
`ENEMY_MAPPING.md` remains the per-ID classification; `FULL_PORT_PLAN.md`
supersedes older coverage counts where they disagree.

### Block B complete and verified (2026-11-30)

- `ObjOracleEnemy` is the generic native host: body, draw, shadow, hittable,
  damage, pushable and catalog-driven animation. `oracleEnemy` is emitted for
  every enemy with a stat row. Block C replaced the provisional random placement
  with the native 256-draw RNG and a full body-footprint clearance check.
- `ObjOracleSprite` exposes `InteractComponent` for NPCs.
- `ObjOracleProp` renders part/item catalog frames with native draw/shadow.
- Treasure ids are resolved through `treasureObjectData.s` -> interaction `$60`
  OAM (96 sets); all 226 `oracleItem` placements have real frames.
- Octoroks use all four native cardinal animations; the previous “always up”
  bug was the single-animation runtime loader.
- The atlas packer now uses shelf packing; the old 2048x131072 interaction
  texture that crashed the GPU loader is now 2048x4096.
- Static coverage: 563 enemy, 226 item, 126 part and 496 NPC/interaction
  placements. Live captures verified enemies, items, part `$5a`, shadows and
  Y-sort in g0.

Remaining boundary: NPC dialogue/script dispatch is Block D.

### Block C Hito C.1 complete (2026-11-30)

The generic combat vertical slice is in place for the Ages surface fauna:

- `IOracleActorBrain` + `OracleActor` facade + `OracleEnemyBrainRegistry`
  keyed by `(game, family)`. `ObjOracleEnemy` owns only components and
  presentation; it contains no species switches. Registered C.1 families:
  Octorok `$09`, boomerang Moblin `$0a`, Leever `$0b`, arrow Moblin `$0c`,
  Tektite `$30`, Zol `$34`, Peahat `$3e`; unknown rows use the explicit
  `OracleWanderBrain` fallback.
- Native `OracleNativeRandom` (bank0 16-bit LFSR, seeds `$37/$0d`) and the
  source `generateRandomBuffer`/`0x40`-attempt placement path. Random enemies
  now use the 256-draw room permutation, reservations, room bounds, collision
  tiles and a full body-footprint check.
- Combat reads `enemyData.s` collision modes, `objectCollisionTable.s` effects,
  `itemDropTables`/sets/probabilities and `partData.s`/part code contracts.
  Sword, boomerang, bomb, seed, burn, stun/no-knockback and shield responses
  are data-driven; invulnerability blink/knockback use the DX-HD damage state.
- Native death puff (`PART_ENEMY_DESTROYED $02`) then `PART_ITEM_DROP $01`
  with real heart/rupee/bomb/seed/ore/fairy rewards. Hostile parts use the
  shared `ObjOracleProjectile` host, native angle animation, wall contract,
  Link damage and shield deflection.
- Live checks: sword hits/death and drop rolls in the trace; projectile
  spawn/wall/contact traces; the user verified rock damage, shield blocking and
  drop pickup in play.

Known deferred issue: a few static interaction/tile sprites (for example an
overworld rock and a trigger) show a small mismatched patch/flicker. This is
not enemy/combat logic; it is suspected OAM/tile composition and is recorded
for the later presentation pass.

### Block C Hito C.2 first wave (2026-11-30)

The first C.2 wave is implemented on the family registry:

- Ground chargers: Rope `$10`, Stalfos `$31`, Darknut `$48`.
- Flyers: Keese `$32`, Fire Keese `$39`, Crow `$41`.
- Shooter: Wizzrobe `$40` (green/red/blue subids).
- Traps: Blade Trap `$0e`, Giant Blade Trap `$2a`, Beamos `$16`, Spark `$13`,
  Thwomp `$2f`, Thwimp `$2e`, Podoboo `$29`, Podoboo Tower `$2d`.
- Directional shield family: Spiked Beetle `$14`, Iron Mask `$1c`,
  Hardhat Beetle `$5f`.
- Hostile parts: Stalfos bone `$1c`, Wizzrobe projectile `$1f`, Fire `$20`,
  Beamos beam `$29`, Goponga projectile `$31`; beam uses eight-angle
  animation, the rest use the native wall contract.

The structural audit (`AUDIT.md` section 11) corrected the Oracle cell-centre
anchor, the 15x11 dungeon room build, single-room random placement and the
subid-0 animation fallback. Build is 0 errors and `blocka` is deterministic;
the single directed live check is pending after the anchor correction.

Bosses/minibosses are not part of this first wave. They remain the next C.2
sub-block, after the family/trap gate.

### Block C Hito C.2 second wave (2026-11-30)

- Remaining non-boss families now use generic brains: chaser (Gibdo, Sand Crab,
  Ambi Guard, King Moblin minion), flyer chaser (Ghini, Bubble, Whisp, Giant
  Ghini child, Shadow Hag bug), stationary shooter (Piranha, Goponga Flower,
  Deku Scrub), shooter (Arrow Darknut, Shrouded Stalfos), water (River Zora,
  Cheep Cheep, Bari), burrower (Spiny Beetle), Armos, Wallmaster, Like Like,
  Lynel, Candle and static damage (Buzz Blob).
- Common boss host: `OracleBossBrain` + `ObjOracleBossBar` (health bar,
  two-phase transition, common death hook). Individual Ages boss scripts are
  still generic; this is explicitly not a complete boss port.
- Dungeon `$0e` is unblocked generically through the `room05ec -> room05d0`
  `m_RoomLayoutData` alias. All 16 dungeon builds now run; the room-effect
  audit count is 999.
- Directed verification: `g4_r70` and `g4_r45` render the full 15x11 room;
  Blade Traps and Ropes spawn on walkable floor, not walls or the black border.
- Boss rewards are data-driven (`boss_rewards.tsv`): heart container, the
  eight essence bits, `MaxHearths`/healing and persisted
  `EssencesObtained`/`BossesDefeated`.
- Remaining C.2 debt: the literal per-boss state machines and the OAM/tile
  palette-6 variant selector from `AUDIT.md` 10.3/11.9. **Block C is not
  marked closed yet.**

## 1. Engine and platform

| System | Status | Notes |
|---|---|---|
| DX-HD engine fork (render, camera, entities, overlays, save, UI) | Done | v2.0.6 base imported unchanged where possible. |
| .NET 8 build | Done | `net8.0-windows`, 0 errors, ~50 warnings (upstream + test harness). |
| Runtime startup | Done | `--oracle` boots directly into the generated overworld; opt-in `ORACLE_PERF_TRACE=1` timestamps startup/map loads (`docs/PERFORMANCE.md`). |
| Map metadata (`#oracle-map v1`) | Done | Group/era/kind/room size/grid/room/floor/dungeon/camera; parsed into `Map.OracleInfo`. |
| Camera policy | Done | DX-HD smooth follow everywhere, including houses; `Map.CameraTarget` only for explicit gameplay/puzzle locks. |
| DX-HD native alignment | P0.1/P0.2 done; C.1 actor alignment done | `oracleSprite` uses the native body/draw/shadow/collision stack with a feet anchor. `ObjOracleEnemy` now uses the same feet anchor and native body masks. Torches use `ObjOracleTorch`/`ILamp` + `ObjRoomDarkener`; `$08` stays off, `$09` starts on. `AUDIT.md` sections 9-10 / `ARCHITECTURE.md` section 8. |
| Multiplatform (Linux/macOS/OpenGL/Vulkan/DX12) | Blocked | Upstream v2.0.6 is WindowsDX-only; sources not in the repository. See `PLATFORM.md`. |
| Legacy LA cleanup | Not started | Policy in `CLEANUP.md`; LA data still backs the fallback boot/menu. |

## 2. Oracle of Ages - assets

| Asset area | Status | Coverage / evidence |
|---|---|---|
| Tileset tables (bit 7 mask) | Done | `tilesets.s`, layout-label aliases from `tilesetHeaders.s`. |
| 2bpp PNG decode (dependency-free) | Done | `Tools/OracleAssetBuilder/Png.cs`. |
| Metatiles + CGB attributes | Done | 4 indices + 4 attributes; tile slot `(tile+0x80)&0xff`. |
| VRAM bank 0 + bank 1 | Partial | Both pools load; Ages room layouts tested use bank 1. |
| Tileset palettes 2-7 | Done | `paletteHeaders.s` + `paletteData.s`. |
| BG palette 0 | Done | `paletteData48e0` common palette. |
| Past cliff rewrite (6 -> 0) | Done | `setPastCliffPalettesToRed`: metatiles `$40..$7f`, collision mode 0, room byte `$38` excluded (group prefix masked). |
| Overrides (`checkTilesetOverride`) | Done | Room `$38` and past-cliff exceptions parsed from `loadTilesetData.s`; companion layout 1/3, Maku saved +2, Jabu +1 (CLI flags). |
| Animated tiles | Done | Frames in the existing atlas; timeline in `.map`; no `.ani`. |
| Tile collisions | Partial | Quadrant bits + water/hole/lava solid; special collisions (`>=0x10`, bridges/rails) not yet exact. |
| Terrain (`FieldStates`) | Partial | Water, deep water, lava, grass; swimming/falling not implemented. |
| Room-specific graphics (`roomGfxChanges`) | Not started | Shops, gasha spots and sign/tile rewrites are still pending. Maku `$38` uses the source `PALH_8f` wood palette (below); no ad-hoc room branch. |
| Present Maku wood palette | Done | `makuTree.s` loads `PALH_8f`; present Maku tilesets apply it after their `$30` header. Only BG palette 7 changes, turning the lower wall/portal spot from pink/white to the source gold/brown. |
| `singleTileChanges` | Done | `singleTileChanges.s` parsed into a raw table and baked per overworld group with atlas/collision/terrain indices. `OracleTileChangeCatalog` applies the source-ordered write on map load/room entry; rooms, masks and tiles come from data. |
| Objects / interactions (first pass) | Partial | Source-derived collision/palette/flag/portal/entry-direction behaviour for every placed interaction; extra object-gfx sheets are resolved from the OAM tile range. `INTERAC_MAKU_TREE $87` composes `$04`+`$05`, so its eyes, expressions and smile render and blink. First scripts run (`ralphSubid0dScript`, `villagerSubid0dScript`); facing and general NPC dialogue loops still pending. |
| Object flags / spawn identity | Partial | `oracleSprite` carries `interactionId/subid`, source-derived requires/forbids flags, entry-direction gate, `obj_Condition`, before/after room flags and native collision (solid tile or explicit radii). `$6b:$15` post-game statue requires `GLOBALFLAG_FINISHEDGAME` and `PALH_c7`. Entry-gated actors now use prospective-edge presentation (ADR-037), not a boundary pop. |
| NPC collision | Done (source-derived) | `objectMarkSolidPosition`/`wRoomCollisions` -> 16x16 tile box; `objectSetCollideRadius/Radii` -> explicit box; otherwise no collision. The body is centred on the interaction anchor. One-shot cutscene actors are hidden unless their source entry condition holds; per-NPC script radii/events remain pending. |
| Sprite palettes 6/7 | Partial | `PALH_c7` sprite palette 6 is applied for `$6b:$15` from the source `PALH` load; general per-room sprite palette application is still pending. |
| Warps / interiors / doors (first pass) | Partial | 22 present (group 2) + 16 past (group 3) interiors from overworld warps; tile, pointer-position and screen-edge warps trigger DX-HD transitions. Dungeon maps now have a data slot for source/destination transition modes (walk, instant, fall); stairs/large-room routing remains pending. |
| Time portals (Ages) | Done (first pass) | `$e1` objects whose source calls `interactionBeginTimewarp` become `oracleTimePortal`; group toggles at the same world position through `MapTransitionSystem`, and the arrival portal is spawned after load. |
| Room palette | Done | Rooms use their tileset `PALH` (e.g. `$30` for `$38`). Present Maku additionally applies `PALH_8f` after it because the native interaction installs that wood palette and it remains the stable room palette; past keeps its own header. |
| Session state (`OracleSessionState`) | Done (first pass) | 0x80 global flags, flags per `(group, room)`, room state, entry direction and capture/restore hooks; `OracleFlagState` is a dev facade only. |
| Room lifecycle (`OracleRoomRuntime`) | Done (first pass) | `MapTransitionSystem.MapLoading` (before objects) and `MapLoaded` (after Link); continuous stitched-map room tracking; `OracleRoomEntryEffects` parses `roomSpecificCode.s`. |
| Room presentation (no pop-in) | Done (first pass) | Entry-gated actors are presented for the edge Link would cross, including neighbours; scripts start only on the real crossing; completed one-shot guards suppress the actor immediately. ADR-037. |
| Story-state visibility | Done (first pass) | One `OracleVisibilityEvaluator` reads global flags, room-state bits and source-cited rules keyed by `(id,subid,var03)`. Pre-intro `$6b:$01` audience and post-intro `$5d:$02` animals are sequential states, not cross-room exclusions. `--intro-done` selects the later state. |
| Enemy atlas / brains | C.1 surface fauna | `enemyData`, `enemyAnimations`, `enemyOamData` and `partData` compose into `oracle_ages_enemies.*`. `ObjOracleEnemy` is the generic host; `IOracleActorBrain` + registry provide Octorok, both Moblins, Leever, Tektite, Zol and Peahat. Combat, death, drops and hostile parts are catalog-driven. Remaining species use `OracleWanderBrain` until C.2. |
| Script engine (`CutsceneCommandCatalog`/Runner) | Partial | Typed command stream + manifest and source-cited `(interaction, subid)` bindings; native counter1/counter2 order, callstack, jump/gravity and Ralph helpers. Verified `$37:$0d` (flag `$40`, delete) and `$3a:$0d` (flag `$41`, jump, move, delete). Text is deliberately skipped; `setanimation` records the index but the atlas still carries only the default animation; audio pending. |
| Game profile (`OracleGameProfile`) | Partial | Ages/Seasons flags (`.ifdef`-aware), portal policy, overworld groups, map naming and `--game`; Seasons content generation is still pending. |
| Enemy/part/item placements | Done for C.1 scope | Native object streams emit typed placements (2,236 unique rows), including condition/room-flag gates and random-enemy marking. All rows with stats emit `oracleEnemy`; C.1 species run brains, remaining species use the fallback brain. Parts/items use `oraclePart`/`oracleItem`. |
| Interaction behaviour table | Done | Typed, sorted TSV + manifest (`Data/Map Objects/oracle_<game>_interaction_behaviors.*`), emitted from `InteractionBehaviors`. |
| Script command tables | Done (first family) | `Data/Maps/Scripts/oracle_<game>_scripts.*` and `oracle_<game>_script_bindings.*`; deterministic, sorted, with source hashes and completed-flag guards. Generated TSV/JSON are gitignored; manifests are committed. |
| Dungeon floor layouts | Partial | `dungeonData.s` + `dungeonLayouts.s` parsed into typed tables; `dungeons --dungeon N` builds all rooms of a dungeon (dungeon `$05` has 45 rooms/2 floors). Same-floor edge connections use room properties; stairs/fall routing and large rooms remain pending. |
| Text / dialogue | Not started | LA `.lng` files still used. The script host deliberately skips Oracle `showtext` (it logs the id) so cutscene flow can be verified before text import. |
| Audio (Oracle GBS) | Not started | DX-HD GBS player ready; Oracle `.gbs` not built. |
| Save / progression | Not started | LA save layout still active; 4 slots. |

### Ages overworld coverage

| Group | Meaning | Rooms | Map size | Atlas | Animation placements |
|---|---|---|---|---|---|
| 0 | Present overworld | 196 / 196 | 140x112 tiles | 1.569 metatiles | 3.251 |
| 1 | Past overworld | 196 / 196 | 140x112 tiles | 1.646 metatiles | 4.129 |
| 2 | Present interiors / underwater | 22 interiors | 10x8 each | per room | per room |
| 3 | Past interiors / underwater | 0 | - | - | - |
| 4 | Dungeons (group 4 room table) | 5 sample rooms | 10x8 / 15x11 | per room | per room |
| 5 | Dungeons (group 5) | 0 | - | - | - |

Validation artifacts (generated, gitignored): `Data/Maps/Previews/`,
`Data/Maps/*.map`, `Data/Maps/Tilesets/*.png`,
`Data/Map Objects/oracle_ages_entities.png/.atlas`, `bin/.../anim3_a.png`,
`bin/.../collision_left.png`.

### Phase 3/4 vertical slice

- Present overworld: 103 sprite objects, 13 interior-entry warps.
- Present interiors: 22 maps, 22 sprite objects, 11 exit warps.
- Entity atlas: 244 frame entries from 36 interaction ids.
- Maku Tree: 6 composed OAM frames (`$87:00`), blink timeline
  `3000,66,66,66,66,66` ms, palette header `$8f`. The importer composes the
  object-gfx chain `$04`+`$05` (`spr_makuadultsprites_1/2`), matching
  `interactionLoadExtraGraphics` and ooa-godot `Import-MakuTreeData.ps1`.
- Verified: enter room `0:66` -> interior `2:e7` through the door; exit `2:e7`
  through the bottom edge -> room `0:66`; eyes animate.

### P1.1 first enemy host

- `docs/ENEMY_MAPPING.md` classifies the Oracle `ENEMY_*` catalog against the
  103 DX-HD enemy classes and records the first hosted species.
- `ObjOracleOctorok` (`$09:$00..02`) imports stats from `enemyData.s`/
  `extraEnemyData.s`, four cardinal OAM poses from `enemyAnimations.s` and
  `PART_OCTOROK_PROJECTILE` (`$18`) from `partData.s`/`partAnimations.s`.
- Movement follows `octorok.s`: random cardinal walk for one of
  `{25,33,41,49}` frames, 1-in-4 chance to head toward Link, native stand
  counters, native `random & var32` shoot roll, 16-frame windup and 32-frame
  post-shot wait. Cardinal facing uses the verified art order
  right/down/left/up.
- Combat is native-component based: body collision, sword hittable, damage
  field, knockback restricted to the tile-collision path, death state, shadow
  and a bouncy PART18 projectile. The projectile is not spawned inside solid
  tiles.
- Enemies only fire when the player is in the same Oracle room
  (`OracleSession.Room`), even when the camera culling margin still updates
  them.

### Known Ages artifacts

- The Maku Tree canopy and lower band are **not** black in `0:$38`. The static
  tileset $22 (header `$70`: common + bottom) plus its tileset palette `$30`
  reproduce the original screenshot (`Oracle_Of_Ages_-_Maku_Tree.png`): teal
  pond, blue bubble foliage, brown trunk, face and pink flowers. The earlier
  black reading came from a missing object-gfx continuation sheet (`$05`, now
  composed from the OAM tile range) and from the incorrect static `$8f` palette
  override (now removed; `$8f` belongs to the disappearance cutscene).
- The four treetop cutscene rooms (`$e0`,`$e1`,`$e2`,`$f1`, tileset `$25`,
  header `$71`: common + top) render with their red-and-green canopy outline;
  background palette 0 is the shared `paletteData48e0` from `PALH_0f`.
- The past Maku room `1:$38` keeps its Maku-tree palette: `setPastCliffPalettesToRed`
  only rewrites metatiles `$40..$7f` and skips room byte `$38`. The teal pond and
  blue bubbles match the in-game reference; treating `ROOM_AGES_138` as `$138`
  or rewriting up to `$ff` turned them red.
- One-shot room-entry cutscene actors (e.g. Ralph `$37:$0d`) are evaluated by
  `OracleRoomRuntime`; they stay hidden unless their source entry condition
  holds. Their scripts/removal flags (e.g. the past villager `$3a:$0d` after flag
  `$41`) still need the command runner.
- Special tiles whose graphics are loaded by room code may show placeholder
  colours until `roomGfxChanges` is imported.
- Bridges/rails and other special collisions are treated as free or full-solid
  conservatively.
- NPCs use their default animation; facing/script animations and item frames
  are still pending. Enemy `$09:00..02` is the first species with composed
  cardinal frames, movement and PART18; the rest of the catalog keeps the
  presentation-only fallback until promoted via `ENEMY_MAPPING.md`.

## 3. Oracle of Seasons

| Area | Status | Notes |
|---|---|---|
| Basic tables | Partial | Tileset/sample inspect works (`--game seasons --tileset 00`). |
| Seasonal tilesets (`m_SeasonalTileset`) | Not started | Needs the four seasonal entries and `wRoomStateModifier`. |
| Seasonal room layouts | Not started | Four layouts per room. |
| Subrosia (group 1, 11x8) | Not started | Different grid and tilesets. |
| Overworld / runtime | Not started | 0 rooms generated. |

## 4. Completion estimate

Estimates are phase-weighted, not line counts:

| Track | Estimate | Basis |
|---|---|---|
| Ages asset layer | ~90 % | Maps, tilesets, palettes, collisions/terrain, all animation sets, text, scripts, placements and system tables imported; remaining room gfx/audio. |
| Ages runtime | ~15-20 % | Walking, camera, tile collisions, terrain, room lifecycle, script/entity skeletons; missing generic entity/combat, UI, save, audio, text rendering. |
| Ages content (enemies, bosses, items, scripts, progression) | ~3-5 % | Data imported but 1 of 64 species hosted, 2 NPC bindings, 0 bosses/items/rings; 995 room effects still no-op. |
| Seasons | ~5 % | Basic tables only. |
| Overall project | ~20-25 % | Block A data is green; behaviour/content is the long pole. |

## 5. Next milestone

Block A is complete and deterministic (see `VERIFICATION.md` section 2.1). The
next authorized milestone is **Block B (generic entity adapter + complete
spawn)**: consume the catalogs, replace the per-species factory, and make every
native object stream placement appear with body/draw/shadow/animation/collision.
The six decisions remain closed:

1. source commits are pinned in `oracle_ages_source_pins.json`;
2. the `ooa-godot` contracts are the upstream data pack;
3. `$550` remains the authoritative save design;
4. this phase is WindowsDX-only;
5. Oracle IDs are namespaced;
6. Ages first, Seasons after the Ages gate.

Per-content inventory: `COVERAGE.md`, `ENEMY_MAPPING.md` and
`oracle_ages_blocka_coverage.json`.


