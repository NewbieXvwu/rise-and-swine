// Desktop presentation passes used by DesktopGraphicsPipeline.cs.
//
// Pass 0: 4-tap box downsample for the supersampled (SSAA) frame. Each bilinear
//         tap sits a quarter of a destination pixel off-centre, so the four taps
//         together average the full footprint of the destination pixel for any
//         scale up to 2x (exactly a 4x4 box at 2x). No history, no temporal blur.
// Pass 1: AMD FidelityFX Super Resolution 1.0 RCAS (Robust Contrast Adaptive
//         Sharpening), RCAS only: no EASU, no scaling.
//
// The RCAS code below is a line-by-line port of FsrRcasF() (32-bit, non-packed
// path, FSR_RCAS_DENOISE and FSR_RCAS_PASSTHROUGH_ALPHA not defined) and of the
// helpers it uses, from AMD's official FidelityFX FSR 1.0 sources:
//   https://github.com/GPUOpen-Effects/FidelityFX-FSR/blob/a21ffb8f6c13233ba336352bdff293894c706575/ffx-fsr/ffx_fsr1.h
//   https://github.com/GPUOpen-Effects/FidelityFX-FSR/blob/a21ffb8f6c13233ba336352bdff293894c706575/ffx-fsr/ffx_a.h
// The constant (FsrRcasCon: con.x = exp2(-sharpness)) is computed on the CPU in
// DesktopGraphicsPipeline.cs and passed in as _RS_RcasCon.
//
// Portions: Copyright (c) 2021 Advanced Micro Devices, Inc. All rights reserved.
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.
Shader "Hidden/RiseAndSwine/DesktopPost" {
	Properties {
		_MainTex ("Source", 2D) = "black" {}
	}
	SubShader {
		Cull Off
		ZWrite Off
		ZTest Always

		// Pass 0: SSAA resolve (4-tap box downsample).
		Pass {
			CGPROGRAM
			#pragma vertex vert_img
			#pragma fragment frag
			#include "UnityCG.cginc"

			sampler2D _MainTex;
			// xy: a quarter of a destination pixel, in source UV units.
			float4 _RS_DownsampleOffset;

			fixed4 frag(v2f_img i) : SV_Target
			{
				float2 o = _RS_DownsampleOffset.xy;
				fixed4 c = tex2D(_MainTex, i.uv + float2(-o.x, -o.y));
				c += tex2D(_MainTex, i.uv + float2( o.x, -o.y));
				c += tex2D(_MainTex, i.uv + float2(-o.x,  o.y));
				c += tex2D(_MainTex, i.uv + float2( o.x,  o.y));
				c *= 0.25;
				c.a = 1.0;
				return c;
			}
			ENDCG
		}

		// Pass 1: FSR 1.0 RCAS.
		Pass {
			CGPROGRAM
			#pragma vertex vert_img
			#pragma fragment frag
			// asuint/asfloat (APrxMedRcpF1) need shader model 3.5+.
			#pragma target 3.5
			#include "UnityCG.cginc"

			sampler2D _MainTex;
			float4 _MainTex_TexelSize;
			// con.x from FsrRcasCon(): exp2(-sharpness in stops).
			float _RS_RcasCon;

			// This is set at the limit of providing unnatural results for sharpening.
			#define FSR_RCAS_LIMIT (0.25 - (1.0 / 16.0))

			// ffx_a.h helpers (HLSL/GLSL 32-bit versions).
			float AMin3F1(float x, float y, float z) { return min(x, min(y, z)); }
			float AMax3F1(float x, float y, float z) { return max(x, max(y, z)); }
			// ARcpF1: "Limiters, these need to be high precision RCPs" -> exact 1/x.
			float ARcpF1(float x) { return 1.0 / x; }
			float ASatF1(float x) { return saturate(x); }
			// Medium precision reciprocal approximation, as in ffx_a.h.
			float APrxMedRcpF1(float a)
			{
				float b = asfloat(0x7ef19fffu - asuint(a));
				return b * (-b * a + 2.0);
			}

			// FsrRcasLoadF(): the source has point filtering and the same size as
			// the destination, so this is an exact texel fetch (clamped at edges).
			float4 FsrRcasLoadF(int2 p)
			{
				float2 uv = (float2(p) + 0.5) * _MainTex_TexelSize.xy;
				return tex2Dlod(_MainTex, float4(uv, 0.0, 0.0));
			}

			// No input colour conversion (FsrRcasInputF is a no-op).
			void FsrRcasInputF(inout float r, inout float g, inout float b) { }

			void FsrRcasF(out float pixR, out float pixG, out float pixB, uint2 ip, float conX)
			{
				// Algorithm uses minimal 3x3 pixel neighborhood.
				//    b
				//  d e f
				//    h
				int2 sp = int2(ip);
				float3 b = FsrRcasLoadF(sp + int2( 0, -1)).rgb;
				float3 d = FsrRcasLoadF(sp + int2(-1,  0)).rgb;
				float3 e = FsrRcasLoadF(sp).rgb;
				float3 f = FsrRcasLoadF(sp + int2( 1,  0)).rgb;
				float3 h = FsrRcasLoadF(sp + int2( 0,  1)).rgb;
				// Rename (32-bit).
				float bR = b.r; float bG = b.g; float bB = b.b;
				float dR = d.r; float dG = d.g; float dB = d.b;
				float eR = e.r; float eG = e.g; float eB = e.b;
				float fR = f.r; float fG = f.g; float fB = f.b;
				float hR = h.r; float hG = h.g; float hB = h.b;
				// Run optional input transform.
				FsrRcasInputF(bR, bG, bB);
				FsrRcasInputF(dR, dG, dB);
				FsrRcasInputF(eR, eG, eB);
				FsrRcasInputF(fR, fG, fB);
				FsrRcasInputF(hR, hG, hB);
				// Luma times 2.
				float bL = bB * 0.5 + (bR * 0.5 + bG);
				float dL = dB * 0.5 + (dR * 0.5 + dG);
				float eL = eB * 0.5 + (eR * 0.5 + eG);
				float fL = fB * 0.5 + (fR * 0.5 + fG);
				float hL = hB * 0.5 + (hR * 0.5 + hG);
				// Noise detection (only used with FSR_RCAS_DENOISE, kept for parity).
				float nz = 0.25 * bL + 0.25 * dL + 0.25 * fL + 0.25 * hL - eL;
				nz = ASatF1(abs(nz) * APrxMedRcpF1(AMax3F1(AMax3F1(bL, dL, eL), fL, hL) - AMin3F1(AMin3F1(bL, dL, eL), fL, hL)));
				nz = -0.5 * nz + 1.0;
				// Min and max of ring.
				float mn4R = min(AMin3F1(bR, dR, fR), hR);
				float mn4G = min(AMin3F1(bG, dG, fG), hG);
				float mn4B = min(AMin3F1(bB, dB, fB), hB);
				float mx4R = max(AMax3F1(bR, dR, fR), hR);
				float mx4G = max(AMax3F1(bG, dG, fG), hG);
				float mx4B = max(AMax3F1(bB, dB, fB), hB);
				// Immediate constants for peak range.
				float2 peakC = float2(1.0, -1.0 * 4.0);
				// Limiters, these need to be high precision RCPs.
				float hitMinR = min(mn4R, eR) * ARcpF1(4.0 * mx4R);
				float hitMinG = min(mn4G, eG) * ARcpF1(4.0 * mx4G);
				float hitMinB = min(mn4B, eB) * ARcpF1(4.0 * mx4B);
				float hitMaxR = (peakC.x - max(mx4R, eR)) * ARcpF1(4.0 * mn4R + peakC.y);
				float hitMaxG = (peakC.x - max(mx4G, eG)) * ARcpF1(4.0 * mn4G + peakC.y);
				float hitMaxB = (peakC.x - max(mx4B, eB)) * ARcpF1(4.0 * mn4B + peakC.y);
				float lobeR = max(-hitMinR, hitMaxR);
				float lobeG = max(-hitMinG, hitMaxG);
				float lobeB = max(-hitMinB, hitMaxB);
				float lobe = max(-FSR_RCAS_LIMIT, min(AMax3F1(lobeR, lobeG, lobeB), 0.0)) * conX;
				// Resolve, which needs the medium precision rcp approximation to avoid visible tonality changes.
				float rcpL = APrxMedRcpF1(4.0 * lobe + 1.0);
				pixR = (lobe * bR + lobe * dR + lobe * hR + lobe * fR + eR) * rcpL;
				pixG = (lobe * bG + lobe * dG + lobe * hG + lobe * fG + eG) * rcpL;
				pixB = (lobe * bB + lobe * dB + lobe * hB + lobe * fB + eB) * rcpL;
			}

			fixed4 frag(v2f_img i) : SV_Target
			{
				uint2 ip = uint2(floor(i.uv * _MainTex_TexelSize.zw));
				float r, g, b;
				FsrRcasF(r, g, b, ip, _RS_RcasCon);
				return fixed4(r, g, b, 1.0);
			}
			ENDCG
		}
	}
	Fallback Off
}
