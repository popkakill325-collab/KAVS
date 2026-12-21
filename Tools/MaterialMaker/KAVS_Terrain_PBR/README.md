# KAVS terrain PBR graphs

Material Maker graph set based on the four Community Style source graphs from the referenced main-branch commit.

## Included materials

- `Grass_Bright.ptex` — GrassBright albedo.
- `Limestone.ptex` — Limestone albedo.
- `Sand_Coastal.ptex` — CoastalSand albedo.
- `Sand_Underwater.ptex` — UnderwaterSand albedo; submerged roughness calibration.
- `Soil_Dry.ptex` — DrySoil albedo.
- `Soil_Moist_Lowland.ptex` — darker Soil albedo for moist lowland areas.

## Graph topology

All graphs retain their source height-base/detail blend, `height_levels`, `normal_from_height`, `roughness_noise`, and `roughness_levels` nodes.

The standardized additions are one `occlusion` node, one broad soft lowland threshold, one low-frequency macro-noise node and one blend for the wetness mask. The mask is reused for masked albedo darkening and roughness blending. Material SSS is disabled, and depth remains subtle.

## Image bindings

The four base materials retain the image bindings from their source Community Style graphs. The underwater sand and moist lowland soil siblings bind to their corresponding existing KAVS project textures.
