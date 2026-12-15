// 世界坐标网格材质（类似 UE 的 WorldGridMaterial），用来一眼看出物体尺寸。
// - 网格按世界坐标铺，不受物体缩放影响：每 1 米一条粗线，每 10 厘米一条细线
// - 按法线做三向投影，地面、墙面、斜坡都有网格
// - 只算主光源的漫反射 + 阴影 + 环境光，够灰盒用
// - URP 和内置管线各一个 SubShader，网格计算共用 WorldGridCommon.hlsl。URP 的 SubShader 用 PackageRequirements，
//   没装 URP 的工程不编译它（否则找不到 URP 的 include 会报错）
Shader "Universal3C/WorldGrid"
{
    Properties
    {
        _BaseColor ("底色", Color) = (0.5, 0.5, 0.5, 1)
        _LineColor ("线条颜色", Color) = (0.25, 0.25, 0.25, 1)
        _MajorSize ("大格尺寸（米）", Float) = 1.0
        _MinorSize ("小格尺寸（米）", Float) = 0.1
        _MajorWidth ("大格线宽（米）", Float) = 0.02
        _MinorWidth ("小格线宽（米）", Float) = 0.005
        _MinorStrength ("小格线强度", Range(0, 1)) = 0.35
    }

    // URP
    SubShader
    {
        PackageRequirements { "com.unity.render-pipelines.universal" }
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _LineColor;
                float _MajorSize;
                float _MinorSize;
                float _MajorWidth;
                float _MinorWidth;
                half _MinorStrength;
            CBUFFER_END

            #include "WorldGridCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                half3 albedo = WorldGridAlbedo(i.positionWS, n);

                // 主光源漫反射 + 阴影 + 球谐环境光
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ndl = saturate(dot(n, mainLight.direction));
                half3 color = albedo * mainLight.color * (ndl * mainLight.shadowAttenuation * mainLight.distanceAttenuation);
                color += albedo * SampleSH(n);

                color = MixFog(color, i.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        // 投影、深度预渲染直接借用 URP Lit 的 pass
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }

    // 内置管线：只画主方向光（ForwardBase），投影由 Fallback 的 ShadowCaster 负责
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardBase"
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma multi_compile_fog

            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            half4 _BaseColor;
            half4 _LineColor;
            float _MajorSize;
            float _MinorSize;
            float _MajorWidth;
            float _MinorWidth;
            half _MinorStrength;

            #include "WorldGridCommon.hlsl"

            struct v2f
            {
                float4 pos : SV_POSITION;   // 阴影宏要求叫 pos
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                SHADOW_COORDS(2)
                UNITY_FOG_COORDS(3)
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.positionWS = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.normalWS = UnityObjectToWorldNormal(v.normal);
                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                half3 albedo = WorldGridAlbedo(i.positionWS, n);

                // 主光源漫反射 + 阴影 + 球谐环境光
                half ndl = saturate(dot(n, _WorldSpaceLightPos0.xyz));
                half3 color = albedo * _LightColor0.rgb * (ndl * SHADOW_ATTENUATION(i));
                color += albedo * ShadeSH9(half4(n, 1.0));

                UNITY_APPLY_FOG(i.fogCoord, color);
                return half4(color, 1.0);
            }
            ENDCG
        }
    }

    Fallback "Legacy Shaders/VertexLit"
}
