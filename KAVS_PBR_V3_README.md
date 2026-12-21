# KAVS PBR — Master-derived materials

These four Material Maker 1.8 graphs are direct copies of `KAVS_PBR_Master.ptex`.

## Graph

Exactly 5 nodes and 5 connections per material:

- `Image → Material / Albedo`
- `Image → Normal Map → Material / Normal`
- `FBM → Tones → Material / Roughness`

No Colorize, Blend, extra noise layers, or additional graph nodes are used. The Albedo texture is passed directly to the material. The existing FBM/Tones branch creates variation between lower-roughness damp areas and higher-roughness dry areas.

## Per-material tuning

| Material | FBM | Scale | Wet roughness | Dry roughness | Normal strength |
|---|---:|---:|---:|---:|---:|
| Sand | Value | 6.2 | 0.48 | 0.93 | 0.30 |
| Soil | Simplex | 5.4 | 0.34 | 0.94 | 0.34 |
| Grass | Perlin | 4.8 | 0.54 | 0.95 | 0.17 |
| Limestone | Simplex | 6.8 | 0.62 | 0.95 | 0.27 |

## Source Albedo

- Sand: `Assets/Game/Art/Terrain/Island/Sand/CoastalSand_Albedo_Seed22009.png`
- Soil: `Assets/Game/Art/Terrain/Library/Soil/Soil_Albedo_Seed1007.png`
- Grass: `Assets/Game/Art/Terrain/Library/Grass/GrassBright_Albedo_Seed25011.png`
- Limestone: `Assets/Game/Art/Terrain/Library/Rocks/Limestone_Albedo_Seed23016.png`

The FBM/Tones values create material-space roughness variation only. They are not yet multiplied by the runtime terrain-height moisture mask. The separate height-aware moisture calculation in `WorldNoise` influences existing terrain layer and vegetation selection; connecting that field to per-pixel URP smoothness requires a terrain shader path and is not faked by these source graphs.

Open each `.ptex` from the repository root in Material Maker 1.8 and preview the material on the same cylinder/sphere under the same lighting. Visual tuning still needs editor validation.