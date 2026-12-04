using UnityEngine;

namespace MobControl.Combat
{
    /// <summary>
    /// Bullet hit effect (user: bullets looked like a flame that just reaches the enemy and it dies — no "hit").
    /// One shared spark particle system + one flash system for every bullet: each hit emits a bright white-orange flash
    /// and a few short sparks flying back off the target. Emit() is allocation-free (cached EmitParams), so dozens of
    /// hits a second cost almost nothing on phones.
    /// </summary>
    public static class BulletImpactFx
    {
        private static ParticleSystem s_sparks, s_flash;
        private static ParticleSystem.EmitParams s_ep;
        private static Material s_mat;

        public static void Emit(Vector3 at)
        {
            if (s_sparks == null && !Build()) return;
            // flash: one quick soft burst at the hit point
            s_ep = default;
            s_ep.position = at;
            s_ep.startSize = Random.Range(0.45f, 0.6f);
            s_ep.startLifetime = 0.09f;
            s_ep.startColor = new Color(1f, 0.9f, 0.6f, 1f);
            s_flash.Emit(s_ep, 1);
            // sparks: thrown back toward the shooter and up/sideways
            for (int i = 0; i < 4; i++)
            {
                s_ep = default;
                s_ep.position = at;
                s_ep.velocity = new Vector3(Random.Range(-2.6f, 2.6f), Random.Range(0.8f, 3.2f), Random.Range(-4.5f, -1.2f));
                s_ep.startSize = Random.Range(0.05f, 0.09f);
                s_ep.startLifetime = Random.Range(0.12f, 0.22f);
                s_ep.startColor = new Color(1f, Random.Range(0.55f, 0.8f), 0.2f, 1f);
                s_sparks.Emit(s_ep, 1);
            }
        }

        private static bool Build()
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) return false;
            if (s_mat == null)
            {
                s_mat = new Material(shader) { name = "M_BulletImpact", mainTexture = MobControl.Level.Level2Arena.SoftDot };
            }
            s_flash = Make("BulletImpact_Flash", 64, false);
            s_sparks = Make("BulletImpact_Sparks", 256, true);
            return s_sparks != null;
        }

        private static ParticleSystem Make(string name, int max, bool sparks)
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
            main.gravityModifier = sparks ? 1.4f : 0f;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            if (!sparks)
            {
                var size = ps.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.4f));
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = s_mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (sparks)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;   // streaky sparks
                r.velocityScale = 0.05f;
                r.lengthScale = 2.5f;
            }
            ps.Play();
            return ps;
        }
    }
}
