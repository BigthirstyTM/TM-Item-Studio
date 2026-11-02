# Native ItemType laboratory — 2 November 2026

This continues [the experimental-item investigation](experimental-items-2026-11-02.md).
The requested native tests were executed. They do **not** establish that all
ItemTypes have functioning gameplay in Trackmania 2020.
Machine-readable results: [evidence](evidence/itemtype-native-lab-2026-11-02.json).

## Files and video

Local output folder: `artifacts/itemtype-lab/`.

- `ItemType-native-showcase.mp4`: 42 seconds of actual Trackmania captures,
  twelve categories, labelled explicitly as model-visibility tests.
- `TMIS-ItemType-research.zip`: twelve procedural items and a native Block
  graph copy, installation folders and limitations. No known crash fixtures.
- `Checkpoint-native-comparison.mp4`: ten-second side-by-side native runs,
  with checkpoint counts from player telemetry.
- Original clips, PNGs, `*-native.json` and `native-calls.jsonl` retain the
  individual observations. Audio captures are `Audio*-output.wav`.
- `quarantine/` contains the rejected structural probes and maps, outside the
  game's item/block/map inventory. Do not promote these to templates.

## Every ItemType

| Type | Actual experiment | Established result |
| --- | --- | --- |
| Undefined | Stacked procedural boxes | Visible in native test |
| Ornament | Stacked procedural boxes | Visible in native test |
| PickUp | Token-shaped model; separate common-item trigger trial | Visible; collection/reward/respawn not established |
| Character | Humanoid model; original CharacterPilot graph | Procedural model visible; native graph not retained as an anchor |
| Vehicle | Vehicle-shaped model; original CarSport graph | Procedural model visible; native graph not retained as an anchor |
| Spot | Marker model | Visible; animation-spot behavior unproven |
| Cannon | Cannon-shaped model | Visible; no demonstrated shooting |
| Group | Pillars; separate embedded ItemGroupElements graph | Pillars visible; real group graph crashed on map load |
| Decal | Flat cross; separate ShootMania Laser decal graph | Cross visible; actual decal graph FID-loaded but crashed on map load |
| Turret | Turret-shaped model | Visible; no demonstrated aiming/shooting |
| Wagon | Wagon-shaped model; separate CPlugTrainWagonModel v5 | Model visible; native wagon graph crashed on map load |
| EntitySpawner | Gate-shaped model | Visible; no demonstrated spawning |
| Block | Fabricated archetype; then preserved BabyFinRing graph | Fabricated probe crashed; native copy round-tripped and FID-loaded, custom block placement unresolved |

The twelve procedural variants use a known prefab/dynamic-body graph with its
motion ranges set to zero. They do not supply native specialized controllers.
The collision baseline was retained from the source cart; these are not
collision-accuracy tests of the new meshes. Native Vehicle/Character trial maps
reported zero anchored items, not successful placement.

The valid Block copy preserves `CGameBlockItem`, `GateFinish`, collection
`Stadium2020`, and two customized crystal variants. The ordinary MCP block
resolver did not find this custom block. A successful FID load is not proof of
custom-block inventory placement or finish behavior.

Each crash was followed by process/log verification, preservation of the
experiment, quarantine, and game recovery. A crash shows that this exact
construction/context failed; it does not prove the class can never work.
The unsafe generators are excluded from the default harness.

## Moving trigger and audio

The two C-series checkpoint tests were repeated and recorded with the game
foreground. The carrier's collision is parked below the map to avoid pushing
the car and confounding trigger movement. At the original trigger position,
player `cpCount` is **1**. At the position crossed by the moving ring it stays
**0** after a complete movement cycle. The map-wide `cpCount` is **not** the
player's result and must not be used as a success assertion.

Audio control, permanent-sound and spawn-sound maps were played and recorded.
Sixteen-second Windows output-loopback captures all peak at 2 PCM16 units,
with RMS about 0.479: effectively silent. This provides no proof of native item
audio. The capture route/game mixer needs a known-audible positive control;
neither a silent recording nor a loaded sound reference proves unsupported audio.
No microphone was captured and no soundtrack was added as fabricated evidence.

## Further-feature work

**Dependency inspection implemented:** Diagnostics now lists missing model
GBX references and parser/resolver errors, with live filename/error search.
Reports refresh after loading GameData and are scoped to currently loaded
documents. This does not claim to validate every texture, sound or FX reference.
Build and a browser test with CarSport's two missing dependencies passed; search,
empty-search result and reset were checked. Existing linked-instance selection
and project roundtrip tests also passed.

**GameData archaeology:** inspected root headers of 36,172 extracted GBX files.
There are 61 particle-emitter, 27 decal and 6 bullet roots. These counts exclude
embedded nodes. ShootMania projectile files and environmental/vehicle particle
assets are research leads, not evidence that their controllers run in TM2020.

**Sparkler parser lead:** the embedded custom Sparkler's first GPU emitter can
be inspected in a temporary isolated parser container after restoring the
lookback-version word. The original item is unchanged. Named GPU fields include
LifeMax 1.5, LifeVar01 0.8, SizeMax 1.2, SizeVar01 0.3, Weight -5, Viscosity 3,
Persistence 0.03 and a 4-by-2 texture atlas. Modern values live in the submodel's
chunk 090B203A GPU model, not its legacy zero-valued properties. Unknown spawn
fields are still unnamed; their rate/velocity semantics need controlled native
probes. This inspection copy must never replace the preserved original graph.

Remaining work includes a validated particle graph/texture decoder and actual
viewport emission, audible audio with a positive control, functioning pickup
actions, a standalone moving trigger, valid native contexts for the specialized
types, and Make unique/per-instance visibility. No success is claimed for these.

## Reproduce the bounded tests

```powershell
dotnet run --project Tests/ExperimentalItems -- --types <cart-source> <GameData> <output>
dotnet run --project Tests/ExperimentalItems -- --block-copy <valid.Block.Gbx> <copy.Block.Gbx>
python Tests/ExperimentalItems/native_lab.py <new-label> <generated-map-name> --seconds 10
python Tests/ExperimentalItems/package_evidence.py
```

The native runner requires the local MCP stack and a foreground Trackmania
window, refuses replacement of a non-lab editor map, preserves prior videos,
and returns failure for failed probes. Optional `--loopback` requires
PyAudioWPatch and records the default Windows output only. Packaging requires
Pillow and FFmpeg, plus the already recorded named runs. Do not interpret the
runner's `testEntered` flag alone as visibility or gameplay proof.
