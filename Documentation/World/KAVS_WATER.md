# KAVS Water

## Runtime architecture

KAVS uses the free ShoreLine 1.1 core under `Assets/HardArtcore/ShoreLine`.

- `InfiniteLowPolyTerrain` creates one ocean object and configures `WaterSurface` in Generated + Ocean Mode.
- ShoreLine's clipmap mesh follows the active camera; Auto resolves to Long on desktop and Short on mobile.
- Desktop uses `KAVS_Water_Desktop` (tropical High preset). Mobile uses `KAVS_Water_Mobile` (Low preset).
- The editor installer adds `ShoreLineFeature` to active URP renderer assets. It requires Render Graph mode.
- `KAVSBuoyancyBody` queries `WaterSurface.SampleSurface`, so buoyancy uses the same Gerstner wave parameters and clock as the shader.
- When a `LowPolyLand.InfiniteLowPolyTerrain` is present, buoyancy also passes terrain depth to ShoreLine's query so shallow-water wave damping matches the shader.

## Making an object float

Add a non-kinematic Rigidbody, a solid collider, and `KAVS/Water/Плавучесть Rigidbody`.

`bodyDensity` controls whether it floats or sinks:

- Wood: about 450–750 kg/m³.
- Water: 1000 kg/m³.
- Dense stone: about 2200–2800 kg/m³.

With no custom probe points, four buoyancy probes are generated from the object's collider bounds. Set custom local probe points for long hulls or unusual shapes. The component does not add Rigidbody or buoyancy to every object automatically.

## Important boundaries

- Water rendering and buoyancy are integrated; splash particles, boat wakes and player swimming are not yet implemented.
- ShoreLine surface effects can be extended through `WaterEffectSource`; any new wake/ripple source must implement both `Draw` and `AddSurface` where physical height/flow is required.
- The legacy `LowPoly/Water` shader and its SeaQuad are removed. `TerrainPalette.waterLevel` remains as the world sea-level datum used by coast generation and the new ocean.
- Unity compilation, scene rendering and physics play tests must still be verified in the Unity Editor.
