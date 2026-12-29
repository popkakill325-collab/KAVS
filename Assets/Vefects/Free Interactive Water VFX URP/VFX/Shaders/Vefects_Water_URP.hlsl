// Vefects - Free Interactive Water VFX - URP
// The bridge between URP and Vefects_Water_Core.hlsl. The Custom Expression nodes of the Amplify shaders call these functions.
//
// Unity works in metres with Y up. The water maths works in centimetres with Z up:
//   P = positionWS.xzy * 100      N = normalWS.xzy      positionWS = P.xzy * 0.01
//
// Everything that starts with _VW_ is set by the Vefects_Water component, for each water on its own. The one the camera is over also sets them as globals.

#ifndef VEFECTS_WATER_URP
#define VEFECTS_WATER_URP

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

float4 _VW_Clock;		// x: water time, y: 1 when there is a water component in the scene
float4 _VW_Center;		// xyz: centre of the water, water space
float4 _VW_Size;		// xy: half size in cm, z: cosine of the yaw, w: sine of the yaw
float4 _VW_Ripples[8];	// xy: centre, z: age, w: strength
float4 _VW_Line;		// x: 1 while the camera crosses the surface, y: depth of the eye in cm, z: wobble
float4 _VW_Slope;		// xy: tilt of the surface at the camera
float4 _VW_Sun;			// xy: how much the light leans, z: caustics intensity
float4 _VW_Eye;			// x: submerged, y: near the surface, z: drops, w: dunk
float4 _VW_Seed;		// x: seed of the drops
float4 _VW_Above_At;	// xyz: where the world above was captured from, w: 1 = there is a capture
float4 _VW_Burst_At;	// xyz: centre of the bubble burst, w: age
float4 _VW_Burst_Speed;	// xyz: speed of the camera when it went under, w: height of the surface
float4 _VW_Reflection;	// x: 1 = screen space reflections  yzw: tint of the reflection probes
float4 _VW_Mask_At;		// xy: centre of the Vefects_Water_Mask, w: 1 = there is one
float4 _VW_Mask_Axes;	// xy: cosine and sine of its yaw, over its size

TEXTURE2D(_VW_Above_Color);	SAMPLER(sampler_VW_Above_Color);
TEXTURE2D(_VW_Above_Depth);	SAMPLER(sampler_VW_Above_Depth);
TEXTURE2D(_VW_Mask_Texture);	SAMPLER(sampler_VW_Mask_Texture);
TEXTURE2D_X(_VW_Scene_Color);

float3 VW_ToWater(float3 positionWS)	{ return positionWS.xzy*100; }
float3 VW_ToWorld(float3 P)				{ return P.xzy*0.01; }
float3 VW_Camera()						{ return _WorldSpaceCameraPos.xzy*100; }
float  VW_Time()						{ return _VW_Clock.y > 0.5 ? _VW_Clock.x : _TimeParameters.x; }

float  VW_Depth(float2 uv)				{ return SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_PointClamp, UnityStereoTransformScreenSpaceTex(uv), 0).r; }

// What the maths needs from the host. Uv goes from the top down there, and from the bottom up in Unity
float3 VW_SceneColor(float2 uv)	{ return SAMPLE_TEXTURE2D_X_LOD(_VW_Scene_Color, sampler_LinearClamp, float2(uv.x, 1-uv.y), 0).rgb; }
float3 VW_WorldAt(float2 uv)
{
	float d = VW_Depth(uv);
	#if !UNITY_REVERSED_Z
		d = lerp(UNITY_NEAR_CLIP_VALUE, 1, d);
	#endif
	return ComputeWorldSpacePosition(uv, d, UNITY_MATRIX_I_VP);
}
float3 VW_SceneRay(float2 uv)
{
	float3 r = VW_ToWater(VW_WorldAt(float2(uv.x, 1-uv.y))-_WorldSpaceCameraPos); float l = length(r); return r*min(1, 200000/max(l, 1));
}
float4 VW_AboveAt(float2 uv)	{ return float4(SAMPLE_TEXTURE2D_LOD(_VW_Above_Color, sampler_VW_Above_Color, uv, 0).rgb, SAMPLE_TEXTURE2D_LOD(_VW_Above_Depth, sampler_VW_Above_Depth, uv, 0).r*100); }

#define V_SCENE_COLOR(uv)	VW_SceneColor(uv)
#define V_SCENE_RAY(uv)		VW_SceneRay(uv)
#define V_ABOVE(uv)			VW_AboveAt(uv)
#include "Vefects_Water_Core.hlsl"

// ---------------------------------------------------------------- Shared by the two faces of the water

// Position before the waves move it, water space
float3 VW_Rest(float3 positionOS) { return VW_ToWater(TransformObjectToWorld(positionOS)); }

// How much of the waves is left where a Vefects_Water_Mask is painted
float VW_Calm(float3 Rest) { return _VW_Mask_At.w < 0.5 ? 1 : VMask(_VW_Mask_Texture, sampler_LinearClamp, Rest.xy, _VW_Mask_At, _VW_Mask_Axes.xy); }

// Vertex offset, object space: waves and ripples
float3 VW_Waves(float3 Rest, float Height, float Scale, float Chop)
{
	float3 c = VW_ToWater(TransformObjectToWorld(float3(0,0,0))); float dist = length(Rest.xy-c.xy);
	float3 o = VWaveOffset(Rest.xy, VW_Time(), Height, Scale, Chop, dist);
	if (dist < 8500) { [loop] for (int i=0;i<8;i++) if (_VW_Ripples[i].w > 0.0005) o.z += VRippleHeight(Rest.xy, _VW_Ripples[i]); }
	return TransformWorldToObjectDir(VW_ToWorld(o*VW_Calm(Rest)), false);
}

// xy: slope of the surface, z: height of the crest 0-1
float3 VW_Slope(float3 Rest, float Height, float Scale, float Chop)
{
	float4 s = VWaveSlope(Rest.xy, VW_Time(), Height, Scale, Chop, length(Rest-VW_Camera()));
	[loop] for (int i=0;i<8;i++) if (_VW_Ripples[i].w > 0.0005) s.xy -= VRippleSlope(Rest.xy, _VW_Ripples[i]);
	return float3(s.xy, s.w)*VW_Calm(Rest);
}

// 1 over the water, 0 outside its rectangle
float VW_Pool(float3 Rest)
{
	if (_VW_Clock.y < 0.5) return 1;
	float2 d = Rest.xy-_VW_Center.xy; d = float2(d.x*_VW_Size.z+d.y*_VW_Size.w, d.y*_VW_Size.z-d.x*_VW_Size.w); return all(abs(d) < _VW_Size.xy) ? 1 : 0;
}

// Distance to the line where the water cuts the view: above > 0, below < 0, 99 when the camera is not crossing it
float VW_Waterline(float3 positionWS) { return _VW_Line.x > 0.5 ? VWaterline(VW_ToWater(positionWS-_WorldSpaceCameraPos), _VW_Line.y, _VW_Slope.xy, VW_Time(), _VW_Line.z) : 99; }

// What to cut from each face. Face 1: seen from above, -1: seen from below
float VW_Mask(float3 Rest, float3 positionWS, float Face) { float l = VW_Waterline(positionWS); return (Face > 0 ? l < 0 : (l > 0 && l < 90)) ? 0 : VW_Pool(Rest); }

// ---------------------------------------------------------------- The surface, from above

float3 VW_Normal(Texture2D Td, SamplerState Sd, float3 Rest, float3 Slope, float Amount, float Scale)
{
	float far = saturate(length(Rest-VW_Camera())/20000); float3 n = float3(Slope.xy-VDetailSlope(Td, Sd, Rest.xy, VW_Time(), Scale)*Amount*lerp(1, 0.25, sqrt(far)), 1); return normalize(n).xzy;
}

// x: cover, y: how white, zw: slope of the bubbles
float4 VW_Foam(Texture2D Tf, SamplerState Sf, Texture2D Tn, SamplerState Sn, float3 Rest, float3 Slope, float Amount, float Size) { return VFoam(Tf, Sf, Tn, Sn, Rest.xy, VW_Time(), Slope.z, Amount, Size); }
float3 VW_Foam_Color(float4 Foam, float3 Color) { return 1.5*Color*Foam.y*lerp(float3(0.62, 0.90, 0.94), 1, Foam.y)*Foam.x; }
float3 VW_Foam_Normal(float4 Foam, float3 N) { return normalize(N-float3(Foam.z, 0, Foam.w)*Foam.x); }

float VW_Fresnel(float3 N, float3 V) { float f = 1-saturate(dot(N, V)); f *= f; return lerp(0.02, 1, f*f); }

float2 VW_Project(float3 positionWS) { return ComputeNormalizedDeviceCoordinates(positionWS, UNITY_MATRIX_VP); }
float VW_EyeDepth(float3 positionWS) { return -TransformWorldToView(positionWS).z; }

float3 VW_Screen(float2 uv) { return SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, UnityStereoTransformScreenSpaceTex(uv), 0).rgb; }

// Light that reaches the water: the ambient of the scene and the main light
float3 VW_Light()
{
	float4 up = float4(0, 1, 0, 1); float3 a = max(float3(dot(unity_SHAr, up), dot(unity_SHAg, up), dot(unity_SHAb, up)), 0);
	return a+_MainLightColor.rgb*saturate(_MainLightPosition.y)*0.35;
}

// What is under the water, refracted, minus what the water eats, plus the light it gives back
float3 VW_Body(float3 positionWS, float3 N, float3 Scatter, float3 Absorption, float Crest, float Refraction, float Brightness)
{
	float3 V = normalize(positionWS-_WorldSpaceCameraPos); float2 uv = VW_Project(positionWS); float eye = VW_EyeDepth(positionWS);
	float thick = distance(VW_WorldAt(uv), positionWS); float3 R = normalize(lerp(V, refract(V, N, 1/1.333), saturate((Refraction-1)*3)));
	float2 uv2 = VW_Project(positionWS+R*min(thick, 9)); float2 rim = saturate((0.5-abs(uv2-0.5))*20); uv2 = lerp(uv, uv2, rim.x*rim.y);
	if (LinearEyeDepth(VW_Depth(uv2), _ZBufferParams) < eye) uv2 = uv; // that one is in front of the water
	float metres = distance(VW_WorldAt(uv2), positionWS); float3 s = Scatter*0.1*(1+3.5*Crest*Crest), ext = max(Absorption*0.1+s, 1e-4), T = exp(-ext*metres);
	return VW_Screen(uv2)*T+s/ext*(1-T)*VW_Light()*Brightness;
}

// What the water reflects: the screen where it can be seen there, and the reflection probes of the scene everywhere else
float4 VW_ScreenMirror(float3 positionWS, float3 R)
{
	float t = 0, stp = 0.35; float3 p = positionWS+float3(0, 0.05, 0); float2 uv = 0; bool hit = false;
	[loop] for (int i=0;i<44;i++)
	{
		float last = t; t += stp; stp *= 1.13; float3 q = p+R*t; float e = VW_EyeDepth(q); if (e < 0.05) break;
		uv = VW_Project(q); if (any(abs(uv-0.5) > 0.5)) break;
		float d = e-LinearEyeDepth(VW_Depth(uv), _ZBufferParams);
		if (d > 0)
		{
			if (d > (t-last)*1.6+0.2) continue; // behind something thin: go on
			float a = last, b = t; [loop] for (int j=0;j<5;j++) { float m = (a+b)*0.5; float3 w = p+R*m; uv = VW_Project(w); if (VW_EyeDepth(w) > LinearEyeDepth(VW_Depth(uv), _ZBufferParams)) b = m; else a = m; }
			hit = true; break;
		}
	}
	if (!hit) return 0;
	float2 r = saturate((0.5-abs(uv-0.5))*9); return float4(VW_Screen(uv), r.x*r.y);
}

float3 VW_Mirror(float3 positionWS, float3 N)
{
	float3 V = normalize(positionWS-_WorldSpaceCameraPos), R = reflect(V, N); R.y = max(R.y, 0.02); R = normalize(R); // never what is under the water
	#if defined(UNIVERSAL_LIGHTING_INCLUDED) || defined(UNIVERSAL_GLOBAL_ILLUMINATION_INCLUDED)
		float3 probe = CalculateIrradianceFromReflectionProbes(R, positionWS, 0.0, VW_Project(positionWS)); probe *= lerp(_VW_Reflection.yzw, 1, smoothstep(1.5, 3, max(probe.r, max(probe.g, probe.b)))); // the lights stay bright
	#else
		float3 probe = 0;
	#endif
	float4 s = _VW_Reflection.x > 0.5 ? VW_ScreenMirror(positionWS, R) : 0; return lerp(probe, s.rgb, s.a);
}

// Light that enters the thin crests and comes back out
float3 VW_Glow(float3 Color, float Intensity, float Crest, float3 N, float3 positionWS, float Foam)
{
	float f = pow(1-saturate(dot(normalize(_WorldSpaceCameraPos-positionWS), N)), 5); return Color*Intensity*(0.55+1.5*Crest*Crest)*(1-f)*(1-Foam);
}

// ---------------------------------------------------------------- The surface, from below

float3 VW_Underside(float3 positionWS, float3 Slope, float Chop, float Strength, float3 Sky, float3 Deep, float Brightness)
{
	return VUnderside(_VW_Above_Color, sampler_VW_Above_Color, VW_ToWater(positionWS), VW_Camera(), Slope.xy, VW_Time(), Chop, _VW_Above_At.xyz, 3.2709, _VW_Above_At.w, Strength, Sky, Deep, Brightness);
}

// ---------------------------------------------------------------- The eye

float3 VW_Lens(Texture2D Tn, SamplerState Sn, Texture2D Td, SamplerState Sd, float3 positionWS, float2 uv, float3 Fog, float3 Tint, float Density, float Shafts, float Distort, float Thickness)
{
	return VLens(Tn, Sn, Td, Sd, float2(uv.x, 1-uv.y), uv*_ScreenParams.xy, _ScreenParams.x/_ScreenParams.y, VW_Camera(), VW_Time(), VW_Waterline(positionWS), _VW_Eye.x, _VW_Line.y, Thickness, _VW_Eye.y, _VW_Eye.z, _VW_Eye.w, _VW_Seed.x, Fog, Tint, Density, Shafts*saturate(_VW_Sun.z), _VW_Sun.xy, 0, Distort);
}

// ---------------------------------------------------------------- Caustics over whatever is in the depth buffer

float VW_Fog(float3 positionWS)
{
	#if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
		return ComputeFogIntensity(ComputeFogFactorZ0ToFar(max(VW_EyeDepth(positionWS)-_ProjectionParams.y, 0)));
	#else
		return 1;
	#endif
}
float3 VW_Caustics(Texture2D Tc, SamplerState Sc, Texture2D Tn, SamplerState Sn, float2 uv, float Scale, float Fade, float Floor)
{
	float raw = VW_Depth(uv); if (Linear01Depth(raw, _ZBufferParams) > 0.999) return 0;
	float2 px = 1/_ScreenParams.xy; float3 w = VW_WorldAt(uv); float3 P = VW_ToWater(w); if (P.z > _VW_Center.z+900) return 0;
	float bottom = UNITY_MATRIX_M._m13-UNITY_MATRIX_M._m11*0.5; if (Floor < 0.5 && w.y < bottom+0.03) return 0; // the box of light ends on the floor of the water
	// 20 cm wider than the water on each side, so that it never ends on a wall
	float2 b = P.xy-_VW_Center.xy; b = _VW_Size.xy+20-abs(float2(b.x*_VW_Size.z+b.y*_VW_Size.w, b.y*_VW_Size.z-b.x*_VW_Size.w)); float edge = saturate(min(b.x, b.y)/20); if (edge <= 0) return 0;
	// The normal comes from the depth, always from the closest neighbours, so the edges stay clean
	float3 l = VW_WorldAt(uv-float2(px.x, 0)), r = VW_WorldAt(uv+float2(px.x, 0)), d = VW_WorldAt(uv-float2(0, px.y)), u = VW_WorldAt(uv+float2(0, px.y));
	float3 dx = distance(l, w) < distance(r, w) ? w-l : r-w, dy = distance(d, w) < distance(u, w) ? w-d : u-w, n = normalize(cross(dy, dx)+float3(0, 1e-9, 0)); if (dot(n, _WorldSpaceCameraPos-w) < 0) n = -n;
	return edge*VCaustics(Tc, Sc, Tn, Sn, P, n.xzy, VW_Camera(), _VW_Center.z, _VW_Sun.xy, VW_Time(), Scale, Fade)*_VW_Sun.z*VW_Fog(w);
}

// ---------------------------------------------------------------- Bubbles

float3 VW_Bubble(float3 positionOS, float2 A, float2 B, float2 C, float Spread, float Duration, float Size)
{
	float4 b = VBubble(float4(A, B), C, _VW_Burst_At.w, _VW_Burst_Speed.xyz, Spread, Duration); float3 c = _VW_Burst_At.xyz+b.xyz; float r = b.w*Size*step(c.z, _VW_Burst_Speed.w-b.w);
	float3 q = VW_ToWater(TransformObjectToWorld(positionOS)-TransformObjectToWorld(float3(0,0,0))); q.z -= 4*round(q.z/4); return TransformWorldToObject(VW_ToWorld(c+q*r))-positionOS;
}
// rgb: colour, a: opacity
float4 VW_Bubble_Color(float3 N, float3 positionWS, float3 Color, float Brightness)
{
	float3 n = normalize(N), v = normalize(_WorldSpaceCameraPos-positionWS); float f = saturate(1-dot(n, v)), rim = pow(f, 2.2)*smoothstep(1.0, 0.86, f), sp = pow(saturate(dot(n, normalize(v+float3(0, 1.3, 0)))), 60);
	return float4(Color*Brightness*(0.35+rim)+sp*Brightness*1.5, saturate(0.05+0.75*rim+sp));
}

// ---------------------------------------------------------------- Depth of the capture of the world above, in metres

float VW_Capture_Depth(float2 uv) { return min(LinearEyeDepth(VW_Depth(uv), _ZBufferParams), 300); }

#endif
