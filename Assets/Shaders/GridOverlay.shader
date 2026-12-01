// Draws the playable map's overlay in world space (Anno style):
// - a thick dark border around the playable area, always;
// - grid lines only in a soft-edged circle around _GridFocus (what's being placed), when _GridFocus.z is 1;
// - filled cells: mouse cell, hovered/footprint rectangle, and an optional range circle.
// The mesh/UVs don't matter: any part of the surface that overlaps the grid draws it.
// _GridOrigin, _GridParams, _GridFocus, _HoverRect, _MouseCell, _HoverValid, _RangeRect and _RangeRadius are set per-renderer by GridView.
Shader "Puzzle/GridOverlay"
{
    Properties
    {
        _LineColor ("Line Color", Color) = (1, 1, 1, 0.6)
        _CellColor ("Cell Color", Color) = (0, 0, 0, 0)
        _HoverColor ("Hover Color", Color) = (1, 1, 1, 0.35)
        _MouseColor ("Mouse Color", Color) = (1, 0.9, 0.1, 0.6)
        _InvalidColor ("Invalid Color", Color) = (1, 0.2, 0.2, 0.45)
        _RangeColor ("Range Color", Color) = (0.35, 0.65, 1, 0.22)
        _LineWidth ("Line Width (fraction of cell)", Range(0.001, 0.25)) = 0.03
        _GridRadius ("Grid Radius While Placing (cells)", Float) = 6
        _GridFade ("Grid Fade Width (cells)", Float) = 2
        _BorderColor ("Map Border Color", Color) = (0.08, 0.08, 0.08, 0.9)
        _BorderWidth ("Map Border Width (cells)", Range(0, 1)) = 0.15

        [HideInInspector] _GridOrigin ("Grid Origin", Vector) = (0, 0, 0, 0)
        [HideInInspector] _GridParams ("Grid Params (width, height, cellSize)", Vector) = (10, 10, 1, 0)
        [HideInInspector] _GridFocus ("Grid Focus (x, y in cells, z = 1 to show lines)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _HoverRect ("Hover Rect (minX, minY, maxX, maxY)", Vector) = (-1, -1, -2, -2)
        [HideInInspector] _MouseCell ("Mouse Cell", Vector) = (-1, -1, 0, 0)
        [HideInInspector] _HoverValid ("Hover Valid", Float) = 1
        [HideInInspector] _RangeRect ("Range Footprint (minX, minY, maxX, maxY exclusive)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RangeRadius ("Range Radius (cells, < 0 = off)", Float) = -1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "GridOverlay"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _LineColor;
                half4 _CellColor;
                half4 _HoverColor;
                half4 _MouseColor;
                half4 _InvalidColor;
                half4 _RangeColor;
                float _LineWidth;
                float _GridRadius;
                float _GridFade;
                half4 _BorderColor;
                float _BorderWidth;
                float4 _GridFocus;
                float4 _GridOrigin;
                float4 _GridParams;
                float4 _HoverRect;
                float4 _MouseCell;
                float _HoverValid;
                float4 _RangeRect;
                float _RangeRadius;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 gridSize = _GridParams.xy;
                float cellSize = max(_GridParams.z, 0.0001);

                // Position in cell units: (0,0) is the bottom-left corner of cell (0,0).
                float2 g = (input.positionWS.xz - _GridOrigin.xz) / cellSize;

                // Nothing outside the grid (small margin keeps the outer border line whole).
                float margin = _LineWidth * 0.5;
                clip(g + margin);
                clip(gridSize + margin - g);

                // Distance (in cells) to the nearest grid line on each axis,
                // anti-aliased with screen-space derivatives so lines stay crisp at any zoom.
                float2 distToLine = abs(g - round(g));
                float2 aa = max(fwidth(g), 1e-5);
                float2 lines = 1.0 - smoothstep(_LineWidth * 0.5 - aa, _LineWidth * 0.5 + aa, distToLine);
                float lineMask = max(lines.x, lines.y);

                // Lines only around what's being placed, fading out toward the edge of the circle.
                float focusDistance = distance(g, _GridFocus.xy);
                float fade = 1.0 - smoothstep(_GridRadius - _GridFade, _GridRadius, focusDistance);
                lineMask *= fade * step(0.5, _GridFocus.z);

                // Map border: a thick band just inside the edge of the playable area, always drawn.
                float edgeDistance = min(min(g.x, g.y), min(gridSize.x - g.x, gridSize.y - g.y));
                float edgeAA = max(aa.x, aa.y);
                float borderMask = 1.0 - smoothstep(_BorderWidth - edgeAA, _BorderWidth + edgeAA, edgeDistance);

                // Cell fill priority: mouse cell > hovered rectangle > range circle > base color.
                // The hovered rectangle turns to the invalid color when _HoverValid is 0.
                float2 cell = floor(g);
                bool hovered = all(cell >= _HoverRect.xy) && all(cell <= _HoverRect.zw);
                bool inside = all(g >= 0.0) && all(g < gridSize);
                bool isMouse = all(cell == _MouseCell.xy);

                // Range: the cell's centre is within _RangeRadius of the footprint (same rule as GridMap.DistanceToFootprint).
                float2 center = cell + 0.5;
                float2 outside = max(max(_RangeRect.xy - center, 0.0), center - _RangeRect.zw);
                bool inRange = _RangeRadius >= 0.0 && length(outside) <= _RangeRadius;

                half4 hoverFill = _HoverValid > 0.5 ? _HoverColor : _InvalidColor;
                half4 fill = !inside ? _CellColor
                           : isMouse ? _MouseColor
                           : hovered ? hoverFill
                           : inRange ? _RangeColor
                           : _CellColor;

                half4 color = lerp(fill, _LineColor, lineMask);
                return lerp(color, _BorderColor, borderMask);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
