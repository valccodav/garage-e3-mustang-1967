// The fine dust that leaves the body when the car changes its colour at once. One mesh holds every speck as a triangle at its place on the body;
// the graphics card alone moves them, from one number: how long ago the paint has changed. Nothing is worked out on the processor, one draw call.
Shader "Car/PaintDust"
{
    Properties
    {
        _Size ("Speck, mm", Range(1, 30)) = 8.5
        _Life ("Life, seconds", Range(0.3, 5)) = 2.2
        _Speed ("Speed off the body, m/s", Range(0, 2)) = 0.6
        _Rise ("Rise, m/s", Range(-1, 1)) = 0.12
        _Swirl ("Swirl, m", Range(0, 0.5)) = 0.08
        _Strength ("Strength", Range(0, 1)) = 0.85
        _Light ("Light on the dust", Range(0.2, 4)) = 1.05
        [HideInInspector] _Colour ("Colour", Color) = (1, 1, 1, 1)
        [HideInInspector] _Age ("Age, seconds", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "HDUnlitShader" "Queue" = "Transparent" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha, Zero OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Size, _Life, _Speed, _Rise, _Swirl, _Strength, _Light, _Age;
                float4 _Colour;
            CBUFFER_END

            struct Speck { float3 position : POSITION; float3 normal : NORMAL; float4 chance : COLOR; uint id : SV_VertexID; };
            struct Dot { float4 position : SV_POSITION; float4 colour : COLOR; float2 place : TEXCOORD0; };

            Dot Vertex(Speck s)
            {
                // every speck lives its own while; a third of them start a moment later, so the body is not left all at once
                float life = _Life * lerp(0.45, 1.0, s.chance.x), age = _Age - 0.25 * saturate(s.chance.w * 3.0 - 2.0), t = saturate(age / life);
                float3 normal = TransformObjectToWorldNormal(s.normal), at = TransformObjectToWorld(s.position);

                // off the body quickly, then slower and slower, as dust does in the air
                float way = _Speed * lerp(0.25, 1.0, s.chance.y * s.chance.y) * (1.0 - exp(-2.2 * age)) / 2.2;
                float3 wave = GetAbsolutePositionWS(at) * 5.0 + s.chance.xyz * 2.0;
                at += normal * (0.004 + way) + float3(0.0, _Rise * age * s.chance.z, 0.0);
                at += _Swirl * t * float3(sin(wave.y + age * 2.1), 0.6 * sin(wave.z + age * 1.7), sin(wave.x + age * 1.9));

                // a round dot that faces the camera; what would be smaller than a pixel is drawn a pixel wide and fainter
                Dot d;
                d.place = float2(int(s.id % 3) - 1, s.id % 3 == 1 ? 2.0 : -1.0) * float2(1.7320508, 1.0);
                d.position = TransformWorldToHClip(at);
                float radius = 0.0005 * _Size * lerp(0.5, 1.5, s.chance.z * s.chance.z) * (1.0 - 0.5 * t), pixels = radius * abs(UNITY_MATRIX_P._m11) / d.position.w * _ScreenSize.y * 0.5, drawn = max(pixels, 0.8);
                d.position.xy += d.place * radius * (drawn / pixels) * float2(UNITY_MATRIX_P._m00, UNITY_MATRIX_P._m11);

                float seen = age > 0.0 ? smoothstep(0.0, 0.05, age) * (1.0 - smoothstep(0.25, 1.0, t)) : 0.0;
                d.colour = float4(_Colour.rgb * _Light * lerp(0.55, 1.15, saturate(0.5 + 0.5 * normal.y)) * lerp(0.75, 1.25, s.chance.w), _Strength * seen * (pixels / drawn) * (pixels / drawn));
                if (seen <= 0.0) d.position = float4(0.0, 0.0, -1.0, 1.0);
                return d;
            }

            float4 Fragment(Dot d) : SV_Target
            {
                return float4(d.colour.rgb, d.colour.a * smoothstep(1.0, 0.1, dot(d.place, d.place)));
            }
            ENDHLSL
        }
    }
}
