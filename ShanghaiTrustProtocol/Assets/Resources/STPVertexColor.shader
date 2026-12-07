// Opaque, unlit, vertex-coloured, double-sided (3D buildings and signal poles: face shading is baked into the vertex colours
// by Buildings3D, so no lights are needed). Writes depth so buildings hide each other and the ground behind them.
// In Resources/ so player builds include it (found with Shader.Find("STP/VertexColorOpaque")).
Shader "STP/VertexColorOpaque"
{
    Properties { _Color ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off ZWrite On ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; UNITY_FOG_COORDS(0) };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color * _Color; UNITY_TRANSFER_FOG(o, o.pos); return o; }
            fixed4 frag (v2f i) : SV_Target { fixed4 c = i.color; c.a = 1; UNITY_APPLY_FOG(unity_FogColor, c); return c; }
            ENDCG
        }
    }
}
