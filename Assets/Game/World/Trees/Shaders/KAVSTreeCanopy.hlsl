#ifndef KAVS_TREE_CANOPY_INCLUDED
#define KAVS_TREE_CANOPY_INCLUDED

// Recover one shared normal from the whole crown. Per-Puff ellipsoid normals
// create visible circular lighting patches on the individual foliage masses;
// every card should instead shade as part of the same continuous canopy.
float3 KAVSTreeEllipsoidNormal(float3 surfaceOS, float3 cameraOS,
                               float3 centreOS, float3 radiiOS)
{
    float3 radii = max(radiiOS, float3(0.001, 0.001, 0.001));
    float3 inverseRadii = rcp(radii);
    float3 origin = (cameraOS - centreOS) * inverseRadii;
    float3 ray = normalize(surfaceOS - cameraOS);
    float3 direction = ray * inverseRadii;
    float a = max(dot(direction, direction), 0.000001);
    float b = dot(origin, direction);
    float c = dot(origin, origin) - 1.0;
    float discriminant = b * b - a * c;

    float3 hitOS = surfaceOS;
    if (discriminant > 0.000001)
    {
        float root = sqrt(discriminant);
        float nearHit = (-b - root) / a;
        float farHit = (-b + root) / a;
        // Outside the volume use the first intersection. From inside the crown,
        // use the exit surface and turn its normal toward the viewer.
        float distance = c > 0.0 ? (nearHit > 0.0 ? nearHit : farHit) : farHit;
        if (distance > 0.0)
            hitOS = cameraOS + ray * distance;
    }

    float3 normalOS = normalize((hitOS - centreOS) / (radii * radii));
    if (dot(normalOS, cameraOS - surfaceOS) < 0.0)
        normalOS = -normalOS;
    return normalOS;
}

float3 KAVSTreeCanopyNormal(float3 positionWS, float4 crownVolume,
                            float3 fallbackNormalWS, float volumeShading)
{
    float3 surfaceOS = TransformWorldToObject(positionWS);
    float3 cameraOS = TransformWorldToObject(_WorldSpaceCameraPos);

    // All cards use the crown envelope, never a separate ellipsoid per Puff.
    float3 crownCentre = float3(0.0, crownVolume.x, 0.0);
    float3 crownRadii = float3(crownVolume.y, crownVolume.z, crownVolume.y);
    float3 crownNormal = KAVSTreeEllipsoidNormal(surfaceOS, cameraOS, crownCentre, crownRadii);
    float3 volumeNormalWS = TransformObjectToWorldNormal(crownNormal);
    return normalize(lerp(fallbackNormalWS, volumeNormalWS, saturate(volumeShading)));
}

#endif
