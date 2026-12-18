# KAVS Island Terrain Builder

## Status

The first non-destructive Unity Terrain builder is available in the editor branch.

Editor entry point: **Tools → KAVS → Island Terrain Builder**

Source: `Assets/Game/World/IslandTerrain/Editor/KavsIslandTerrainBuilder.cs`

This is an isolated terrain preview tool. It does **not** replace the live MainMenu or GameWorld scenes, does not remove InfiniteLowPolyTerrain, and does not change player, camera, menu, or save-game wiring.

## Current output

The builder creates a unique folder under:

`Assets/Game/World/IslandTerrain/Generated/Island_<seed>/`

The folder contains:
- `KAVS_Island_TerrainData.asset` — baked Unity TerrainData with the heightmap and four terrain layers.
- `KAVS_Island_Preview.unity` — a separate preview scene containing the Terrain, TerrainCollider, ocean surface, directional sun and a fixed Game-view preview camera.
- Four generated TerrainLayer assets and their 128×128 tile textures.
- `KAVS_Island_Sea.mat` — a material instance derived from the existing `LowPoly_Sea.mat` and configured for the active URP asset.
- `KAVS_Ocean_Surface_Mesh.asset` — a single quad used by the ocean renderer.

The old scenes and the old generator remain unchanged. The tool opens and saves the separate preview scene so the user can inspect it without contaminating the live game scenes.

## Default preview settings

| Setting | Default |
|---|---:|
| Terrain size | 512 × 512 m |
| Heightmap | 513 × 513 samples |
| Height sample spacing | 1 m |
| Alphamap | 512 × 512 |
| Island radius | 178 m |
| Island aspect | 0.88 |
| Shoreline transition | 22 m |
| Seabed depth | 22 m |
| Vertical terrain range | 100 m |
| Coastal land height | 7 m |
| Broad relief amplitude | 5.5 m |
| Small relief amplitude | 1.35 m |
| Main hill height | 34 m |
| Main hill radius | 64 m |

Available Terrain sizes: 384, 512, 640 and 768 metres. Available heightmap resolutions: 257, 513 and 1025. The displayed point spacing is derived from Terrain size divided by (heightmap resolution − 1). These are authoring options for the preview, not player-facing world-size settings.

## Generation approach

- The island is a finite radial/elliptical landmass with an irregular noise-driven shoreline.
- Broad rolling height variation comes from the existing KAVS LowPolyNoise.Fbm implementation.
- A single controlled hill establishes a clear island landmark. This is intentionally not a mountain generator.
- The heightmap is baked in the Editor through one TerrainData.SetHeights call.
- Surface weights are generated from world height and estimated slope for grass, sand, dirt and rock.
- Terrain rendering uses the active render pipeline's default Terrain material when available.
- Unity creates the TerrainCollider with the Terrain GameObject.
- The ocean is a separate single-quad mesh; it does not have a collider. Its footprint is deliberately larger than the island preview and the preview camera clips before the far water edge, so the water reads as an open ocean without generating additional terrain.
- The ocean material is cloned from the existing KAVS water material. Its depth/opaque-texture options are selected based on the active URP asset, without modifying global pipeline settings.
- Generated textures are simple seamless procedural tile textures for the first visual preview. They are not intended to be final authored terrain art.

## Current limitations

This is a preparation tool, not the completed game-world migration.

- It does not yet spawn or batch KAVS trees, bushes, rocks or interactive objects.
- It does not yet connect the generated island to KavsMenuWorldPreview or KavsGameWorldBootstrap.
- The preview camera is a fixed scenic camera only; there is no player, player control or gameplay bootstrap in the preview scene.
- It does not yet configure final terrain materials/textures, post-processing, atmosphere, beach detail, foliage or props.
- It does not replace the old infinite generator or modify the live scenes.
- The ocean shader still depends on URP depth/opaque texture support for the corresponding effects; the builder disables unavailable features on the cloned preview material.

## Verification status

Static source inspection confirms the builder:
- references the existing KAVS noise implementation;
- writes a normalized heightmap array in [y, x] order;
- creates a Terrain and TerrainCollider;
- creates a separate additive preview scene and saves it;
- reuses the existing ocean shader through a per-preview material clone;
- does not mutate or delete the current infinite generator or its scenes.

The Unity Editor has not yet been run against this change in the authoring environment. C# compilation, Terrain asset creation, scene rendering and actual performance are therefore **not yet verified**. These must be checked in the local Unity Editor before integrating the new Terrain into the game.