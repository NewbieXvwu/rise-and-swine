// High-quality texture magnification for the 2D sprite shaders.
//
// RS_SAMPLE(tex, uv) samples `tex` with Catmull-Rom bicubic filtering when the
// global keyword RS_BICUBIC is enabled (DesktopGraphicsPipeline toggles it from
// the "Bicubic sprite filtering" option) and the texture is being magnified;
// otherwise it is a plain tex2D. Requires `float4 <tex>_TexelSize`.
//
// Why Catmull-Rom rather than the classic 4-tap B-spline: the B-spline kernel is
// not interpolating, so even at 1:1 it blurs the art; Catmull-Rom reproduces the
// texels exactly at 1:1 and keeps edges crisper when the 2048 px atlases are
// stretched across a Retina display. It is evaluated with 9 bilinear taps (the
// usual separable trick: the two middle weights of each axis are merged into one
// bilinear fetch, which is valid because both are positive).
#ifndef RS_BICUBIC_INCLUDED
#define RS_BICUBIC_INCLUDED

float4 RS_SampleCatmullRom(sampler2D tex, float2 uv, float4 texelSize)
{
	float2 samplePos = uv * texelSize.zw;
	float2 texPos1 = floor(samplePos - 0.5) + 0.5;
	float2 f = samplePos - texPos1;

	// Catmull-Rom weights.
	float2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f));
	float2 w1 = 1.0 + f * f * (-2.5 + 1.5 * f);
	float2 w2 = f * (0.5 + f * (2.0 - 1.5 * f));
	float2 w3 = f * f * (-0.5 + 0.5 * f);

	float2 w12 = w1 + w2;
	float2 offset12 = w2 / w12;

	float2 texPos0 = (texPos1 - 1.0) * texelSize.xy;
	float2 texPos3 = (texPos1 + 2.0) * texelSize.xy;
	float2 texPos12 = (texPos1 + offset12) * texelSize.xy;

	float4 result = 0.0;
	result += tex2Dlod(tex, float4(texPos0.x,  texPos0.y,  0.0, 0.0)) * (w0.x  * w0.y);
	result += tex2Dlod(tex, float4(texPos12.x, texPos0.y,  0.0, 0.0)) * (w12.x * w0.y);
	result += tex2Dlod(tex, float4(texPos3.x,  texPos0.y,  0.0, 0.0)) * (w3.x  * w0.y);
	result += tex2Dlod(tex, float4(texPos0.x,  texPos12.y, 0.0, 0.0)) * (w0.x  * w12.y);
	result += tex2Dlod(tex, float4(texPos12.x, texPos12.y, 0.0, 0.0)) * (w12.x * w12.y);
	result += tex2Dlod(tex, float4(texPos3.x,  texPos12.y, 0.0, 0.0)) * (w3.x  * w12.y);
	result += tex2Dlod(tex, float4(texPos0.x,  texPos3.y,  0.0, 0.0)) * (w0.x  * w3.y);
	result += tex2Dlod(tex, float4(texPos12.x, texPos3.y,  0.0, 0.0)) * (w12.x * w3.y);
	result += tex2Dlod(tex, float4(texPos3.x,  texPos3.y,  0.0, 0.0)) * (w3.x  * w3.y);
	// The negative lobes can overshoot; keep colour and alpha in range.
	return saturate(result);
}

// One return statement: an early return from inside the dynamic branch made
// the compiler warn about a potentially uninitialized result.
float4 RS_SampleMagnified(sampler2D tex, float2 uv, float4 texelSize)
{
	float4 result;
#if defined(RS_BICUBIC)
	float2 dx = ddx(uv);
	float2 dy = ddy(uv);
	// Texels covered by one screen pixel; below 1 the texture is magnified.
	float2 footprint = max(abs(dx), abs(dy)) * texelSize.zw;
	UNITY_BRANCH
	if (max(footprint.x, footprint.y) < 1.0)
	{
		result = RS_SampleCatmullRom(tex, uv, texelSize);
	}
	else
	{
		// Minified: regular (mipmapped where available) filtering.
		result = tex2Dgrad(tex, uv, dx, dy);
	}
#else
	result = tex2D(tex, uv);
#endif
	return result;
}

#define RS_SAMPLE(tex, uv) RS_SampleMagnified(tex, uv, tex##_TexelSize)

#endif
