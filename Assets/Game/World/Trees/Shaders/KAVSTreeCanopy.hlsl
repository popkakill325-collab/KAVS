#ifndef KAVS_TREE_CANOPY_INCLUDED
#define KAVS_TREE_CANOPY_INCLUDED

// Evaluate one continuous crown-envelope normal at the foliage card centre.
// Do not ray-project the card through the ellipsoid from the camera: that makes
// the normal view-dependent and creates a moving spherical/semicircular boundary
// along the crown silhouette as the camera rotates.
float3 KAVSTreeCanopyNormal(float3 cardCentreOS, float4 crownVolume,
                            float3 fallbackNormalWS, float volumeShading)
{
    float3 crownCentreOS = float3(0.0, crownVolume.x, 0.0);
    float3 radii = max(float3(crownVolume.y, crownVolume.z, crownVolume.y),
                       float3(0.001, 0.001, 0.001));

    // The ellipsoid gradient is a stable, view-independent normal field.
    float3 gradientOS = (cardCentreOS - crownCentreOS) / (radii * radii);
    float gradientLengthSq = dot(gradientOS, gradientOS);
    float3 crownNormalOS = gradientLengthSq > 0.000001
        ? gradientOS * rsqrt(gradientLengthSq)
        : float3(0.0, 1.0, 0.0);

    float3 crownNormalWS = TransformObjectToWorldNormal(crownNormalOS);
    return normalize(lerp(fallbackNormalWS, crownNormalWS, saturate(volumeShading)));
}

#endif
