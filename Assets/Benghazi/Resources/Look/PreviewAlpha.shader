// The set-up screen's picture of the man with nothing behind him (owner, 11 Dec 2026, the cinema-polish brief: "a
// transparent background, the city seen softly behind him"). The graded picture (HDR, ACES) cannot keep an alpha - the
// pipeline's HDR buffer is 32-bit, no alpha in it - so a second, plain camera draws him alone on alpha 0 and this takes
// the colour from the graded picture and how much of him is in each pixel from the plain one. CharacterPreview.
Shader "Hidden/Benghazi/PreviewAlpha"
{
    Properties { _MainTex ("Graded", 2D) = "black" {} _Mask ("Plain, alpha = him", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Mask;
            fixed4 frag(v2f_img i) : SV_Target
            {
                float a = saturate(tex2D(_Mask, i.uv).a);
                // Soft bottom feather so the boots/base blend seamlessly into the smoked glass frame (corners stay 0.0)
                float edgeY = smoothstep(0.0, 0.045, i.uv.y);
                float3 c = tex2D(_MainTex, i.uv).rgb;
                return float4(c, a * edgeY);
            }
            ENDCG
        }
    }
}
