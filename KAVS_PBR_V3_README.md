# KAVS PBR — Material Maker 1.8

Four compact PBR graphs based on the approved painted Albedo textures. The graph layout is intentionally kept small: the original image feeds Albedo directly, with no Colorize, Blend, colour tint, or extra processing nodes.

## Material-specific noise tuning

- **Sand:** Perlin macro undulation with fine Value noise grain.
- **Soil:** rounded Simplex macro forms with a restrained Cellular 2 breakup for soft clods.
- **Grass:** broad Perlin variation with very restrained Simplex micro detail and low relief.
- **Limestone:** broad Simplex mineral variation with Perlin micro texture.

Each graph keeps the same 11-node / 11-connection structure. Only the settings of the existing FBM nodes differ between materials. Existing Normal, Height, Roughness ranges and material output settings are preserved.

## Source Albedo

- Sand — `Assets/Game/Art/Terrain/Island/Sand/CoastalSand_Albedo_Seed22009.png`
- Soil — `Assets/Game/Art/Terrain/Library/Soil/Soil_Albedo_Seed1007.png`
- Grass — `Assets/Game/Art/Terrain/Library/Grass/GrassBright_Albedo_Seed25011.png`
- Limestone — `Assets/Game/Art/Terrain/Library/Rocks/Limestone_Albedo_Seed23016.png`

## Moisture and terrain height

Terrain height is generated at runtime and stored in each Unity Terrain heightmap; it is not a standalone image asset in this repository. The terrain alphamap job already samples that heightmap. `WorldNoise.Moisture` now combines its existing broad regional noise with a lowland bias derived from that sampled height, so valleys remain wetter and upper terrain dries out. This affects the existing terrain/vegetation material selection; it does not yet create a per-pixel wet roughness effect in the URP shader.

## Export and validation

Open each graph from the repository root in Material Maker 1.8 and export with **Unity/3D** at 1024 px. For KAVS Unity 6 URP, configure the exported textures in the URP/Lit Terrain Layers.

Graph JSON, node parameters, source paths, graph connections, and the two height-aware moisture call sites were statically checked. Material Maker rendering and Unity 6 URP visual validation still need to be run in the editor.
