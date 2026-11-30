// Presentation pass used by RcasRendererFeature.cs: AMD FidelityFX Super
// Resolution 1.0 RCAS (Robust Contrast Adaptive Sharpening), RCAS only: no
// EASU, no scaling. It runs as a URP render graph pass, texture to texture of
// the same size, with the core Blit.hlsl full-screen triangle.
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
	SubShader {
		Tags { "RenderPipeline" = "UniversalPipeline" }
		Cull Off
		ZWrite Off
		ZTest Always

		// FSR 1.0 RCAS.
		Pass {
			Name "RCAS"
			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			// asuint/asfloat (APrxMedRcpF1) need shader model 3.5+.
			#pragma target 3.5
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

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

			// FsrRcasLoadF(): the source has the same size as the destination, so
			// this is an exact texel fetch, clamped at the edges as FSR's own
			// loads do instead of wrapping.
			float4 FsrRcasLoadF(int2 p)
			{
				uint width, height;
				_BlitTexture.GetDimensions(width, height);
				p = clamp(p, int2(0, 0), int2(width, height) - 1);
				return LOAD_TEXTURE2D_X(_BlitTexture, p);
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
				// Deviation from AMD: the denominators are kept away from zero.
				// A black ring (mx4 = 0) or a white one (mn4 = 1) gives 0 * inf
				// = NaN otherwise, and Metal's fast math does not let min/max
				// drop NaN. The numerator is 0 in exactly those cases, so the
				// result (0) matches the limit.
				float hitMinR = min(mn4R, eR) * ARcpF1(max(4.0 * mx4R, 1.0e-5));
				float hitMinG = min(mn4G, eG) * ARcpF1(max(4.0 * mx4G, 1.0e-5));
				float hitMinB = min(mn4B, eB) * ARcpF1(max(4.0 * mx4B, 1.0e-5));
				float hitMaxR = (peakC.x - max(mx4R, eR)) * ARcpF1(min(4.0 * mn4R + peakC.y, -1.0e-5));
				float hitMaxG = (peakC.x - max(mx4G, eG)) * ARcpF1(min(4.0 * mn4G + peakC.y, -1.0e-5));
				float hitMaxB = (peakC.x - max(mx4B, eB)) * ARcpF1(min(4.0 * mn4B + peakC.y, -1.0e-5));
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

			// The destination pixel is read at the same coordinates in the source:
			// both are render textures of one size and orientation, so the
			// mapping is exact and needs no flip on any graphics API. (RCAS is
			// symmetric between up and down anyway.)
			float4 Frag(Varyings input) : SV_Target
			{
				uint2 ip = uint2(input.positionCS.xy);
				float r, g, b;
				FsrRcasF(r, g, b, ip, _RS_RcasCon);
				return float4(r, g, b, 1.0);
			}
			ENDHLSL
		}
	}
	Fallback Off
}
