// The lines the game's tools draw on the map, in the simplest form. The game's own shader reads how far away the land is. This one
// knows the shape of the land in City.cs. The order of the passes and the names are the game's.
Shader "Bench/Lines" {
  Properties { _Color ("Color", Vector) = (1,1,1,1) _MainTex ("Texture", 2D) = "white" {} }
  CGINCLUDE
    #pragma target 3.0
    #pragma vertex vert
    #pragma fragment frag
    #include "UnityCG.cginc"
    float4 _Color;
    struct f { float4 pos : SV_POSITION; float3 world : TEXCOORD0; };
    f vert (float4 v : POSITION) { f o; o.world = mul(unity_ObjectToWorld, v).xyz; o.pos = mul(UNITY_MATRIX_VP, float4(o.world, 1)); return o; }
    float land (float2 p) { return 60 + max(0, p.y - 256) * 0.1; }
    float3 seen (f i) {
      float3 d = normalize(i.world - _WorldSpaceCameraPos), p = _WorldSpaceCameraPos;
      for (int n = 0; n < 8; n++) p += d * ((land(p.xz) - p.y) / d.y);
      return p;
    }
    // A line without a width is as thin at any distance.
    float thin (float3 p) { return distance(p, _WorldSpaceCameraPos) * 0.0011; }
    float4 shade (float outside) { return float4(_Color.rgb, 0.6 * _Color.a * saturate(0.5 - outside / max(fwidth(outside), 0.0001))); }
    float toline (float2 p, float2 a, float2 b) { float2 ab = b - a; return length(p - a - ab * saturate(dot(p - a, ab) / max(dot(ab, ab), 0.0001))); }
  ENDCG
  SubShader { Cull Back ZWrite Off ZTest Always Blend SrcAlpha OneMinusSrcAlpha
    Pass { CGPROGRAM
      float4 _CornersAC, _CornersBD;
      float side (float2 p, float2 a, float2 b) { float2 ab = normalize(b - a); return (p.x - a.x) * ab.y - (p.y - a.y) * ab.x; }
      float4 frag (f i) : SV_Target {
        float2 p = seen(i).xz, a = _CornersAC.xy, b = _CornersBD.xy, c = _CornersAC.zw, d = _CornersBD.zw;
        float s = max(max(side(p, a, b), side(p, b, c)), max(side(p, c, d), side(p, d, a))), r = max(max(-side(p, a, b), -side(p, b, c)), max(-side(p, c, d), -side(p, d, a)));
        return shade(min(s, r));
      }
      ENDCG }
    Pass { CGPROGRAM
      float4 _CenterPos;
      float4 frag (f i) : SV_Target { return shade(distance(seen(i).xz, _CenterPos.xy) - _CenterPos.w); }
      ENDCG }
    Pass { CGPROGRAM
      float4 _Start01, _End01, _Size;
      float4 frag (f i) : SV_Target {
        float3 p = seen(i);
        float d = min(toline(p.xz, _Start01.xy, _End01.xy), toline(p.xz, _Start01.zw, _End01.zw));
        float4 c = shade(d - max(_Size.x, thin(p)));
        if (_Size.z > 0) c.a *= step(0.5, frac(dot(p.xz - _Start01.xy, normalize(_End01.xy - _Start01.xy)) / (2 * _Size.y)));
        return c;
      }
      ENDCG }
    Pass { CGPROGRAM
      float4 _PointX, _PointZ;
      float _Size;
      float2 on (float t) { float u = 1 - t; float4 w = float4(u * u * u, 3 * u * u * t, 3 * u * t * t, t * t * t); return float2(dot(w, _PointX), dot(w, _PointZ)); }
      float4 frag (f i) : SV_Target {
        float3 p = seen(i);
        float d = 100000;
        float2 last = on(0);
        for (int n = 1; n <= 24; n++) { float2 next = on(n / 24.0); d = min(d, toline(p.xz, last, next)); last = next; }
        return shade(d - max(_Size, thin(p)));
      }
      ENDCG }
    Pass { CGPROGRAM
      float4 frag (f i) : SV_Target { return 0; }
      ENDCG }
  }
}
