# Project principles

## Target

Reproduce *Oracle of Ages* and *Oracle of Seasons* on the DX-HD engine:
**engine parity with Links-Awakening-DX-HD v2.0.6** and **content parity with
the Oracle games**. No extra engine features, menus, filters or shaders.

Use evidence in this order:

1. Executed behaviour in the clean US ROM (or a recorded trace).
2. `oracles-disasm` code/data, with `oracles-decomp` and `top` as corroboration.
3. Generated typed records that retain source identity.
4. Runtime behaviour and the checks in `VERIFICATION.md`.
5. Assumptions, memory, screenshots or visual approximation.

`ooa-godot` is the default accelerator for content logic (enemies, bosses,
scripts, inventory, UI). When it conflicts with 1-2, the disassembly wins and the
conflict is recorded in `DECISIONS.md`.

## Master pipeline rule: one converter (2026-11-30)

There is exactly one production converter:

```
external/oracles-disasm -> Tools/OracleAssetBuilder (C#) -> Oracles-HD
```

- No chained pre-converter (`oracles-disasm -> ooa-godot -> Oracles-HD`).
- The `ooa-godot` importer was used once to accelerate Block A, but it is not
  part of the architecture and `blocka` must run without its pack or PowerShell
  scripts.
- Runtime blocks consume the generated catalogs. Any importer extension or
  refactor must be implemented directly in `OracleAssetBuilder` in C#, reading
  `external/oracles-disasm`.
- `ooa-godot`, `oracles-decomp` and `top` remain reference implementations for
  behaviour/format comparison, not build steps.
- A generated pack that requires an external converter is not an acceptable
  dependency for a clean build.

## Reference reuse workflow

Before writing a low-level parser, read the existing high-level implementation in
this order:

1. **`ooa-godot`** - its `tools/import_oracles` scripts and runtime C# already
   describe warps, object streams, interaction presentation, OAM composition and
   entity behaviour. Translate or adapt that C# to DX-HD instead of re-deriving
   the format from `.s`.
2. **`top` / `oracles-decomp`** - use the C readers and the C specification to
   check a detail, a branch, Seasons data or an edge case that `ooa-godot` does
   not cover.
3. **`oracles-disasm`** - the raw data source and final arbiter. Read it directly
   only when the higher-level implementations disagree or do not cover the case,
   and record the finding.

The output still targets DX-HD mechanisms; reuse means adapting the algorithm,
not importing another engine's architecture. This rule is recorded as ADR-028.

## Fidelity rules

- Trace handlers, callers, tables and placement before coding.
- Preserve source order, RNG consumption and 60-update counter boundaries.
- Preserve byte/integer/fixed-point arithmetic where it affects behaviour.
- Keep gameplay coordinates in room/world space; camera and HUD are
  presentation.
- Import general tables; a room-specific branch is correct only when the source
  has one.
- **Never hardcode behaviour, positions, offsets, exceptions or rules for a
  specific object or room id.** If a position, movement, extra graphic, palette
  change or collision is wrong, do not add `if (id == 0x87)` (or equivalent) or
  force an isolated result. Find the generic table, flag or engine system that
  governs it in `ooa-godot`, `oracles-decomp`, `top` or `oracles-disasm`, and
  implement that system so every object and room that uses it works
  automatically. A source-proven room handler is data, not a hardcode; a constant
  compared against an id is a hardcode.
- **Sweep existing code for hardcodes before extending it.** When a new generic
  mechanism lands, replace earlier ad-hoc branches, id exceptions and forced
  values that it supersedes; do not leave two mechanisms for the same fact.
- **Always contrast a new or existing system with `ooa-godot` before calling it
  closed.** If our implementation is more generic and cleaner, keep it and use
  the review to find missed flags, conditions or edge cases. If `ooa-godot`
  covers the system more completely, structured or faithfully, adapt theirs
  instead of keeping an incomplete version. Record the comparison and the
  decision beside the implementation or in `DECISIONS.md` when the two differ.
- Reject unsupported data with a source path and hex ID. Never turn an unknown
  opcode, object or treasure into a silent no-op.
- Do not add save migrations, automatic repairs or unstuck rules; fix the cause.
- Keep hex source IDs in diagnostics and comments.

## Architecture consequences

- The importer is the only component that reads `oracles-disasm`; the runtime
  reads generated assets only.
- One authoritative owner per state (save image, room identity, RNG, inventory,
  modal/transition state). Do not mirror state.
- Shared components are used only for genuinely shared mechanics. Species
  state machines, scripts and counter semantics stay distinct when the source
  distinguishes them.
- Legacy LA code/data is removed when its Oracle replacement exists and is
  verified (`CLEANUP.md`); no commented-out legacy.

## Definition of done

For a behavioural change:

1. Record the original inputs, state, ordering, timing, arithmetic and side
   effects.
2. Extend the importer if the runtime lacks required source information.
3. Implement the smallest general behaviour that matches the evidence.
4. Add a focused check for the reported case and meaningful branches (re-entry,
   persistence, failure) when a harness exists.
5. Regenerate the affected assets; build with zero errors; run the checks.
6. Update `STATUS.md` and the affected durable document in the same commit.

A feature is complete when its data, runtime effects, timing, transitions,
persistence and re-entry agree with the source for the supported paths.

## Permanent quality gate (every milestone and commit)

These rules are non-negotiable. Run the checklist before every commit; record
exceptions in `DECISIONS.md`, not in code comments.

### 1. Investigate references before attempting a fix

If a coordinate, collision, palette, animation, flag, script or transition looks
wrong, stop. Read the existing high-level implementation first:

1. `ooa-godot` (`tools/import_oracles`, runtime C#) for the imported model and
   the behaviour.
2. `oracles-decomp` / `top` for the C specification, edge cases and validation.
3. `oracles-disasm` only as the raw source and final arbiter.

Do not apply a sequence of trial-and-error patches. Record the root cause and
the evidence before changing code. The Maku post-game statue (`$6b:$15`) and
the `roomGfxChanges` tile remap are the reference examples: the first is gated
by `GLOBALFLAG_FINISHEDGAME` and uses `PALH_c7`; the second is a runtime tree
graphic issue, not a blind tile replacement.

### 2. Strict translation boundary

All Game Boy / `oracles-disasm` / `ooa-godot` conversions happen in
`Tools/OracleAssetBuilder`:

- YX/tile coordinates, room grid offsets, spawn pixels and facing.
- OAM origins, frame durations, loop indices and sprite anchors.
- Tile slots, VRAM banks, palette slots, palette headers and PNG shade order.
- Warp source/destination indices and map identifiers.

The runtime consumes DX-HD units and mechanisms (`TileSize`, `CPosition`,
`CSprite`, `MapTransitionSystem`, `SystemBody`). Do not add pixel, tile-id, OAM
or palette arithmetic to `InGame/`. Behaviour/trigger logic is allowed; format
conversion is not.

### 3. No residue from failed experiments

- No `.bak`, `.tmp`, `.orig`, debug logs, throwaway screenshots or scripts in
  the repository.
- No unused fields, methods, parameters, fake IDs or dead branches left from an
  earlier attempt. Remove them or make them live and document why.
- No commented-out legacy blocks.
- Before committing: search the changed files for `TODO`, `HACK`, `debug`,
  `Console.WriteLine` (tool output excepted), `.bak` and temporary paths.

### 4. Continuous Link's Awakening cleanup

Remove LA-specific code/data when its Oracle replacement exists and is verified
(`CLEANUP.md`). The LA fallback boot/menu/HUD/audio/save remain only while they
are the working path; do not add new LA dependencies to Oracle systems.

### 5. Pre-commit checklist

- [ ] Game and `OracleAssetBuilder` build with 0 errors.
- [ ] Generated assets are reproducible and gitignored; manifests are committed.
- [ ] No conversion logic leaked into the runtime (review the diff).
- [ ] No failed-attempt residue (grep the diff).
- [ ] `STATUS.md` and the affected durable document are updated in the same
  commit; `AUDIT.md` debt items are updated if the change affects them.
- [ ] The commit message names the milestone, not the implementation diary.

The current debt list and the go/no-go for `roomGfxChanges`, past and dungeons
are in `AUDIT.md`.

## Permanent post-implementation audit phase

Every milestone block (C.2, D, E and any later block) must reserve an explicit
audit phase **before** it is declared closed. This is not optional and is not
replaced by a successful build or a single live check.

### 1. Audit what was just written

Read the new code line by line against the reference implementations:

1. `ooa-godot` for the imported model and runtime behaviour.
2. `oracles-decomp` / `top` for the C specification and edge cases.
3. `oracles-disasm` for the raw source and final arbitration.
4. `Links-Awakening-DX-HD` for the native component, body, draw and damage
   contracts the runtime must reuse.

Look specifically for hidden regressions: wrong anchors, collision masks,
knockback paths, draw layers, animation indices, palette/VRAM assumptions,
state transitions, timers, spawn conditions and data-table misuse. Do not wait
for a visible failure.

### 2. Audit what was written before

Re-read the previous block's actor/part hosts and shared systems. A new family
must not depend on an accidental behaviour of an older family. If the new
family exposes a flaw in the shared host, fix the host once and update every
caller.

### 3. Record root causes before closing

Every defect found, its evidence and its root cause go into `docs/AUDIT.md`
before the block is closed. The audit entry must name the source file and the
affected runtime contract, not only the symptom. If a defect is deliberately
deferred, it stays in `AUDIT.md` as a named debt item with the reason and the
next block that owns it.

### 4. Close only with evidence

A block is closed only after:

- the game and `OracleAssetBuilder` build with 0 errors;
- `blocka` is deterministic;
- one directed live check per sub-block confirms the exercised family/trap;
- `STATUS.md`, `VERIFICATION.md` and `AUDIT.md` are updated in the same commit;
- the diff contains no per-room/per-object exception, debug residue or
  conversion arithmetic in `InGame/`.
