// Vefects - Free Interactive Water VFX
// Water maths, the same as in our Unreal pack. Vefects_Water_URP.hlsl connects it to URP.
//
// WATER SPACE: centimetres, Z up. Unreal world space already is water space.
// Unity: float3 P = positionWS.xzy * 100;   float3 N = normalWS.xzy;   and back: positionWS = P.xzy * 0.01;
//
// Before including, the host defines the samplers it needs:
//   V_SCENE_COLOR(uv) float3   screen colour (Unity: _CameraOpaqueTexture or the blit source)
//   V_SCENE_RAY(uv)   float3   vector from the camera to the scene point, water space
//   V_ABOVE(uv)       float4   capture looking up from the surface: rgb colour, a distance in cm

#ifndef VEFECTS_WATER_CORE
#define VEFECTS_WATER_CORE

//@ Noise
// T_Vefects_Water_Noise_01. G holds 32 blobs per tile, so p counts blobs
float VNoise(Texture2D Tn, SamplerState Sn, float2 p) { return Tn.SampleLevel(Sn, p/32, 0).g; }
//@ end

//@ Waves
// Eight Gerstner waves. Vefects_Water.cs uses the very same table to float objects: keep both in sync.
// xy direction, z length (cm), w amplitude (cm)
float4 VWave(int i)
{
	const float4 W[8] = { float4(0.62,0.78,2600,6.0), float4(-0.88,0.47,1850,5.0), float4(0.97,-0.24,1200,4.0), float4(0.20,0.98,825,3.1), float4(-0.55,-0.84,550,2.2), float4(0.81,0.59,365,1.5), float4(-0.35,0.94,245,0.95), float4(0.94,0.34,165,0.6) };
	return W[i];
}
float VPhase(int i) { const float Q[8] = { 0, 1.7, 3.1, 0.6, 4.4, 2.2, 5.3, 3.9 }; return Q[i]; }

// Displacement of the point that rests at P. Dist: distance to the mesh centre, so each wave stops where the mesh gets too coarse for it
float3 VWaveOffset(float2 P, float T, float Height, float Scale, float Chop, float Dist)
{
	float3 o = 0;
	[loop] for (int i=0;i<8;i++)
	{
		float4 w = VWave(i); float len = w.z*Scale, k = 6.2831853/len, m = len*0.25, reach = m < 400 ? m/0.0245 : 33000+(m-400)/0.1; // the spacing of SM_Vefects_Water_Ocean_01
		float a = w.w*Height*saturate((reach-Dist)/(reach*0.3)), s, c; sincos(k*dot(w.xy,P)-sqrt(980*k)*0.72*T+VPhase(i), s, c);
		o += float3(w.xy*(c*a*Chop), s*a);
	}
	return o;
}
// xy: slope to subtract from the normal, z: up, w: crest height 0-1
float4 VWaveSlope(float2 P, float T, float Height, float Scale, float Chop, float CamDist)
{
	float3 n = float3(0,0,1); float hi = 0;
	[loop] for (int i=0;i<8;i++)
	{
		float4 w = VWave(i); float k = 6.2831853/(w.z*Scale), a = w.w*Height*saturate(1.6-CamDist*k*0.0225), s, c; sincos(k*dot(w.xy,P)-sqrt(980*k)*0.72*T+VPhase(i), s, c);
		n += float3(-w.xy*(k*a*c), -Chop*k*a*s); hi += s*a;
	}
	return float4(n.xy/max(n.z,0.35), n.z, saturate(hi/50*1.5+0.12));
}
//@ end

//@ Mask
// How much of the waves is left where Vefects_Water_Mask is painted: 1 all, 0 none. C: centre and on, A: cosine and sine of its yaw over its size
float VMask(Texture2D Tm, SamplerState Sm, float2 P, float4 C, float2 A)
{
	float2 d = P-C.xy, l = float2(d.x*A.x+d.y*A.y, d.y*A.x-d.x*A.y);
	return C.w < 0.5 || any(abs(l) > 0.496) ? 1 : 1-saturate(Tm.SampleLevel(Sm, float2(l.y+0.5,0.5-l.x), 0).r);
}
//@ end

//@ Ripples
// Each ripple: xy centre (cm), z age (s), w strength. It grows by itself with its age
float VRippleHeight(float2 P, float4 R)
{
	float d = length(P-R.xy), f0 = R.z*230, wd = 130+R.z*55, L = 34+R.z*2.5, u = (d-f0)/wd;
	return -cos((d-f0)/L)*L*exp(-u*u)*R.w/(1+d*0.0012);
}
float2 VRippleSlope(float2 P, float4 R)
{
	float2 o = P-R.xy; float d = length(o), f0 = R.z*230, wd = 130+R.z*55, u = (d-f0)/wd;
	return o/max(d,60)*sin((d-f0)/(34+R.z*2.5))*exp(-u*u)*R.w/(1+d*0.0012);
}
//@ end

//@ Detail
// Fine moving chop on top of the big waves: T_Vefects_Water_Detail_01_N, three times, each one its own way
float2 VDetailSlope(Texture2D Td, SamplerState Sd, float2 P, float T, float Scale)
{
	float2 p = P/Scale; float2 a = Td.Sample(Sd, p/1500+float2(0.011,0.017)*T).rg*2-1, b = Td.Sample(Sd, mul(float2x2(0.8,-0.6,0.6,0.8),p)/780-float2(0.026,0.012)*T).rg*2-1, c = Td.Sample(Sd, mul(float2x2(0.28,-0.96,0.96,0.28),p)/290+float2(0.035,-0.045)*T).rg*2-1;
	return a*3.0+mul(b,float2x2(0.8,-0.6,0.6,0.8))*2.4+mul(c,float2x2(0.28,-0.96,0.96,0.28))*1.5;
}
//@ end

//@ Foam
// Optional foam on the crests: T_Vefects_Water_Foam_01, R lace, G bubbles. Amount 0 = clean water (default)
// The lace says where there is foam, the bubbles of two sizes eat its edges and give it body. x cover, y how white, zw slope of the bubbles
float4 VFoam(Texture2D Tf, SamplerState Sf, Texture2D Tn, SamplerState Sn, float2 P, float T, float Crest, float Amount, float Size)
{
	if (Amount < 0.001) return 0;
	float2 q = P/Size; float4 w = Tn.SampleLevel(Sn, q/3050+0.0055*T, 0), v = Tn.SampleLevel(Sn, q/1210+0.004*T, 0);
	float dens = saturate(Amount*(smoothstep(0.30,0.95,Crest)*0.80+smoothstep(0.40,0.72,w.b)*0.45));
	float2 p = q+float2(5.1,3.2)*T+34*(v.rg-0.5)+5*float2(sin(T*0.8+v.r*6),cos(T*0.7+v.g*6));
	float3 a = Tf.Sample(Sf, p/640).rgb, b = Tf.Sample(Sf, mul(float2x2(0.8,-0.6,0.6,0.8),p)/270+0.37).rgb, c = Tf.Sample(Sf, mul(float2x2(0.28,-0.96,0.96,0.28),p)/105+0.71).rgb;
	float bub = saturate(max(b.g*0.85,c.g)*0.8+0.25*b.g*c.g), lace = max(a.r*0.95, b.r*(0.35+0.5*a.r)), h = lace*lerp(0.75,1,b.b)+(bub-0.40)*0.62+(c.r-0.5)*0.14-(1.02-dens);
	float body = dens < 0.02 ? 0 : smoothstep(0,0.14,h), thick = saturate(h*1.5), tall = body*(thick*2.2+bub*1.8);
	float2 px = ddx(P), py = ddy(P), g = float2(ddx(tall)*py.y-ddy(tall)*px.y, ddy(tall)*px.x-ddx(tall)*py.x)/max(abs(px.x*py.y-px.y*py.x),1e-4)*sign(px.x*py.y-px.y*py.x);
	return float4(body*saturate(0.12+0.95*bub+0.55*thick), saturate(0.10+0.95*bub*bub+0.28*bub+0.10*thick), g*min(1,0.55/max(length(g),1e-4)));
}
//@ end

//@ Waterline
// Signed distance, in cm on a virtual lens 14 cm in front of the eye, to the line where the water cuts the view. Above > 0, below < 0
// Dir: view ray. H: how far the eye is below the surface. Slope: tilt of the surface at the eye
float VWaterline(float3 Dir, float H, float2 Slope, float T, float Wobble)
{
	float3 r = normalize(Dir)*14;
	return r.z-(H+dot(Slope,r.xy)+Wobble*(0.45*sin(r.x*0.55+r.y*0.4+T*1.75)+0.22*sin(r.y*1.3-r.x*0.9-T*2.8)));
}
//@ end

//@ Caustics
// One look at the net: T_Vefects_Water_Caustics_01 twice, sliding over itself, with its colours a bit apart
float3 VNet(Texture2D Tc, SamplerState Sc, Texture2D Tn, SamplerState Sn, float2 p, float lod, float Split, float T)
{
	float2 w = Tn.SampleLevel(Sn, p*0.45+T*0.011, 0).rg-0.5; p += w*0.10; float2 q = mul(float2x2(0.79,-0.61,0.61,0.79),p)*1.17+0.31, a = p+float2(0.021,0.013)*T, b = q-float2(0.017,0.024)*T, split = float2(0.0046,0.0028)*Split;
	float focus = 0.45+1.1*Tn.SampleLevel(Sn, p*0.17-T*0.004, 0).r; float3 k = 0;
	for (int i=0;i<3;i++) { float x = Tc.SampleLevel(Sc, a+split*(i-1), lod).r, y = Tc.SampleLevel(Sc, b+split*(i-1), lod).r; k[i] = min(x,y)*1.7+x*y*1.4+0.30*x*x+0.18*y*y; }
	return k*focus;
}
// Light net on whatever is under the water, and its softer reflection on what stands above it.
// It falls along the sun. Walls that the sun only grazes take it from the side instead, and in between both melt into each other: no seams around a column
float3 VCaustics(Texture2D Tc, SamplerState Sc, Texture2D Tn, SamplerState Sn, float3 P, float3 N, float3 Cam, float SurfaceZ, float2 Sun, float T, float Scale, float Fade)
{
	float hz = P.z-SurfaceZ; bool below = hz < 0;
	float am = below ? exp(hz/Fade)*saturate(N.z*0.55+0.45)*smoothstep(0,7,-hz) : 0.07*exp(-hz/420)*saturate(1-hz/430)*lerp(0.22,1,1-abs(N.z)*step(0,N.z)); if (am < 0.002) return 0;
	float l = length(Sun); float2 s = l > 0.01 ? Sun/l : float2(0.8,0.6), t = float2(-s.y,s.x), k = float2(N.z*N.z+pow(dot(N.xy,s),2), pow(dot(N.xy,t),2)); k *= k; k /= max(k.x+k.y,1e-4);
	float tile = 560*Scale*(below ? 1 : 2), slope = clamp(l,0.45,1), lod = max(log2(max(length(P-Cam),1)*0.0011*256/tile),0), split = below ? 1+saturate(-hz/500) : 0.25; float3 r = 0;
	if (k.x > 0.01) r += k.x*VNet(Tc, Sc, Tn, Sn, (P.xy+hz*s*slope)/tile, lod, split, T);
	if (k.y > 0.01) r += k.y*VNet(Tc, Sc, Tn, Sn, (P.xy+hz*t*0.7)/tile, lod, split, T);
	return r*am;
}
//@ end

//@ Underside
// The surface seen from below: twenty waves that drag each other (no visible repetition), the Snell window with the world refracted in it, and total reflection outside
float3 VUnderside(Texture2D Cap, SamplerState CapSampler, float3 P, float3 Cam, float2 BigSlope, float T, float Chop, float3 AboveAt, float AboveTan, float AboveOn, float AboveStrength, float3 Sky, float3 Deep, float Brightness)
{
	float3 d = normalize(P-Cam); float dist = length(P-Cam), foot = dist*0.0011/max(abs(d.z),0.05)*0.01, t = T*2.3; float2 p = P.xy*0.01, p0 = p;
	float gust = 0.80+0.30*sin(p0.x*0.071+t*0.05+1.9*sin(p0.y*0.047+0.6))+0.22*sin(p0.y*0.113-t*0.04+1.3*sin(p0.x*0.083));
	float2 g = 0; float hh = 0, ws = 0, ang = 0.7, fr = 0.95, am = 1;
	[loop] for (int i=0;i<20;i++) { float2 dr; sincos(ang,dr.x,dr.y); float lod = saturate(1.5-fr*foot*2.2); if (lod > 0.01) { float x = dot(dr,p)*fr+t*sqrt(9.8*fr)*0.62+ang*3.1, e = exp(sin(x)-1), dx = e*cos(x); p -= dr*dx*0.34/fr*am; g += dr*dx*am*lod*(i < 5 ? 1 : gust); hh += e*am*lod; } ws += am; ang += 1232.399963; fr *= 1.19; am *= 0.885; }
	hh /= ws; float3 n = normalize(float3(BigSlope-g*0.092*Chop,1)); float c = saturate(dot(d,n)), s2 = 1.777*(1-c*c), ct = sqrt(saturate(1-s2)), rs = (1.333*c-ct)/(1.333*c+ct), rp = (c-1.333*ct)/(c+1.333*ct), F = s2 >= 1 ? 1 : saturate(0.5*(rs*rs+rp*rp));
	float3 r = reflect(d,-n); float lace = pow(saturate(hh*1.9-0.32),3); float3 mir = lerp(Sky*0.30, Deep*0.42, sqrt(saturate(-r.z)))*(0.72+0.55*lace)*Brightness, win = 0;
	if (F < 0.999)
	{
		const float3 et = float3(1.326,1.333,1.341); float dep = 9000;
		[loop] for (int j=0;j<4;j++)
		{
			int ch = j < 2 ? 1 : (j == 2 ? 0 : 2); float3 q = refract(d,-n,et[ch]); if (dot(q,q) < 0.01) q = float3(d.xy,0.05); q.z = max(q.z,0.03);
			float3 w = P+q*((AboveAt.z+dep-P.z)/q.z)-AboveAt; float2 uv = 0.5+0.5*w.yx/max(w.z,1)/AboveTan; float4 s = V_ABOVE(clamp(uv,0.002,0.998)); if (j == 0) { dep = clamp(s.a,60,20000); continue; }
			float3 lit = lerp(s.rgb*AboveStrength, Sky*Brightness*0.8, smoothstep(0.90,1.02,max(abs(uv.x-0.5),abs(uv.y-0.5))*2)); win = j == 1 ? lit : lerp(win,lit,float3(ch==0,ch==1,ch==2));
		}
		win = lerp(Sky*Brightness, win, AboveOn)*lerp(1,Sky*1.35,0.38);
	}
	return win*(1-F)+mir*F+Sky*Brightness*(0.16*pow(saturate(hh*2.1-0.55),2)+0.10*exp(-pow((s2-1)/0.05,2)));
}
//@ end

//@ Lens
// Everything that happens on the eye. Line: VWaterline while crossing, 99 otherwise. Full: 1 = completely under
float3 VLens(Texture2D Tn, SamplerState Sn, Texture2D Td, SamplerState Sd, float2 Uv, float2 Pixel, float Aspect, float3 Cam, float T, float Line, float Full, float H, float Thickness, float Near, float Drops, float Dunk, float Seed, float3 Fog, float3 Tint, float Density, float Shafts, float2 Sun, float Frame, float Distort)
{
	float2 as_ = float2(Aspect,1), off = 0, q = Uv*as_; float hard = 0, glow = 0, s = (Line < 90 ? Line : (Full > 0.5 ? -50 : 50)), un = smoothstep(0.10,-0.10,s), band = Line < 90 ? 1 : 0; s /= max(Thickness,0.05);
	float n1 = VNoise(Tn,Sn,q*5+T*0.6), n2 = VNoise(Tn,Sn,q*5+float2(17,9)-T*0.5), n3 = VNoise(Tn,Sn,q*13+float2(3,T));
	if (un > 0) { off += un*Distort*float2(n1-0.5,n2-0.5)*lerp(0.004,0.010,Near); off.y -= un*Near*0.022*saturate(-s/3); off.x += un*Near*(0.5-Uv.x)*0.05*saturate(-s/4); }
	float me = band*exp(-pow(s/0.55,2)), wide = band*exp(-pow(s/1.5,2)); off.y += me*0.055*(s > 0 ? 1 : -1)+wide*0.02*(n1-0.3); off.x += wide*(n3-0.5)*0.02; float air = 1-un;
	if (Drops > 0.001 && air > 0)
	{
		float t = (1-Drops)*3.6;
		if (t < 0.7) { float top = t/0.7*1.5-0.25, a = VNoise(Tn,Sn,float2(q.x*5,q.y*1.3-T*1.6)), b = VNoise(Tn,Sn,float2(q.x*13+4,q.y*2.2-T*2.2)); off += air*smoothstep(top-0.05,top+0.40,Uv.y+0.12*(a-0.5))*saturate(1.6-t*2.2)*float2(a-0.5,b-0.5)*float2(0.040,0.022); } // the sheet that slides off
		float2 rim = abs(Uv-0.5)*2; float side = smoothstep(0.35,0.95,max(rim.x,rim.y)), cl = 0.25+1.6*smoothstep(0.35,0.8,VNoise(Tn,Sn,q*2.6+Seed*5.3));
		[loop] for (int l=0;l<3;l++) // still droplets, from T_Vefects_Water_Drops_01: RG normal, B thickness, A the turn in which each one dries
		{
			float an = 0.6+l*1.13+Seed; float2x2 R = float2x2(cos(an),-sin(an),sin(an),cos(an)); float4 k = Td.SampleLevel(Sd, mul(R,q)*(l == 0 ? 0.9 : l == 1 ? 1.7 : 2.9)+l*0.37+Seed*1.71, 0);
			float m = smoothstep(0.02,0.16,k.b)*(1-smoothstep(0.35+2.6*k.a,0.85+2.6*k.a,t))*step(frac(k.a*13.7+l*0.31),(0.16+0.55*side)*cl); if (m < 0.01) continue; float2 n = mul(k.rg*2-1,R);
			off = lerp(off, n/as_*(0.050-0.012*l), m*air*0.9); hard = max(hard,m*0.35*air); glow += air*m*(0.16*pow(saturate(-n.y*0.8-n.x*0.35),2)-0.16*pow(saturate(length(n)),3));
		}
		[loop] for (int i=0;i<6;i++) // runners: they slide down in pulls, never up
		{
			float3 h = frac(sin((i+1)*float3(12.99,78.23,39.35)+Seed*float3(3.1,7.7,5.3))*43758.5453); float p = max(t-0.15-h.z*0.9,0); if (p <= 0) continue; float x0 = (i < 3 ? 0.03+0.27*h.x : 0.70+0.27*h.x)*as_.x, y0 = -0.03+0.45*h.y, v = 0.16+0.22*h.z, w = 3.5+3*h.x, y1 = y0+v*(p-0.85*sin(w*p)/w), life = 1-smoothstep(2.3,3.3,t);
			float x1 = x0+0.004*sin(y1*31+h.x*40), xq = x0+0.004*sin(q.y*31+h.x*40), r = (0.0065+0.004*h.y)*life; if (r < 0.001) continue; float2 o = q-float2(x1,y1); o.y *= o.y < 0 ? 0.62 : 1.0; float d = length(o)/r, m = 1-smoothstep(0.7,1.0,d);
			float tr = step(y0,q.y)*step(q.y,y1)*(1-smoothstep(0.35,0.62,abs(q.x-xq)/r))*saturate(1-(y1-q.y)/0.16)*0.7; off += air*tr*float2(-(q.x-xq)*0.9,0.002); off = lerp(off, -o/as_*(1.0+0.8*d), m*air*0.9); hard = max(hard,m*0.5*air); glow += air*m*(0.10*saturate(1-length(o/r-float2(-0.3,-0.4))*2)-0.08*smoothstep(0.6,1.0,d));
		}
	}
	float2 uv = clamp(1-abs(1-abs(Uv+off)),0.002,0.998); float ch = 0.0016*un*Distort+0.004*wide+0.003*hard*(1-un)+0.002*Dunk*un; float2 cd = (Uv-0.5)*2*ch+float2(0,ch*me);
	float3 c0 = float3(V_SCENE_COLOR(clamp(uv+cd,0.002,0.998)).r, V_SCENE_COLOR(uv).g, V_SCENE_COLOR(clamp(uv-cd,0.002,0.998)).b), fogc = Fog*0.53;
	if (wide > 0.02) { float3 bl = 0; [loop] for (int i=0;i<6;i++) { float a = i*1.047; bl += V_SCENE_COLOR(clamp(uv+float2(cos(a),sin(a))*0.006/as_,0.002,0.998)); } c0 = lerp(c0, bl/6, wide); }
	if (un > 0)
	{
		float3 ray = V_SCENE_RAY(uv); float dist = length(ray); float3 rd = ray/max(dist,1); if (rd.z > 0.001) dist = min(dist, (max(H,0)+3)/rd.z); // up to whatever is there, or up to the surface
		if (Shafts > 0.001) // light shafts coming down from the surface
		{
			float L = min(dist,2000), j0 = frac(52.9829189*frac(dot(Pixel,float2(0.06711056,0.00583715))+0.61803*Frame)), acc = 0;
			[loop] for (int i=0;i<12;i++) { float u = (i+j0)/12, x = L*u*u; float3 w = Cam+rd*x; float dp = H-rd.z*x; if (dp < 0) break; float2 s0 = (w.xy-dp*Sun)*0.0027; s0 += 0.5*float2(sin(s0.y*0.83+T*0.21),cos(s0.x*0.71-T*0.17)); acc += smoothstep(0.50,0.74,0.62*VNoise(Tn,Sn,s0+float2(T*0.10,3))+0.38*VNoise(Tn,Sn,s0*2.35+float2(9,-T*0.15)))*exp(-dp/1500)*exp(-x*0.0009)*2*u/12*L; }
			c0 += Fog*float3(3.2,1.25,1.0)*acc*0.014*Shafts*un*(0.45+0.9*pow(saturate(dot(rd,normalize(float3(-Sun,1)))),3))*0.06;
		}
		float up = smoothstep(-1,1,rd.z); fogc = Fog*lerp(0.10,1.5,up*up+0.06); c0 = lerp(c0, lerp(c0,fogc,1-exp(-dist*Density*float3(1.25,0.92,0.95)))*Tint, un);
	}
	if (band > 0) { float lit = 0.5+0.5*n3; c0 = lerp(c0, fogc*(1.0+0.5*lit), 0.42*wide*step(s,0)+0.20*me); c0 += (fogc*1.8+0.05*c0)*exp(-pow((s+0.18)/0.14,2))*(0.35+0.65*lit); c0 *= 1-0.38*exp(-pow((s-0.35)/0.30,2)); } // the thick lip of the waterline
	c0 *= 1+glow; return max(lerp(c0, fogc*1.15, 0.6*Dunk*Dunk*un),0);
}
//@ end

//@ Bubbles
// Stateless burst: one mesh with many unit spheres stacked 4 units apart (the shader brings them back to the origin: z -= 4*round(z/4)); A and B are the random values stored in the UVs of each one.
// Returns the bubble centre relative to the burst (xyz) and its radius (w), in cm
float4 VBubble(float4 A, float2 B, float Age, float3 Velocity, float Spread, float Duration)
{
	float born = Duration*A.x*A.x, life = 1.2+2.2*A.y, t = Age-born; if (t < 0 || t > life) return 0;
	float big = pow(A.z,4), r = 0.18+0.33*A.w+1.7*big, th = B.x*6.2831853, l = Spread*sqrt(lerp(0.12,1,B.y)), up = 27+26*r+25*min(r*0.8,1), drag = (1-exp(-3.2*t))/3.2;
	float3 p = float3(l*cos(th), l*sin(th), lerp(-55,10,frac(A.x*7.7+B.y*3.1)));
	p += Velocity*(0.25+0.75*frac(A.y*5.3))*drag; p.z += up*(t-drag); float w = B.x*6.28+t*(7+1.2*r); p.xy += 5*float2(sin(w),cos(w*0.83))*min(t*2,1);
	return float4(p, r*smoothstep(0,0.12,t)*(1-smoothstep(life-0.4,life,t)));
}
//@ end

#endif
