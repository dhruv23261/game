using System.Collections.Generic;
using UnityEngine;
using TMPro;
using MobControl.Combat;
using MobControl.UI;

namespace MobControl.Level
{
    /// <summary>
    /// Level 1 layout (user design, reference ads). The team STANDS at z = 0; nothing scrolls under it.
    ///   RIGHT lane — "+N" gates, wooden HP crates and hero jars roll in on <see cref="Level1Conveyor"/>.
    ///   LEFT lane  — the red army waves (and giants) walk in.
    ///   centre     — a concrete barricade splits the two lanes far up the road, but it ENDS before the team:
    ///                the area in front of the team is open, so it slides left (fight) or right (collect).
    /// </summary>
    public static class Level1Lanes
    {
        public const float RAIL_X = 0f;          // play area narrowed so the whole width fits the portrait screen
        // Level 1 road is narrower than the other levels (EndlessRoadManager.RoadWidth) so edge to edge fits a phone
        public const float ROAD_WIDTH = 6.6f;    // asphalt ±3.3
        public const float GUARDRAIL_X = 3.55f;
        public const float PLAYER_LANE_MIN = 0.4f, PLAYER_LANE_MAX = 3.0f;
        public const float LEADER_MIN_X = 0.6f, LEADER_MAX_X = 2.7f;
        public const float PLAYER_LANE_CENTER = 1.7f;
        public const float ARMY_MIN_X = -2.95f, ARMY_MAX_X = -0.5f;

        // high chase camera looking down the road; the FOV is fitted to the phone's aspect so the road edges stay
        // on screen (SmoothCameraFollow.SetFitWidth)
        public static readonly Vector3 CAMERA_OFFSET = new Vector3(CAMERA_BASE_X, 9.5f, -6.5f);
        public static readonly Vector3 CAMERA_ROTATION = new Vector3(38f, 0f, 0f);
        public const float CAMERA_FIT_HALF_WIDTH = 3.5f;   // world half-width that must be visible at the team's line

        private static Material s_metal, s_concrete, s_dark, s_stripe;

        // The team roams the whole width in the open area in front of it (left = enemy lane, right = gates lane)
        public const float ROAM_MIN_X = -2.7f, ROAM_MAX_X = 2.7f;
        // Level 1 team only: a bit further left than ROAM_MIN_X so even a lone soldier (gun sits ~0.2 m right of his body)
        // lines up with the far-left army column at ARMY_MIN_X
        public const float TEAM_MIN_X = ARMY_MIN_X - 0.2f;
        // camera: a base X plus a share of the team's X, so both lanes stay framed
        public const float CAMERA_BASE_X = 0f, CAMERA_FOLLOW_X = 0f;   // fixed: the whole play width is always on screen
        // the barricade starts this far in front of the team (open space before it) and runs far up the road
        public const float DIVIDER_START_Z = 9f, DIVIDER_LENGTH = 150f;

        /// <summary>Static barricade (does not scroll): from DIVIDER_START_Z up the road, with a striped end block.</summary>
        public static GameObject BuildStaticDivider()
        {
            var holder = new GameObject("L1_Divider");
            holder.transform.position = new Vector3(0f, 0f, DIVIDER_START_Z);
            BuildRail(holder.transform, DIVIDER_LENGTH);
            var root = holder.transform.GetChild(0);
            Box(root, "EndBlock", new Vector3(0f, 0.55f, -0.25f), new Vector3(0.5f, 1.1f, 0.5f), s_concrete);
            Box(root, "EndStripe1", new Vector3(0f, 0.75f, -0.51f), new Vector3(0.5f, 0.16f, 0.02f), s_stripe, false);
            Box(root, "EndStripe2", new Vector3(0f, 0.35f, -0.51f), new Vector3(0.5f, 0.16f, 0.02f), s_stripe, false);
            return holder;
        }

        private static Material StdMat(string name, Color c, float gloss, float metal)
        {
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var m = new Material(probe.GetComponent<MeshRenderer>().sharedMaterial) { name = name, color = c };
            Object.Destroy(probe);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            return m;
        }

        public static Transform Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material m, bool shadows = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        /// <summary>Centre divider for one road segment: concrete curb + metal rail on posts.</summary>
        public static void BuildRail(Transform parent, float length)
        {
            if (s_metal == null)
            {
                s_metal = StdMat("M_L1_RailMetal", new Color(0.58f, 0.61f, 0.66f), 0.65f, 0.55f);
                s_concrete = StdMat("M_L1_RailCurb", new Color(0.66f, 0.66f, 0.68f), 0.12f, 0f);
                s_dark = StdMat("M_L1_RailDark", new Color(0.32f, 0.34f, 0.38f), 0.4f, 0.4f);
                s_stripe = StdMat("M_L1_DividerStripe", new Color(1f, 0.82f, 0.15f), 0.3f, 0f);
            }
            var root = new GameObject("L1_CenterRail").transform;
            root.SetParent(parent, false);
            root.localPosition = new Vector3(RAIL_X, 0f, 0f);

            // Concrete barricade like the reference: a continuous jersey-style wall (wide foot, upright wall, cap)
            // split into slabs, with a metal guard rail strip along both faces.
            const float SLAB = 3f;
            Box(root, "Foot", new Vector3(0f, 0.13f, length * 0.5f), new Vector3(0.62f, 0.26f, length), s_concrete);
            Box(root, "Wall", new Vector3(0f, 0.6f, length * 0.5f), new Vector3(0.34f, 0.7f, length), s_concrete);
            Box(root, "Cap", new Vector3(0f, 0.98f, length * 0.5f), new Vector3(0.42f, 0.08f, length), s_metal);
            Box(root, "GuardR", new Vector3(0.19f, 0.6f, length * 0.5f), new Vector3(0.05f, 0.2f, length), s_metal);
            Box(root, "GuardL", new Vector3(-0.19f, 0.6f, length * 0.5f), new Vector3(0.05f, 0.2f, length), s_metal);
            for (float z = SLAB; z < length; z += SLAB)
            {
                // slab joints + the bolts holding the guard rail
                Box(root, "Joint", new Vector3(0f, 0.5f, z), new Vector3(0.36f, 0.96f, 0.05f), s_dark, false);
                Box(root, "BoltR", new Vector3(0.22f, 0.6f, z - SLAB * 0.5f), new Vector3(0.04f, 0.1f, 0.1f), s_dark, false);
                Box(root, "BoltL", new Vector3(-0.22f, 0.6f, z - SLAB * 0.5f), new Vector3(0.04f, 0.1f, 0.1f), s_dark, false);
            }
        }
    }

    /// <summary>
    /// Glass jar with a hero inside and a big HP number (the ad's "683" jar). Shoot it open → the hero's
    /// soldiers join the squad. Bullets test it directly (no collider), see <see cref="TryBulletHit"/>.
    /// </summary>
    public class HeroJar : MonoBehaviour
    {
        private static readonly List<HeroJar> s_active = new List<HeroJar>();

        private int hp, maxHp, reward;
        private bool broken;
        private TextMeshPro hpText;
        private Transform glass, water, statue, cork;
        private float punch, breakT = -1f;
        private Vector3 statueBasePos, statueBaseScale = Vector3.one;

        private const float HALF_W = 0.72f, HALF_D = 0.72f;

        public static HeroJar Build(Transform parent, Vector3 localPos, int hp, int reward)
        {
            var go = new GameObject("L1_HeroJar");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = Vector3.one * 0.8f;   // fits the narrowed gates lane
            var jar = go.AddComponent<HeroJar>();
            jar.Init(hp, reward);
            return jar;
        }

        private static Material s_glass, s_water, s_corkMat, s_rope;

        private void Init(int health, int rewardSoldiers)
        {
            hp = maxHp = Mathf.Max(1, health);
            reward = rewardSoldiers;

            if (s_glass == null)
            {
                Shader sprite = Shader.Find("Sprites/Default");
                s_glass = new Material(sprite) { name = "M_L1_JarGlass", color = new Color(0.78f, 0.93f, 1f, 0.30f) };
                s_water = new Material(sprite) { name = "M_L1_JarWater", color = new Color(0.20f, 0.62f, 1f, 0.72f) };
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var std = probe.GetComponent<MeshRenderer>().sharedMaterial;
                Destroy(probe);
                s_corkMat = new Material(std) { name = "M_L1_JarCork", color = new Color(0.55f, 0.38f, 0.22f) };
                s_rope = new Material(std) { name = "M_L1_JarRope", color = new Color(0.42f, 0.26f, 0.16f) };
            }

            // hero statue: a frozen copy of the squad leader's own body, bigger
            statue = BuildHeroStatue(transform);
            statueBasePos = statue.localPosition;
            statueBaseScale = statue.localScale;

            water = Cylinder("Water", new Vector3(0f, 0.55f, 0f), new Vector3(1.55f, 0.55f, 1.55f), s_water);
            glass = Cylinder("Glass", new Vector3(0f, 1.25f, 0f), new Vector3(1.75f, 1.25f, 1.75f), s_glass);
            cork = Cylinder("Cork", new Vector3(0f, 2.62f, 0f), new Vector3(0.95f, 0.16f, 0.95f), s_corkMat);
            Cylinder("Rope", new Vector3(0f, 2.42f, 0f), new Vector3(1.12f, 0.07f, 1.12f), s_rope).SetParent(cork, true);

            var tGo = new GameObject("HP");
            tGo.transform.SetParent(transform, false);
            tGo.transform.localPosition = new Vector3(0f, 1.15f, -0.95f);
            tGo.transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
            hpText = tGo.AddComponent<TextMeshPro>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Fredoka-Bold SDF");
            if (font != null) hpText.font = font;
            hpText.rectTransform.sizeDelta = new Vector2(1.7f, 0.6f);
            hpText.enableAutoSizing = true;
            hpText.fontSizeMin = 0.5f;
            hpText.fontSizeMax = 30f;
            hpText.fontStyle = FontStyles.Bold;
            hpText.alignment = TextAlignmentOptions.Center;
            hpText.textWrappingMode = TextWrappingModes.NoWrap;
            hpText.color = Color.white;
            hpText.outlineWidth = 0.3f;
            hpText.outlineColor = new Color32(10, 30, 70, 255);
            hpText.text = hp.ToString();
        }

        private Transform Cylinder(string name, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        private static Transform BuildHeroStatue(Transform parent)
        {
            var root = new GameObject("HeroStatue").transform;
            root.SetParent(parent, false);
            root.localPosition = new Vector3(0f, 0.35f, 0.05f);
            var leader = PlayerRunnerController.Instance;
            if (leader == null) return root;
            Transform lt = leader.transform;
            foreach (var r in leader.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                if (r.GetComponent<TMP_Text>() != null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                string n = r.gameObject.name.ToLower();
                if (n.Contains("health") || n.Contains("badge") || n.Contains("flash") || n.Contains("shadow")) continue;
                Mesh mesh = null;
                Vector3 scale = r.transform.lossyScale;
                if (r is SkinnedMeshRenderer smr)
                {
                    mesh = new Mesh();
                    smr.BakeMesh(mesh);           // current pose, local space without scale
                }
                else if (r is MeshRenderer)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null) mesh = mf.sharedMesh;
                }
                if (mesh == null) continue;
                var part = new GameObject("Part").transform;
                part.SetParent(root, false);
                part.localPosition = lt.InverseTransformPoint(r.transform.position) * 1.35f;
                part.localRotation = Quaternion.Inverse(lt.rotation) * r.transform.rotation;
                Vector3 ls = lt.lossyScale;
                part.localScale = new Vector3(scale.x / ls.x, scale.y / ls.y, scale.z / ls.z) * 1.35f;
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var pr = part.gameObject.AddComponent<MeshRenderer>();
                pr.sharedMaterials = r.sharedMaterials;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            FitStatueInJar(root, parent);
            return root;
        }

        /// <summary>
        /// Baked skinned meshes can come out at the wrong scale (bone scale vs. import scale), which made a giant
        /// soldier tower over the road. Measure what was built and force it to a fixed size standing inside the jar.
        /// </summary>
        private static void FitStatueInJar(Transform root, Transform jar)
        {
            const float TARGET_H = 1.5f, FLOOR_Y = 0.15f;
            var rs = root.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            if (b.size.y < 0.01f) return;
            root.localScale *= TARGET_H / b.size.y;

            b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            Vector3 c = jar.InverseTransformPoint(b.center);
            float minY = jar.InverseTransformPoint(b.min).y;
            root.localPosition += new Vector3(-c.x, FLOOR_Y - minY, -c.z);
        }

        private void OnEnable() { if (!s_active.Contains(this)) s_active.Add(this); }
        private void OnDisable() { s_active.Remove(this); }

        /// <summary>Bullet moving +Z this frame: true if it hit an unbroken jar (bullet used up).</summary>
        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_active.Count - 1; i >= 0; i--)
            {
                var j = s_active[i];
                if (j == null || j.broken) continue;
                Vector3 c = j.transform.position;
                if (Mathf.Abs(p.x - c.x) > HALF_W) continue;
                if (c.z + HALF_D < p.z || c.z - HALF_D > p.z + step) continue;
                j.Hit(damage);
                return true;
            }
            return false;
        }

        private void Hit(int damage)
        {
            hp = Mathf.Max(0, hp - Mathf.Max(1, damage));
            hpText.text = hp.ToString();
            punch = 1f;
            if (hp <= 0) Break();
        }

        private void Break()
        {
            broken = true;
            breakT = 0f;
            if (glass != null) glass.gameObject.SetActive(false);
            if (water != null) water.gameObject.SetActive(false);
            if (cork != null) cork.gameObject.SetActive(false);
            hpText.text = $"<color=#7CFFB2>HERO +{reward}</color>";
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(transform.position);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayGunUpgrade();
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.15f);
            SpawnSplash();
            if (PowerStripManager.Instance != null) PowerStripManager.Instance.AddReserve(reward);
        }

        private void SpawnSplash()
        {
            var fx = new GameObject("L1_JarSplash");
            fx.transform.position = transform.position + Vector3.up * 1.2f;
            var ps = fx.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.5f;
            main.loop = false;
            main.startLifetime = 0.7f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.35f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.85f, 1f), new Color(1f, 1f, 1f));
            main.gravityModifier = 1.4f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 40) });
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.8f;
            var pr = fx.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = s_water;
            ps.Play();
            Destroy(fx, 1.5f);
        }

        private void Update()
        {
            punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 6f);
            float s = 1f + 0.05f * punch;
            if (!broken && glass != null) glass.localScale = new Vector3(1.75f * s, 1.25f, 1.75f * s);

            if (breakT >= 0f && statue != null)
            {
                breakT += Time.deltaTime;
                // the hero leaps out toward the squad and shrinks into it
                statue.localPosition = statueBasePos + new Vector3(0f, Mathf.Sin(Mathf.Min(1f, breakT / 0.6f) * Mathf.PI) * 1.6f, -breakT * 6f);
                statue.localScale = statueBaseScale * Mathf.Max(0f, 1f - breakT / 0.7f);
                if (hpText != null) hpText.transform.localPosition = new Vector3(0f, 1.15f + breakT * 1.5f, -0.95f);
                if (breakT > 0.8f) { statue.gameObject.SetActive(false); if (hpText != null) hpText.gameObject.SetActive(false); }
            }
        }
    }

    /// <summary>A giant marching with the red army down the left lane (scenery: it never crosses the rail).</summary>
    public class LaneGiant : MonoBehaviour
    {
        private float speed;

        public static LaneGiant Spawn(string modelName, float height, Vector3 worldPos, float walkSpeed)
        {
            var body = MonsterSkin.BuildBody(modelName, height, null, out _);
            if (body == null) return null;
            body.name = "L1_ArmyGiant_" + modelName;
            body.transform.position = worldPos;
            body.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            var g = body.AddComponent<LaneGiant>();
            g.speed = walkSpeed;
            return g;
        }

        private void Update()
        {
            var ui = ZombieRunnerUIManager.Instance;
            if (ui != null && ui.CurrentState != ZombieRunnerUIManager.ScreenState.Gameplay) { Destroy(gameObject); return; }
            var leader = PlayerRunnerController.Instance;
            bool moving = leader != null && !leader.IsDead && (ui == null || (ui.IsGameActive && !ui.IsModalOpen && !ui.IsWaitingForFirstSwipe));
            if (!moving) return;
            float road = 0f;
            var rm = EndlessRoadManager.Instance;
            if (rm != null && rm.IsMoving) road = rm.RoadSpeed;
            transform.position += Vector3.back * (speed + road) * Time.deltaTime;
            if (transform.position.z < leader.transform.position.z - 9f) Destroy(gameObject);
        }
    }
}
