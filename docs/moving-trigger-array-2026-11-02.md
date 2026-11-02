# Moving waypoint: trigger-array experiments

Native experiments performed on 2 November 2026, following the user's proposal
to distribute triggers along a path and activate only the current one.

## Setup

The known C-series visual mover traverses X=320..352..320 over an eight-second
cycle. A single anchored item contains the visible ring and its triggers.
Three array triggers are placed at X=320, 336 and 352. Each trigger's mesh is
narrowed to approximately +/-1.986 m on X to avoid overlapping array regions.
The car spawns at X=336. The visible ring initially starts at X=320.

Each generated graph was saved and reparsed. SharedShape/SharedGhost additionally
assert reference identity between the trigger shape and dynamic collision shape.
The six native tests each ran for ten recorded seconds (more than a full cycle).
`raceAfter.players[0].cpCount` is the result; the top-level map `cpCount` is not.

| Experiment | Native observation | Meaning |
| --- | --- | --- |
| Array | CP=1 already during countdown, lastCpTime=-351 | The extra trigger works, but is active before the mesh arrives |
| PhasedArray | CP=1 already during countdown, lastCpTime=-311 | Dynamic instance period/phase parameters do not time-gate these triggers |
| ArrayNone | CP=0 throughout the cycle | Trigger Type=None disables registration, but does not supply a timed activation mechanism |
| SharedShape | CP=1 at 7329 ms, car is pushed | A false-positive candidate requiring a position trace |
| SharedGhost | CP=1 at 7269 ms, car still pushed | The attempted NotCollidable material encoding does not remove physical contact in this construction |
| GhostControl | CP=1 during countdown at the original location | That material change does not prevent the shape from being a trigger |

The initial shared-shape result **must not be interpreted as a moving trigger**.
A separate 12-second trace sampled both player position and checkpoint count.
The first counted checkpoint occurs at approximately X=322.969, Y=8.084,
Z=335.460, near the original X=320 gate, while the car has velocity X=-7.9907.
The car ranges from X=320.297 to 351.128 because the carrier pushes it. The
checkpoint did not register on the earlier crossing near X=336. Sharing a shape
does not establish a shared moving trigger transform.

No crash occurred in these six tests. They do not prove every possible native
construction impossible; they do falsify the tested array-phase and shared-shape
approaches. No working moving-checkpoint feature is added to the Studio.

## Available activation mechanisms

Native reflection of `NPlugTrigger_SWaypoint` returns Type, TriggerShape and
NoRespawn. The exposed archive has no enable-time, phase or active-window field.
Dynamic-object instance parameters serialize on prefab entries, but the native
PhasedArray observation shows they do not provide the needed activation here.
`CGameScriptMapLandmark.Position` and waypoint attributes are read-only in the
exposed script API. This is evidence about available interfaces, not proof that
no internal engine mechanism exists.

A separate, potentially viable approach is a **custom game mode** that performs
position/time gating and owns race progression. The installed Nadeo
`GameData/Scripts/Libs/Nadeo/TMGame/Modes/Race.Script.txt` contains
`AddPlayerWaypoint`, `Player_AddWaypointTime` and `RemovePlayerLastWaypoint`.
Its Add/Remove methods explicitly assert `!G_UseCppRaceProgression`. Therefore
calling them beside ordinary native progression is not a supported shortcut.
Such a prototype must opt into script-owned progression and test finish, respawn,
lap state, replays, late arrivals and inactive positions. It would require a mode,
not just a portable item. No working scripted checkpoint is claimed here.

## Local artifacts and reproduction

`artifacts/trigger-array-lab/` contains generated items, six raw native videos,
PNG captures, full call log, per-test JSON, `SharedGhost-trace.json`, and a
captioned `Trigger-array-results.mp4` comparison. Disposable test maps are named
`Documents/Trackmania/Maps/TMIS_ExpE_*.Map.Gbx`.

```powershell
dotnet run --project Tests/ExperimentalItems -- --trigger-array artifacts/experimental-items/TMIS_ExpC_VisualOnly.Item.Gbx Array artifacts/trigger-array-lab
```

Other modes: PhasedArray, ArrayNone, SharedShape, SharedGhost, GhostControl.
SharedGhost is an experimental name, not a claim that its collision is absent.
Use the existing `--map` generator and native runner for disposable maps.
`trigger_array_trace.py` repeats the explicitly named SharedGhost map, refuses
replacement of a non-lab map, samples for twelve seconds and returns to editor.

Summary: the proposed trigger array can be created and registers checkpoints,
but timed activation has not been achieved inside a standalone item. Rendering
one visible ring is insufficient: invisible active triggers remain a failure.
