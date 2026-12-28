#ifndef KAVS_TREE_CANOPY_INCLUDED
#define KAVS_TREE_CANOPY_INCLUDED

// The camera ray and the card's baked mass data recover one shared ellipsoid normal.
// This makes overlapping cards shade as a continuous canopy volume instead of
// exposing a separate bright/dark normal on every billboard.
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

float3 KAVSTreeCanopyNormal(float3 positionWS, float4 volumeA, float4 volumeB,
                            float3 fallbackNormalWS, float volumeShading,
                            float crownLight, float clumpEdge)
{
    float3 surfaceOS = TransformWorldToObject(positionWS);
    float3 cameraOS = TransformWorldToObject(_WorldSpaceCameraPos);

    float3 clumpCentre = volumeA.xyz;
    float3 clumpRadii = float3(volumeA.w, volumeB.x, volumeA.w);
    float3 crownCentre = float3(0.0, volumeB.y, 0.0);
    float3 crownRadii = float3(volumeB.z, volumeB.w, volumeB.z);

    float3 clumpNormal = KAVSTreeEllipsoidNormal(surfaceOS, cameraOS, clumpCentre, clumpRadii);
    float3 crownNormal = KAVSTreeEllipsoidNormal(surfaceOS, cameraOS, crownCentre, crownRadii);

    float crownRadius = length((surfaceOS - crownCentre) / max(crownRadii, 0.001));
    float edge = smoothstep(0.52, 1.02, crownRadius);
    float globalShare = saturate(crownLight * (1.0 - edge * clumpEdge));
    float3 volumeNormalOS = normalize(lerp(clumpNormal, crownNormal, globalShare));
    float3 volumeNormalWS = TransformObjectToWorldNormal(volumeNormalOS);
    return normalize(lerp(fallbackNormalWS, volumeNormalWS, saturate(volumeShading)));
}

#endif
