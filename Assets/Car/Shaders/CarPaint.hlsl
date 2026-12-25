#ifndef CAR_PAINT_INCLUDED
#define CAR_PAINT_INCLUDED

// The layers of a car paint that lie under the clear coat of HDRP Lit: the colour, which grows deeper toward the edges or turns into
// a second one, metal flakes, and the orange peel of the lacquer. All of it is worked out from the position on the object, in millimetres, so a mesh needs
// neither UVs nor textures nor tangents, and the paint looks the same on any car at any import scale.
// There are no screen derivatives: the same code runs in rasterization, in ray tracing and in path tracing.

// Three random numbers, 0 to 1, for a cell of the lattice.
float3 CarPaintRandom(int3 cell)
{
    uint3 v = uint3(cell) * 1664525u + 1013904223u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    v ^= v >> 16u;
    v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
    return float3(v & 0xffffu) * (1.0 / 65535.0);
}

// The nearest point of a body-centred lattice: it cuts any surface into small irregular facets for the price of two candidates.
int3 CarPaintFlake(float3 p)
{
    float3 a = round(p), b = floor(p) + 0.5;
    float3 da = p - a, db = p - b;
    return int3((dot(da, da) < dot(db, db) ? a : b) * 2.0);
}

// A smooth random tilt, the waves of a lacquer that has run a little.
float3 CarPaintWaves(float3 p)
{
    float3 a = sin(p + 1.7 * sin(p.yzx * 1.31 + float3(1.2, 3.4, 5.6)));
    float3 b = sin(p.zxy * 1.93 + 1.3 * sin(p.xyz * 1.57 + float3(2.1, 0.3, 4.2)));
    return (a + b) * 0.5;
}

// How much of a detail of this size a pixel still resolves: 1 close by, 0 where several of them share a pixel. It keeps the paint from shimmering.
float CarPaintDetail(float size, float distance)
{
    float pixel = distance * 2000.0 / (abs(UNITY_MATRIX_P._m11) * _ScreenSize.y);     // millimetres
    return saturate(size / pixel - 0.5);
}

// Two colours mixed the way the eye does it: half way between orange and blue lies a calm grey, not a violet.
float3 CarPaintMix(float3 from, float3 to, float share)
{
    const float3x3 cones = { 0.41222147, 0.53633254, 0.05144599, 0.21190350, 0.68069955, 0.10739696, 0.08830246, 0.28171884, 0.62997870 };
    const float3x3 light = { 4.07674166, -3.30771159, 0.23096993, -1.26843800, 2.60975740, -0.34131940, -0.00419609, -0.70341861, 1.70761470 };
    float3 mixed = lerp(pow(max(mul(cones, from), 0.0), 1.0 / 3.0), pow(max(mul(cones, to), 0.0), 1.0 / 3.0), share);
    return max(mul(light, mixed * mixed * mixed), 0.0);
}

void CarPaint_float(float3 PositionOS, float3 Scale, float3 PositionRWS, float3 NormalWS, float3 ViewWS,
    float3 Colour, float Metallic, float Coat, float EdgeDepth, float3 SecondColour, float Second, float EdgeWidth,
    float3 FlakeColour, float Flakes, float FlakeSize, float Peel, float PeelSize,
    float3 NextColour, float3 NextFlakeColour, float NextFlakes, float4 ChangeFront, float ChangeSoft,
    out float3 BaseColour, out float3 Normal, out float BaseMetallic)
{
    float3 position = PositionOS * Scale * 1000.0;
    float3 view = SafeNormalize(ViewWS);
    float distance = length(PositionRWS);
    Normal = SafeNormalize(NormalWS);

    // The car changes its paint: the new one comes in along the car over a front some metres wide, and there is no edge to see.
    if (ChangeSoft > 0.0)
    {
        float next = smoothstep(0.0, 1.0, saturate(0.5 - (dot(GetAbsolutePositionWS(PositionRWS), ChangeFront.xyz) + ChangeFront.w) / ChangeSoft));
        Colour = CarPaintMix(Colour, NextColour, next);
        FlakeColour = CarPaintMix(FlakeColour, NextFlakeColour, next);
        Flakes = lerp(Flakes, NextFlakes, next);
    }

    BaseColour = Colour;
    BaseMetallic = Metallic;
    float facing = saturate(dot(Normal, view));
    float edge = pow(1.0 - facing, EdgeWidth);

    // Light that leaves at a slant has gone a longer way through the pigment, so the colour deepens by itself, whatever it is.
    BaseColour = pow(max(BaseColour, 0.0001), 1.0 + EdgeDepth * edge);

#if defined(_FLAKES)
    // Every flake is a small mirror, tilted at random: it shines when it faces the eye. Far away its share is the average one.
    float3 tilt = CarPaintRandom(CarPaintFlake(position / FlakeSize)) - 0.5;
    float average = 0.22 * facing * facing;
    float flake = pow(saturate(dot(SafeNormalize(Normal + 1.4 * tilt), view)), 24.0);
    float shine = Flakes * lerp(average, flake, CarPaintDetail(FlakeSize, distance));
    BaseColour = lerp(BaseColour, FlakeColour, shine);
    BaseMetallic = lerp(BaseMetallic, 1.0, shine);
#endif

    BaseColour = lerp(BaseColour, SecondColour, Second * edge);

#if !defined(SHADERPASS) || (SHADERPASS != SHADERPASS_PATH_TRACING)
    // Under an area lamp the rasterizer takes the lacquer's reflection at the eye's angle out of the colour below; the path tracer
    // takes the one half way to the lamp, which is next to nothing. Give it back, so that real time shows the paint of the stills.
    BaseColour = min(BaseColour / (1.0 - Coat * (0.04 + 0.96 * pow(1.0 - facing, 5.0))), 1.0);
#endif

#if defined(_ORANGE_PEEL)
    float3 waves = CarPaintWaves(position * (6.2832 / PeelSize)) * CarPaintDetail(PeelSize, distance);
    Normal = SafeNormalize(Normal + 0.02 * Peel * (waves - Normal * dot(waves, Normal)));
#endif
}

#endif
