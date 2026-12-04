// Lit textured shader for the baked Sketchfab characters (Cyclops ally, Green Monster brute, Red Devil boss).
// Two-sided (thin cloth / loincloths stay visible from behind — the camera sees the ally's back).
// _Color multiplies everything (hit flashes, damage tint); GPU instancing + fog + shadows.
//
// LIMB RIG (models with no skeleton): when _RigOn = 1 the vertex function bends legs, arms and the upper body
// of the static mesh around hip / shoulder pivots (object space, model height = 1, faces +Z). Regions are found
// from the vertex position with soft borders; angles (radians, + = forward) come per renderer from
// ArmyStaticRig through a MaterialPropertyBlock. Same math is used in the shadow pass (addshadow).
Shader "ArmyRun/TexturedLit"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}     // flat by default: models without one look exactly as before
        _Glossiness ("Smoothness", Range(0,1)) = 0.25
        [Toggle] _RigOn ("Limb rig", Float) = 0
        _HipY ("Hip Y", Float) = 0.3
        _HipZ ("Hip Z", Float) = 0
        _ShoulderY ("Shoulder Y", Float) = 0.7
        _ShoulderZ ("Shoulder Z", Float) = 0
        _ArmInLo ("Arm inner |x| (low)", Float) = 0.2
        _ArmInHi ("Arm inner |x| (shoulder)", Float) = 0.2
        _ArmLoY ("Arm low Y", Float) = 0.2
        _ArmMinY ("Arm min Y", Float) = 0
        _LegL ("Leg L", Float) = 0
        _LegR ("Leg R", Float) = 0
        _ArmL ("Arm L", Float) = 0
        _ArmR ("Arm R", Float) = 0
        _Spine ("Spine lean", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        Cull Off

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma multi_compile_instancing
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _BumpMap;
        struct Input { float2 uv_MainTex; };

        half _Glossiness;
        float _RigOn, _HipY, _HipZ, _ShoulderY, _ShoulderZ, _ArmInLo, _ArmInHi, _ArmLoY, _ArmMinY;
        float _LegL, _LegR, _ArmL, _ArmR, _Spine;

        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
        UNITY_INSTANCING_BUFFER_END(Props)

        // rotate about the X axis through (py, pz): positive a swings the part BELOW the pivot forward (+Z)
        float3 RotX(float3 p, float py, float pz, float a)
        {
            float c = cos(a), s = sin(a);
            float dy = p.y - py, dz = p.z - pz;
            return float3(p.x, py + dy * c + dz * s, pz - dy * s + dz * c);
        }
        float3 RotN(float3 n, float a)
        {
            float c = cos(a), s = sin(a);
            return float3(n.x, n.y * c + n.z * s, -n.y * s + n.z * c);
        }

        void vert(inout appdata_full v)
        {
            if (_RigOn < 0.5) return;
            float3 p = v.vertex.xyz;
            float3 n = v.normal;
            float ax = abs(p.x);
            bool right = p.x > 0;

            float armIn = lerp(_ArmInLo, _ArmInHi, smoothstep(_ArmLoY, _ShoulderY, p.y));
            float armW = smoothstep(armIn - 0.012, armIn + 0.012, ax)
                       * smoothstep(_ArmMinY - 0.02, _ArmMinY + 0.02, p.y)
                       * (1 - smoothstep(_ShoulderY + 0.02, _ShoulderY + 0.09, p.y));
            float legW = (1 - smoothstep(_HipY - 0.045, _HipY + 0.045, p.y)) * (1 - armW) * smoothstep(0.004, 0.035, ax);
            float spW = smoothstep(_HipY - 0.02, _HipY + 0.12, p.y);

            float arm = right ? _ArmR : _ArmL;
            float leg = right ? _LegR : _LegL;
            p = lerp(p, RotX(p, _ShoulderY, _ShoulderZ, arm), armW);   n = lerp(n, RotN(n, arm), armW);
            p = lerp(p, RotX(p, _HipY, _HipZ, leg), legW);             n = lerp(n, RotN(n, leg), legW);
            p = lerp(p, RotX(p, _HipY, _HipZ, -_Spine), spW);          n = lerp(n, RotN(n, -_Spine), spW);   // top leans forward
            v.vertex.xyz = p;
            v.normal = normalize(n);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
            o.Albedo = tex2D(_MainTex, IN.uv_MainTex).rgb * tint.rgb;
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));   // Meshy normal maps share the albedo UVs
            o.Smoothness = _Glossiness;
            o.Metallic = 0;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
