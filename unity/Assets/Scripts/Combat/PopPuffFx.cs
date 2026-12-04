using UnityEngine;

namespace MobControl.Combat
{
    /// <summary>
    /// Mob-Control-style kill "pop": a soft white puff that swells and fades, plus a handful of chunky
    /// coloured blobs that burst out and fall. Two shared particle systems serve every kill in the game,
    /// Emit() is allocation-free (cached EmitParams) and capped per frame, so mowing a whole horde stays
    /// cheap on phones.
    /// </summary>
    public static class PopPuffFx
    {
        public static readonly Color ZombieGreen = new Color(0.52f, 0.86f, 0.30f, 1f);
        public static readonly Color BruteGreen = new Color(0.30f, 0.66f, 0.22f, 1f);
        public static readonly Color AllyBlue = new Color(0.30f, 0.66f, 1.00f, 1f);

        private const int MAX_POPS_PER_FRAME = 20;

        private static ParticleSystem s_puff, s_chunks;
        private static ParticleSystem.EmitParams s_ep;
        private static Material s_mat;
        private static int s_frame = -1, s_framePops;

        public static void Emit(Vector3 at, Color color, float scale = 1f)
        {
            if (s_frame != Time.frameCount) { s_frame = Time.frameCount; s_framePops = 0; }
            if (++s_framePops > MAX_POPS_PER_FRAME) return;
            if (s_puff == null && !Build()) return;

            // puff: one soft white-ish burst that swells (size over lifetime) and fades
            s_ep = default;
            s_ep.position = at;
            s_ep.startSize = Random.Range(0.75f, 0.95f) * scale;
            s_ep.startLifetime = 0.24f;
            s_ep.startColor = Color.Lerp(Color.white, color, 0.25f);
            s_puff.Emit(s_ep, 1);

            // chunks: thrown outward and up, fall with gravity
            int n = scale > 1.5f ? 10 : 6;
            for (int i = 0; i < n; i++)
            {
                float a = (i / (float)n) * Mathf.PI * 2f + Random.Range(-0.4f, 0.4f);
                float sp = Random.Range(2.2f, 3.8f) * Mathf.Sqrt(scale);
                s_ep = default;
                s_ep.position = at;
                s_ep.velocity = new Vector3(Mathf.Cos(a) * sp, Random.Range(2.8f, 4.6f) * Mathf.Sqrt(scale), Mathf.Sin(a) * sp);
                s_ep.startSize = Random.Range(0.16f, 0.26f) * scale;
                s_ep.startLifetime = Random.Range(0.35f, 0.5f);
                s_ep.startColor = i % 3 == 0 ? Color.Lerp(color, Color.white, 0.35f) : color;
                s_chunks.Emit(s_ep, 1);
            }
        }

        private static bool Build()
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) return false;
            if (s_mat == null)
                s_mat = new Material(shader) { name = "M_PopPuff", mainTexture = MobControl.Level.Level2Arena.SoftDot };
            s_puff = Make("PopPuff_Puff", 160, false);
            s_chunks = Make("PopPuff_Chunks", 640, true);
            return s_puff != null && s_chunks != null;
        }

        private static ParticleSystem Make(string name, int max, bool chunks)
        {
            var go = new GameObject(name);
            Object.DontDestroyOnLoad(go);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = chunks ? 1.6f : 0f;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;

            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      chunks
                        ? new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) }
                        : new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = chunks
                ? new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1.2f), new Keyframe(0.7f, 0.9f), new Keyframe(1f, 0f)))
                : new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.35f, 1.25f), new Keyframe(1f, 1.6f)));

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = s_mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }
    }
}
