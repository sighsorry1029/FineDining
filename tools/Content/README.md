# FineDining content

The plugin builds from [assets/fd_content](../../assets/fd_content). The DLL embeds this bundle as
`FineDining.Content`. Ordinary Debug builds and installs only need the plugin project and its
usual references. Ship the merged DLL.

## Regenerate the art

Run from the repository root with PowerShell. Check the input paths in [Build.ps1](Build.ps1)
before the first run. It uses Blender 5.3, Unity 6000.0.85f2 and the local Valheim 1.0.32
build 27032906 reference. The template needs the original game assemblies, dependencies,
layers and tags. The script checks the assembly hashes against the installed game.

```powershell
pwsh -File tools/Content/Build.ps1
dotnet build FineDining.sln -c Debug -p:DeployToGame=true
pwsh -File Tests/IntegrationSmoke.ps1
```

- [Icebox.py](Icebox.py), [Provisions.py](Provisions.py) and [Artwork.py](Artwork.py)
  define the geometry, UVs and 512×512 atlases. [Model.py](Model.py) renders transparent
  128×128 icons from the models. The Icebox uses a convex envelope derived from the original
  chest's collision data in `Assets/Mesh/ironchest.asset` to fit existing placements.
- The working project defaults to `%LOCALAPPDATA%\FineDining\Unity6000.0.85f2`.
  `-ModelOnly` regenerates the FBX, texture, icon, preview and packed Blender scene for
  each model in its `Art` directory, plus the Icebox flow map. Keep manual edits outside this
  generated directory. `-ReuseModel` needs those FBX, PNG and RGBA files to rebuild the bundle.
- [BuildContent.cs](BuildContent.cs) bakes the fixed components and reopens the bundle
  to validate all six prefabs and three sprites before the script copies it into the repo.
  Editor references and game assemblies stay in the working project.
- The Icebox mist uses a generated 128×128 noise texture and [ColdMist.shader](ColdMist.shader).
  The frost cloud in `Assets/GameObject/fx_frostcloud.prefab` informed the colour palette.
  Rebuild the particles and shader with `-ReuseModel` when the existing art is available.

## Icebox surface

[Icebox.py](Icebox.py) bakes frost into the metal and stores the limits of each exterior
panel in the second and third UV sets. The shared linear 512×512 map `Art/Icebox-Flow.rgba`
stores light intensity, distance along the path, distance from the trunk and the growth
phase of each fork. Regenerate the model when changing the panel layout or these channels.

[ColdStore.shader](ColdStore.shader) bends the paths within each panel while keeping the
underlying metal still. Forks grow from their junctions and retract from the tips. The
hinge anchors the clock across both lid positions. From 6 to 20 metres the paths settle
back into the icon pattern before the moving light fades to a steady glow. Food items
use the same shader without the Icebox variant.

## Runtime contracts

| Prefab | Client address | Behavior |
| --- | --- | --- |
| `FineDining_Icebox` | `finedining_icebox` | Persistent solid, public ward-checked container, original wear and placement policy |
| `FineDining_RottenProduce` | `finedining_rottenproduce` | Weight 0.3, stack 50, 5-second effect |
| `FineDining_RottenFood` | `finedining_rottenfood` | Weight 0.5, stack 20, 10-second effect, stand attachment |

Append `_server` for the headless version or `_icon` for a sprite. The server keeps the same
network identity, hit volume and lid references, including the snow renderer that
`WearNTear` checks. The collision envelope stays readable for runtime NavMesh updates.
The display meshes, mist and pickup glints are client assets.

[IceboxMist](../../IceboxMist.cs) follows the open lid that `Container` toggles for owners
and observers. Its emitters sit on the stationary body. Opening releases one puff and
starts the low mist and three rim flows. Closing stops emission and lets existing particles
fade for up to 1.65 seconds. All five systems together allow at most 40 live particles.

[GeneratedPrefabRegistry](../../GeneratedPrefabRegistry.cs) assembles drop components under
an inactive parent. It resolves the Puke status template, workbench, recipe ingredients,
chest effects and inventory background from the running game. Only construction depends
on the workbench and recipe. Keep the names and hashes stable for saved worlds.

## World checks

Run each command separately with the project's Valheim Test Manager runtime and default config.

```powershell
pwsh -File GameTest/Run.ps1 -Mode Client -Prefab FineDining_Icebox -Capture
pwsh -File GameTest/Run.ps1 -Mode Pair -Prefab FineDining_Icebox -Capture
```

The [probe](../../GameTest/tools/FineDiningProbe.cs.txt) supplies a known recipe to a scratch
hammer table, spawns the box directly and checks the original collider bounds. It exercises
the mod's expiry routine, stored item counts, snow cover, lid, world drops, pickup and
consumption. It checks the opening puff, sustained flow, rapid reopening and final fade.
Pair decodes the replicated inventory on the dedicated server. A separate, transient
server-owned box sends the in-use flag to exercise the observing client's lid and mist.
`collection.png` stages two loose drops on the lid for scale.

To record a fifteen-second close-up, run the following in a fresh PowerShell session.
The camera stays still for seven seconds before pulling back. The client opens the box
at ten seconds and closes it at thirteen. It sends 450 frames to Valheim Test Manager's FFmpeg.
Each run stores its silent `Icebox-Frost.mp4` and stills in `GameTest/captures/<run-id>/`.

```powershell
$env:FINEDINING_ICEBOX_VIDEO = '1'
pwsh -File GameTest/Run.ps1 -Mode Client -Prefab FineDining_Icebox -Capture
```

Check natural unlocks, manual placement, interaction with wards, persistence across a full
server restart, and any third-party building layouts separately.
