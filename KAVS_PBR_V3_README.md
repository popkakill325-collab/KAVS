# KAVS PBR V3 — Material Maker 1.8

Four editable `.ptex` source graphs for the approved KAVS painted Terrain Albedo set.

## Files

- `KAVS_PBR_Sand_V3.ptex` — `CoastalSand_Albedo_Seed22009.png`
- `KAVS_PBR_Soil_V3.ptex` — `Soil_Albedo_Seed1007.png`
- `KAVS_PBR_Grass_V3.ptex` — `GrassBright_Albedo_Seed25011.png`
- `KAVS_PBR_Limestone_V3.ptex` — `Limestone_Albedo_Seed23016.png`

## Graph design

The original Albedo image connects directly to `Material.albedo_tex`; it is not recolored, blended, converted to height, or used to derive a normal. The surface field is independent procedural noise: Perlin macro variation weighted with low-amplitude value-noise micro variation. A separate low-contrast noise field drives roughness. The material is opaque, non-metallic, non-emissive, and deliberately matte.

The height branch uses `remap` with reversed input range because Material Maker's `Unity/3D` exporter writes `1 - depth` to `_height.png`. The exported height map therefore has the requested polarity: white means higher. The mapped ranges are deliberately restrained and are intended as Terrain Layer blend-height data, not geometric displacement.

## Opening and exporting

Open each `.ptex` directly in Material Maker 1.8 from the repository root. Image paths use `%PROJECT_PATH%`, so they resolve relative to the graph file when opened from this repository. Export with **Unity/3D**, 1024 texture size. The exporter also writes a built-in Unity Standard `.mat`; for KAVS Unity 6 URP, use the exported Albedo, Normal, Height, and Metal/Smoothness textures to configure the URP/Lit Terrain Layer rather than using that generated Standard material as the production URP material.

## Verification status

The graph JSON, node types, port indices, parameter names, source texture paths, and internal connections have been statically checked against Material Maker's node definitions. Material Maker rendering/export and Unity 6 URP/Terrain visual validation still need to be run in the project editor; no claim of in-editor validation is made here.
