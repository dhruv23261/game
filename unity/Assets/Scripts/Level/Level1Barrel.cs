using System.Collections.Generic;
using UnityEngine;
using TMPro;
using MobControl.Combat;
using MobControl.UI;

namespace MobControl.Level
{
    /// <summary>
    /// Level 1 gates lane: a wooden barrel lying on its side, rolling toward the team on the conveyor, with an HP
    /// number (bullets needed). Shoot it open → "+1" soldiers jump out and run over to join the squad.
    /// Some barrels are "stoppers": when they reach the hold row in front of the team the whole conveyor waits
    /// until they are shot open (or a few seconds pass). Bullets test barrels directly (no collider), so they never
    /// block the team's side-steps.
    /// </summary>
    public class Level1Barrel : MonoBehaviour
    {
        private static readonly List<Level1Barrel> s_active = new List<Level1Barrel>();

        public const float LENGTH = 1.15f;              // barrel length, lying across the lane (X)
        private float length = LENGTH;                  // this barrel (the big single one spans the lane)
        private const float HOLD_Z = 6.5f;              // stopper barrels wait at this row in front of the team (world Z)
        private float holdMax = 9f;                     // never stall the lane longer than this (longer for big-HP barrels)

        private int hp;
        private int reward;
        private bool holds, holding, broken;
        private bool rolls;                             // rolls at the team on its own once it is close enough
        private bool upright;                           // standing on its end (Level 4 side lane) instead of lying across
        private const float ROLL_START_Z = 20f;         // starts rolling here (world Z, team at 0)
        private const float ROLL_SPEED = 2.6f;          // on top of the conveyor
        private const int ROLL_CRUSH = 3;               // soldiers lost if it reaches the squad unbroken
        private float holdT, punch;
        private float radius = 0.38f;
        private Transform body, roll;
        private TextMeshPro hpText;
        private float lastZ;
        private bool hasLastZ;

        /// <summary>True while a stopper barrel waits at the hold row: Level1Conveyor stops rolling.</summary>
        /// <summary>Z of the nearest barrel holding the lane (float.MaxValue if none). Only what is behind it waits.</summary>
        public static float HeldZ
        {
            get
            {
                float m = float.MaxValue;
                for (int i = 0; i < s_active.Count; i++)
                    if (s_active[i] != null && s_active[i].holding) m = Mathf.Min(m, s_active[i].transform.position.z);
                return m;
            }
        }

        /// <summary>Nearest unbroken barrel ahead of <paramref name="z"/> (null if none). Used by the Level 1 tutorial.</summary>
        public static Level1Barrel NearestAhead(float z)
        {
            Level1Barrel best = null;
            float bestZ = float.MaxValue;
            for (int i = 0; i < s_active.Count; i++)
            {
                var b = s_active[i];
                if (b == null || b.broken) continue;
                float bz = b.transform.position.z;
                if (bz > z - 0.5f && bz < bestZ) { bestZ = bz; best = b; }
            }
            return best;
        }

        public bool IsBroken => broken;
        public float Length => length;

        public static bool ConveyorHeld
        {
            get
            {
                for (int i = 0; i < s_active.Count; i++) if (s_active[i] != null && s_active[i].holding) return true;
                return false;
            }
        }

        public static Level1Barrel Build(Transform parent, Vector3 localPos, int bullets, int soldiers, bool stopper, bool roller = false, float barrelLength = LENGTH, bool standing = false)
        {
            var go = new GameObject(stopper ? "L1_Barrel_Stopper" : "L1_Barrel");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var b = go.AddComponent<Level1Barrel>();
            b.rolls = roller && !standing;
            b.upright = standing;
            b.length = barrelLength;
            if (roller) go.name = "L1_Barrel_Roller";
            b.Init(bullets, soldiers, stopper);
            return b;
        }

        // ───────────────────────── model ─────────────────────────

        private static GameObject s_model;
        private static Material s_mat;
        private static bool s_loaded;

        private static void LoadAssets()
        {
            if (s_loaded) return;
            s_loaded = true;
            s_model = Resources.Load<GameObject>("Level1/Barrel/Barrel");
            Texture2D albedo = Resources.Load<Texture2D>("Level1/Barrel/Barrel_Albedo");
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            s_mat = new Material(probe.GetComponent<MeshRenderer>().sharedMaterial) { name = "M_L1_Barrel" };
            Destroy(probe);
            if (albedo != null) s_mat.mainTexture = albedo;
            s_mat.color = albedo != null ? Color.white : new Color(0.55f, 0.36f, 0.2f);
            if (s_mat.HasProperty("_Glossiness")) s_mat.SetFloat("_Glossiness", 0.22f);
            if (s_mat.HasProperty("_Metallic")) s_mat.SetFloat("_Metallic", 0f);
        }

        private void Init(int bullets, int soldiers, bool stopper)
        {
            hp = Mathf.Max(1, bullets);
            holdMax = Mathf.Clamp(hp / 12f, 9f, 75f);   // a 500+ bullet barrel gets time to be shot down
            reward = Mathf.Max(1, soldiers);
            holds = stopper;
            LoadAssets();

            roll = new GameObject("Roll").transform;      // spins about X as the barrel rolls toward the team
            roll.SetParent(transform, false);
            body = BuildBody(roll);

            // the barrel's centre sits one radius above the road (standing: half its length, long axis up)
            if (upright) body.localRotation = Quaternion.Euler(0f, 0f, 90f);
            roll.localPosition = new Vector3(0f, upright ? length * 0.5f : radius, 0f);

            var tGo = new GameObject("HP");
            tGo.transform.SetParent(transform, false);
            tGo.transform.localPosition = new Vector3(0f, (upright ? length : radius * 2f) + 0.42f, 0f);
            tGo.transform.localRotation = Quaternion.Euler(38f, 0f, 0f);   // faces the high chase camera
            hpText = tGo.AddComponent<TextMeshPro>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Fredoka-Bold SDF");
            if (font != null) hpText.font = font;
            hpText.rectTransform.sizeDelta = new Vector2(Mathf.Max(1.3f, length * 0.7f), Mathf.Max(0.6f, length * 0.32f));
            hpText.enableAutoSizing = true;
            hpText.fontSizeMin = 0.5f;
            hpText.fontSizeMax = 10f;
            hpText.fontStyle = FontStyles.Bold;
            hpText.alignment = TextAlignmentOptions.Center;
            hpText.textWrappingMode = TextWrappingModes.NoWrap;
            hpText.color = Color.white;
            hpText.outlineWidth = 0.3f;
            hpText.outlineColor = new Color32(70, 35, 5, 255);
            hpText.text = hp.ToString();
        }

        /// <summary>Barrel model lying on its side (long axis along X), LENGTH long, centred on the parent.</summary>
        private Transform BuildBody(Transform parent)
        {
            GameObject m = null;
            if (s_model != null)
            {
                m = Instantiate(s_model);
                foreach (var c in m.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var r in m.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = s_mat;
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
            }
            if (m == null)
            {
                // model missing: a plain wooden cylinder
                m = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(m.GetComponent<Collider>());
                m.GetComponent<MeshRenderer>().sharedMaterial = s_mat;
            }
            m.name = "BarrelModel";
            m.transform.position = Vector3.zero;
            m.transform.rotation = Quaternion.identity;

            // which axis is the barrel's long axis? turn it to lie along X
            Bounds b = Measure(m);
            Vector3 s = b.size;
            Quaternion lay = Quaternion.identity;
            if (s.y >= s.x && s.y >= s.z) lay = Quaternion.Euler(0f, 0f, 90f);      // standing → on its side
            else if (s.z >= s.x && s.z >= s.y) lay = Quaternion.Euler(0f, 90f, 0f); // along Z → across the lane
            var holder = new GameObject("Body").transform;
            holder.SetParent(parent, false);
            m.transform.SetParent(holder, false);
            m.transform.localRotation = lay;

            b = Measure(m);
            if (b.size.x > 1e-4f)
            {
                float k = length / b.size.x;
                m.transform.localScale *= k;
                b = Measure(m);
                radius = Mathf.Clamp(Mathf.Max(b.size.y, b.size.z) * 0.5f, 0.2f, 1.1f);
                m.transform.localPosition -= holder.InverseTransformPoint(b.center);
            }
            return holder;
        }

        private static Bounds Measure(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        // ───────────────────────── runtime ─────────────────────────

        private void OnEnable() { if (!s_active.Contains(this)) s_active.Add(this); }
        private void OnDisable() { s_active.Remove(this); holding = false; }

        /// <summary>Bullet moving +Z this frame: true if it hit an unbroken barrel (bullet used up, 1 HP per bullet).</summary>
        public static bool TryBulletHit(Vector3 p, float step)
        {
            for (int i = s_active.Count - 1; i >= 0; i--)
            {
                var b = s_active[i];
                if (b == null || b.broken) continue;
                Vector3 c = b.transform.position;
                if (Mathf.Abs(p.x - c.x) > (b.upright ? b.radius + 0.12f : b.length * 0.5f) + 0.05f) continue;
                if (c.z + b.radius < p.z || c.z - b.radius > p.z + step) continue;
                b.Hit();
                return true;
            }
            return false;
        }

        private void Hit()
        {
            hp--;
            punch = 1f;
            if (hpText != null) hpText.text = Mathf.Max(0, hp).ToString();
            if (hp <= 0) Break();
        }

        private void Break()
        {
            broken = true;
            holding = false;
            if (roll != null) roll.gameObject.SetActive(false);
            if (hpText != null) hpText.gameObject.SetActive(false);
            Vector3 at = transform.position + Vector3.up * (upright ? length * 0.5f : radius);
            SpawnSplinters(at);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.08f);
            // no soldiers run out of it (user): breaking it opens the lane, so the +1 column behind it rolls in
            Destroy(gameObject, 0.05f);
        }

        private static Material s_splinterMat;

        private static void SpawnSplinters(Vector3 at)
        {
            var fx = new GameObject("L1_BarrelSplinters");
            fx.transform.position = at;
            var ps = fx.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.3f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 7f);
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startSizeZ = new ParticleSystem.MinMaxCurve(0.03f, 0.06f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.34f, 0.17f), new Color(0.36f, 0.22f, 0.11f));
            main.gravityModifier = 1.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.35f;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
            var pr = fx.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Mesh;
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pr.mesh = probe.GetComponent<MeshFilter>().sharedMesh;
            if (s_splinterMat == null) s_splinterMat = new Material(probe.GetComponent<MeshRenderer>().sharedMaterial) { name = "M_L1_Splinter", color = Color.white };
            Destroy(probe);
            pr.sharedMaterial = s_splinterMat;
            ps.Play();
            Destroy(fx, 1.5f);
        }

        private void Update()
        {
            if (broken) return;
            float z = transform.position.z;

            // rolls toward the team: spin about its long axis by the distance travelled (a standing barrel never spins)
            if (!upright && hasLastZ && roll != null)
            {
                float dz = z - lastZ;
                if (Mathf.Abs(dz) > 1e-5f) roll.Rotate(Vector3.right, dz / radius * Mathf.Rad2Deg, Space.Self);
            }
            lastZ = z;
            hasLastZ = true;

            punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 7f);
            if (body != null && !upright) body.localScale = Vector3.one * (1f + 0.07f * punch);   // standing barrel: dead still

            // stopper: waits at the hold row (conveyor halts) until shot open or the wait runs out
            var ui = ZombieRunnerUIManager.Instance;
            bool active = ui == null || (ui.CurrentState == ZombieRunnerUIManager.ScreenState.Gameplay && ui.IsGameActive && !ui.IsModalOpen);
            if (holds && z <= HOLD_Z && holdT < holdMax)
            {
                holding = true;
                if (active) holdT += Time.deltaTime;
            }
            else holding = false;

            if (rolls && active) UpdateRoll(z);
        }

        /// <summary>Roller barrel: once close it speeds at the team by itself. Reaching the squad unbroken = crash.</summary>
        private void UpdateRoll(float z)
        {
            var leader = PlayerRunnerController.Instance;
            if (leader == null || leader.IsDead) return;
            if (z > ROLL_START_Z) return;
            transform.position += Vector3.back * ROLL_SPEED * Time.deltaTime;

            Vector3 lp = leader.transform.position;
            float dz = transform.position.z - lp.z;
            if (dz < -1.5f) { rolls = false; return; }                 // missed the squad: rolls on past and is gone
            if (dz > 0.6f) return;
            if (Mathf.Abs(transform.position.x - lp.x) > length * 0.5f + 0.55f) return;

            // crashed into the squad
            rolls = false;
            broken = true;
            holding = false;
            if (PowerStripManager.IsActive) PowerStripManager.Instance.AbsorbHits(ROLL_CRUSH);
            Vector3 at = new Vector3(transform.position.x, 0.05f, lp.z + 0.4f);
            SmashFx.Spawn(at, 1.1f, ROLL_CRUSH);
            SpawnSplinters(at + Vector3.up * radius);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.2f);
            Destroy(gameObject);
        }
    }

    /// <summary>
    /// A "+1" soldier freed from a barrel: a light static copy of the squad soldier that runs over to the team
    /// and joins it (one reserve soldier each).
    /// </summary>
    public class Level1Runner : MonoBehaviour
    {
        private const float SPEED = 5.5f;
        private const float MAX_LIFE = 6f;
        private static GameObject s_template;

        private float delay, life, bobT;
        private bool held;   // a captive waiting behind a gate: stands still until Release()
        private Transform visual;
        private Transform label;

        public static void Spawn(Vector3 at, float startDelay)
        {
            var go = new GameObject("L1_PlusOneRunner");
            go.transform.position = new Vector3(at.x, 0f, at.z);
            var r = go.AddComponent<Level1Runner>();
            r.delay = startDelay;
            r.Build();
        }

        /// <summary>A captive soldier standing at <paramref name="at"/> (under <paramref name="parent"/>, so it rides
        /// with the course) until <see cref="Release"/> — then it runs to the squad and joins it.</summary>
        public static Level1Runner SpawnHeld(Transform parent, Vector3 at)
        {
            var go = new GameObject("L1_CaptiveRunner");
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(at.x, 0f, at.z);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);   // facing the team, waiting
            var r = go.AddComponent<Level1Runner>();
            r.held = true;
            r.Build();
            return r;
        }

        public void Release(float startDelay)
        {
            if (!held) return;
            held = false;
            delay = startDelay;
            life = 0f;
            transform.SetParent(null, true);
        }

        /// <summary>Bakes the soldier copy now (before the squad is hidden for an intro, it copies visible renderers).</summary>
        public static void Prewarm() => Template();

        private void Build()
        {
            var t = Template();
            if (t != null)
            {
                var v = Instantiate(t, transform);
                v.name = "Soldier";
                v.SetActive(true);
                v.transform.localPosition = Vector3.zero;
                v.transform.localRotation = Quaternion.identity;
                visual = v.transform;
            }

            var tGo = new GameObject("PlusOne");
            tGo.transform.SetParent(transform, false);
            label = tGo.transform;
            tGo.transform.localPosition = new Vector3(0f, 1.55f, 0f);
            var cam = Camera.main;
            tGo.transform.rotation = cam != null ? cam.transform.rotation : Quaternion.Euler(38f, 0f, 0f);
            var tmp = tGo.AddComponent<TextMeshPro>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Fredoka-Bold SDF");
            if (font != null) tmp.font = font;
            tmp.fontSize = 4.5f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.color = new Color(0.55f, 1f, 1f);
            tmp.outlineWidth = 0.3f;
            tmp.outlineColor = new Color32(10, 28, 80, 255);
            tmp.text = "+1";
        }

        /// <summary>Static baked copy of the squad leader's body (built once, cloned for each runner).</summary>
        private static GameObject Template()
        {
            if (s_template != null) return s_template;
            var leader = PlayerRunnerController.Instance;
            if (leader == null) return null;
            var root = new GameObject("L1_RunnerTemplate");
            root.SetActive(false);
            Transform lt = leader.transform;
            foreach (var r in leader.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled) continue;
                if (r.GetComponent<TMP_Text>() != null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                string n = r.gameObject.name.ToLower();
                if (n.Contains("health") || n.Contains("badge") || n.Contains("flash") || n.Contains("shadow")) continue;
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer smr) { mesh = new Mesh(); smr.BakeMesh(mesh); }
                else if (r is MeshRenderer) { var mf = r.GetComponent<MeshFilter>(); if (mf != null) mesh = mf.sharedMesh; }
                if (mesh == null) continue;
                var part = new GameObject("Part").transform;
                part.SetParent(root.transform, false);
                part.localPosition = lt.InverseTransformPoint(r.transform.position);
                part.localRotation = Quaternion.Inverse(lt.rotation) * r.transform.rotation;
                Vector3 s = r.transform.lossyScale, ls = lt.lossyScale;
                part.localScale = new Vector3(s.x / ls.x, s.y / ls.y, s.z / ls.z);
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var pr = part.gameObject.AddComponent<MeshRenderer>();
                pr.sharedMaterials = r.sharedMaterials;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            FitHeight(root, 1.05f);
            s_template = root;
            return s_template;
        }

        /// <summary>Baked meshes can come out at the wrong scale: force a soldier-sized body, feet on the ground.</summary>
        private static void FitHeight(GameObject root, float targetH)
        {
            bool was = root.activeSelf;
            root.SetActive(true);
            var rs = root.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                if (b.size.y > 0.01f)
                {
                    float k = targetH / b.size.y;
                    foreach (Transform c in root.transform) { c.localPosition *= k; c.localScale *= k; }
                    b = rs[0].bounds;
                    for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                    Vector3 off = new Vector3(b.center.x - root.transform.position.x, b.min.y - root.transform.position.y, b.center.z - root.transform.position.z);
                    foreach (Transform c in root.transform) c.localPosition -= off;
                }
            }
            root.SetActive(was);
        }

        private void Update()
        {
            var ui = ZombieRunnerUIManager.Instance;
            var leader = PlayerRunnerController.Instance;
            if (ui != null && ui.CurrentState != ZombieRunnerUIManager.ScreenState.Gameplay) { Destroy(gameObject); return; }
            if (leader == null || leader.IsDead) { Destroy(gameObject); return; }
            if (ui != null && (!ui.IsGameActive || ui.IsModalOpen)) return;

            float dt = Time.deltaTime;
            if (held)
            {
                // captive: shifts from foot to foot, waving for help
                bobT += dt * 5f;
                if (visual != null) visual.localRotation = Quaternion.Euler(0f, Mathf.Sin(bobT) * 12f, Mathf.Sin(bobT * 0.5f) * 4f);
                var hc = Camera.main;
                if (label != null && hc != null) label.rotation = hc.transform.rotation;
                return;
            }
            life += dt;
            if (delay > 0f) { delay -= dt; return; }
            if (visual != null) visual.localRotation = Quaternion.identity;

            Vector3 target = leader.transform.position;
            Vector3 to = target - transform.position; to.y = 0f;
            if (to.magnitude < 0.7f || life > MAX_LIFE)
            {
                if (PowerStripManager.Instance != null) PowerStripManager.Instance.AddReserve(1);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayGatePass();
                Destroy(gameObject);
                return;
            }
            Vector3 dir = to.normalized;
            transform.position += dir * SPEED * dt;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), dt * 12f);
            bobT += dt * 16f;
            if (visual != null) visual.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(bobT)) * 0.14f, 0f);
            var cam = Camera.main;
            if (label != null && cam != null) label.rotation = cam.transform.rotation;   // "+1" always faces the camera
        }
    }
}
