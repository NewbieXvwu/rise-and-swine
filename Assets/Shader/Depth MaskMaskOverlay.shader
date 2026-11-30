Shader "Depth Mask/MaskOverlay" {
	Properties {
		_Color ("Main Color", Vector) = (1,1,1,1)
		_MainTex ("Base (RGB) Trans (A)", 2D) = "white" {}
	}
	SubShader {
		LOD 100
		Tags { "IGNOREPROJECTOR" = "true" "QUEUE" = "Transparent" "RenderType" = "Transparent" }
		Pass {
			LOD 100
			Tags { "IGNOREPROJECTOR" = "true" "QUEUE" = "Transparent" "RenderType" = "Transparent" }
			Blend SrcAlpha OneMinusSrcAlpha, SrcAlpha OneMinusSrcAlpha
			ZWrite Off
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata {
                float4 vertex : POSITION;
                float2 texcoord : TEXCOORD0;
            };
            struct v2f {
                float4 vertex : SV_POSITION;
                float2 texcoord : TEXCOORD0;
				fixed4 color : COLOR;
            };
			float4 _MainTex_ST;
			fixed4 _Color;
            // This pass used to be the Built-in pipeline's per-vertex lit pass
            // (LightMode Vertex), which URP does not draw. It added the diffuse
            // light of up to eight vertex lights to an ambient term, but the
            // game has no Light components, so every one of those lights was
            // black and only the ambient term ever reached the screen. That
            // term is all the pass computes now, as an unlit pass.
            // The ambient term was glstate_lightmodel_ambient, which Built-in
            // set to half the scene's ambient colour (UNITY_LIGHTMODEL_AMBIENT
            // is twice it) and URP never sets. URP does set unity_AmbientSky
            // to the scene's ambient colour for every camera.
            v2f vert(appdata v)
            {
				half4 var4;
				var4.xyz = (_Color.xyz * (unity_AmbientSky.xyz * 0.5));
				var4.w = _Color.w;
				v2f o;
				o.vertex = UnityObjectToClipPos(v.vertex);
				o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
				o.color = clamp(var4, 0.0, 1.0);
				return o;
            }
			sampler2D _MainTex;
			fixed4 frag(v2f i) : SV_Target
			{
				fixed4 var = tex2D(_MainTex, i.texcoord);
				fixed4 var2;
				var2.xyz = (var * i.color * 2.0).xyz;
				var2.w = (var.w * i.color.w);
				return var2;
            }
			ENDCG
		}
	}
}