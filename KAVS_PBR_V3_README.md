# KAVS PBR V3.1 — Material Maker 1.8

Four editable .ptex graphs based on the approved KAVS painted Albedo textures and the material-output structure from KAVS_PBR_Master.ptex.

## Material profiles

| Material | Visual response | Procedural profile |
|---|---|---|
| Sand | Warm coastal sand | Broad simplex drift, compressed Perlin ripples, fine value grain; moderate normal |
| Soil | Loose dark earth | Rounded simplex masses, cellular aggregate breakup, smaller granular detail; strongest relief |
| Grass | Painted grass carpet | Broad Perlin colour fields, soft simplex variation, restrained fine flecks; almost-flat relief |
| Limestone | Pale layered stone | Wide mineral dabs, cellular pore variation, fine chalk grain; medium relief |

## Graph architecture

Each graph keeps its source Albedo as the colour foundation. The Albedo passes through a Soft Light blend with a material-specific Colorize ramp driven by a separate FBM field. This adds restrained colour structure without replacing the painted source texture.

The surface is generated independently from three weighted FBM layers (macro / mid / fine). The weighted field feeds both Normal Map and Depth. Each material has its own noise algorithms, scale distribution, layer weights, normal strength, and height range. Roughness uses a separate field and a correctly ordered low-variation range.

All materials are opaque, non-metallic, non-emissive and matte. Grass is intentionally nearly flat; soil carries the strongest clump relief; sand gets compressed ripples and grain; limestone gets broad mineral breakup and porous detail. No hard Voronoi-cell borders, cracks, grass blades or high-gloss wet look are introduced.

## Source textures

- Sand: Assets/Game/Art/Terrain/Island/Sand/CoastalSand_Albedo_Seed22009.png
- Soil: Assets/Game/Art/Terrain/Library/Soil/Soil_Albedo_Seed1007.png
- Grass: Assets/Game/Art/Terrain/Library/Grass/GrassBright_Albedo_Seed25011.png
- Limestone: Assets/Game/Art/Terrain/Library/Rocks/Limestone_Albedo_Seed23016.png

## Open and export

Open each graph from the repository root in Material Maker 1.8. Source images use %PROJECT_PATH% paths. Export with Unity/3D at 1024 px. For KAVS Unity 6 URP, use the generated maps to configure URP/Lit Terrain Layers; do not use the generated built-in Unity Standard material as the production URP material.

## Validation

The graph structures, node types, Material Maker 1.8 parameter names, port indices, source image paths, gradient data, and internal connections have been statically checked. The updated graphs have not yet been rendered in the Material Maker editor or verified in Unity 6 URP. Visual judgement and final parameter tuning still require an editor preview.
