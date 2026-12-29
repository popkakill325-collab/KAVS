// Vefects - Free Interactive Water VFX - URP
// Materials of the demo rooms.

#ifndef VEFECTS_WATER_DEMO
#define VEFECTS_WATER_DEMO

#include "../../../VFX/Shaders/Vefects_Water_URP.hlsl"

float4 _VW_Demo_Light;	// rgb: how much of the baked light is left, a: brightness of the sky. Set by Demo_Water_Lighting
float4 _VW_Demo_Sky;	// rgb: colour of the sky

float4 VD_Light()	{ return dot(_VW_Demo_Light, 1) > 0 ? _VW_Demo_Light : 1; }
float3 VD_Sky()		{ return dot(_VW_Demo_Sky, 1) > 0 ? _VW_Demo_Sky.rgb : float3(1, 0.95, 0.88); }

// Concrete and panels. The concrete, much larger and turned, hides the repetition. Never a picture with joints: they would be seen as a grid
float3 VD_Scene(Texture2D T, SamplerState S, Texture2D Tl, SamplerState Sl, float2 uv, float Tiling, float Stains, float3 Tint)
{
	float large = SAMPLE_TEXTURE2D(Tl, Sl, mul(float2x2(0.8,-0.6,0.6,0.8), uv)*0.19+0.37).g; return SAMPLE_TEXTURE2D(T, S, uv*Tiling).rgb*lerp(1, large/0.40, Stains)*Tint*VD_Light().rgb;
}

// What rough concrete and panels reflect: the room, as bright as the baked light around them. The moods do not dim it
float3 VD_Sheen(float3 positionWS, float3 N, float2 uv1, float Rough, float Occlusion, float Strength)
{
	#if (defined(UNIVERSAL_LIGHTING_INCLUDED) || defined(UNIVERSAL_GLOBAL_ILLUMINATION_INCLUDED)) && !(defined(SHADERPASS) && (SHADERPASS == SHADERPASS_META))
		#if defined(LIGHTMAP_ON)
			float3 gi = SampleLightmap(uv1*unity_LightmapST.xy+unity_LightmapST.zw, N);
		#else
			float3 gi = SampleSH(N);
		#endif
		float3 V = normalize(_WorldSpaceCameraPos-positionWS), R = reflect(-V, N); float2 uv = VW_Project(positionWS); Rough = saturate(Rough);
		float3 room = CalculateIrradianceFromReflectionProbes(R, positionWS, Rough, uv), k = float3(0.2126, 0.7152, 0.0722), all = 0;
		all += CalculateIrradianceFromReflectionProbes(float3(0.577, 0.577, 0.577), positionWS, 1, uv); all += CalculateIrradianceFromReflectionProbes(float3(-0.577, 0.577, -0.577), positionWS, 1, uv);
		all += CalculateIrradianceFromReflectionProbes(float3(0.577, -0.577, -0.577), positionWS, 1, uv); all += CalculateIrradianceFromReflectionProbes(float3(-0.577, -0.577, 0.577), positionWS, 1, uv);
		float4 r = Rough*float4(-1, -0.0275, -0.572, 0.022)+float4(1, 0.0425, 1.04, -0.04); float a = min(r.x*r.x, exp2(-9.28*saturate(dot(N, V))))*r.x+r.y; float f = 0.04*(-1.04*a+r.z)+1.04*a+r.w;
		return room/max(dot(all, k)*0.25, 0.01)*dot(gi, k)*f*Occlusion*Strength*0.85;
	#else
		return 0;
	#endif
}

// The round roof light: concrete that turns into white light on its way up
float3 VD_Skylight(Texture2D T, SamplerState S, float2 uv, float3 normalWS, float Tiles, float3 Tint, float Brightness, float Edge, float Joints, float Side)
{
	float v = saturate(uv.y*1.06-0.06); float2 U = uv*float2(1, Tiles), f = abs(frac(U+0.5)-0.5), w = fwidth(U)+0.012, j = saturate(1-f/w)*0.012/w*2; float joint = 1-Joints*saturate(max(j.x, j.y));
	return lerp(joint*SAMPLE_TEXTURE2D(T, S, U).rgb*Tint*VD_Light().rgb*Edge*(1-Side*dot(normalWS.xz, float2(0.84,0.55))), VD_Sky()*Brightness*VD_Light().a, v*v*v);
}

// Letters of the signs. Five looks instead of one: small letters stay in one piece from far away
float VD_Letter(Texture2D T, SamplerState S, float2 uv)
{
	float2 x = ddx(uv)*0.33, y = ddy(uv)*0.33; return (SAMPLE_TEXTURE2D(T, S, uv).a+SAMPLE_TEXTURE2D(T, S, uv+x+y).a+SAMPLE_TEXTURE2D(T, S, uv+x-y).a+SAMPLE_TEXTURE2D(T, S, uv-x+y).a+SAMPLE_TEXTURE2D(T, S, uv-x-y).a)*0.2;
}

// Two-tone plastic. R: which tone, G: where it is welded, B: where it is worn
float3 VD_Plastic(float4 Mask, float3 A, float3 B) { return lerp(B, A, Mask.r)*(1-0.35*Mask.g)*(0.92+0.08*Mask.b)*VD_Light().rgb; }

// What a polished floor reflects from the screen. The rest comes from the reflection probe
float4 VD_Polished(Texture2D Tn, SamplerState Sn, Texture2D To, SamplerState So, float3 positionWS, float2 uv, float Rough, float Strength)
{
	float3 n = UnpackNormal(SAMPLE_TEXTURE2D(Tn, Sn, uv)); float3 N = normalize(float3(n.x, n.z, n.y)), V = normalize(positionWS-_WorldSpaceCameraPos), R = reflect(V, N); R.y = max(R.y, 0.01); R = normalize(R);
	float4 s = VW_ScreenMirror(positionWS, R); float f = 1-saturate(-dot(V, N)), g = saturate(SAMPLE_TEXTURE2D(To, So, uv).g*Rough); f = lerp(0.04, 1-g*0.7, f*f*f*f*f);
	return float4(s.rgb*f*Strength, s.a*step(n.z, 1.01));
}

#endif
