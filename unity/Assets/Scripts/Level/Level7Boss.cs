using System.Collections.Generic;
using UnityEngine;
using MobControl.Combat;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  ICE BEHEMOTH — Level 7 boss: a savage beast that bursts out of the lake and WALKS at the squad, with
    //  two small dragons flying at its sides.
    //    SMASH   fist into the ice: spikes race down a lane
    //    CHARGE  red strip, then it runs the whole way down it and mauls whoever stayed
    //    ROAR    ice falls from above and wolves answer
    //  Below half HP it rages (faster, two lanes) and calls back the dragons that were shot down.
    //  Model: Resources/Level7/Behemoth (L8Rig: Walk, Attack, Roar, Death + Body_Mat0).
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7Behemoth : MonoBehaviour
    {
        private enum St { Emerge, Approach, Walk, Smash, Charge, Roar, Maul, Dead }

        public const float HEIGHT = 6.0f; private const float HALF_W = 1.8f;   // user: bigger (was 4.4 / 1.4)
        private const float APPROACH_SPEED = 1.5f, APPROACH_UNTIL = 17f;   // walks in from the far end of the road

        private static L7Behemoth s_boss;
        public static bool BossAlive => s_boss != null && s_boss.st != St.Dead;
        /// <summary>The living boss (rewarded-ad helicopter strike aims its missiles here), or null.</summary>
        public static Transform AliveBossTransform => BossAlive ? s_boss.transform : null;
        public float HpRatio => maxHp > 0 ? hp / (float)maxHp : 0f;

        public static void ClearAll()
        {
            if (s_boss != null) Destroy(s_boss.gameObject);
            s_boss = null;
            L7Whelp.ClearAll();
        }

        private St st = St.Emerge;
        private bool enraged, struck, roared;
        private int hp, maxHp, wolfHp, whelpHp, next;
        private float stT, walkT, flash, attackCd = 1.8f, chargeX, homeZ;
        private Transform visual, warnA, warnB;
        private L8Rig rig;
        private L7Hud hud;

        /// <param name="walkIn">user: it appears at the far end of the road and WALKS all the way in (no bursting out of the ice)</param>
        public static L7Behemoth Spawn(Transform parent, Vector3 worldPos, int hp, int wolfHp, int whelpHp, bool walkIn = false)
        {
            ClearAll();
            var go = new GameObject("L7_IceBehemoth");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var b = go.AddComponent<L7Behemoth>();
            s_boss = b;
            b.maxHp = b.hp = Mathf.Max(1, hp);
            b.wolfHp = wolfHp;
            b.whelpHp = whelpHp;
            b.visual = new GameObject("Body").transform;
            b.visual.SetParent(go.transform, false);
            b.rig = new L8Rig(b.visual, "Level7/Behemoth", HEIGHT, new Color(0.65f, 0.75f, 1f));
            b.visual.localPosition = new Vector3(0f, -HEIGHT - 0.4f, 0f);
            b.hud = new L7Hud(go.transform, HEIGHT + 0.5f, 2.8f, "ICE BEHEMOTH");
            b.hud.Offset(-0.9f);
            if (walkIn)
            {
                b.st = St.Approach;
                b.visual.localPosition = Vector3.zero;
                b.hud.Show(true);
                L5Fx.Puff(go.transform.position + Vector3.up, 16, 2.5f, 1.6f, L6Art.SnowPuff, 2.5f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayRoar(go.transform.position, 1f);
                Level6Frost.Shake(0.3f);
                L7Whelp.SpawnPair(go.transform, whelpHp);
                return b;
            }
            b.hud.Show(false);
            b.Splash();
            return b;
        }

        private void OnDestroy()
        {
            if (rig != null) rig.Dispose();
            HideWarns();
            if (s_boss == this) s_boss = null;
        }

        private bool Hittable => st != St.Emerge && st != St.Dead;

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            var b = s_boss;
            if (b == null || !b.Hittable) return false;
            Vector3 c = b.transform.position;
            if (Mathf.Abs(c.x - p.x) > HALF_W) return false;
            if (c.z + 0.9f < p.z || c.z - 0.9f > p.z + step) return false;
            BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.6f, HEIGHT * 0.75f), c.z - 0.8f));
            b.Damage(Mathf.Max(1, damage));
            return true;
        }

        public static void BlastNear(Vector3 at, float r)
        {
            var b = s_boss;
            if (b == null || !b.Hittable) return;
            Vector3 d = b.transform.position - at; d.y = 0f;
            if (d.magnitude <= r + 1.2f) b.Damage(Mathf.Max(5, Mathf.CeilToInt(b.maxHp * 0.1f)));
        }

        private void Damage(int d)
        {
            hp = Mathf.Max(0, hp - d);
            flash = 1f;
            if (hp <= 0)
            {
                st = St.Dead;
                stT = 0f;
                HideWarns();
                hud.Show(false);
                L7Whelp.KillAll();
                Level6Frost.Shake(0.5f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, true);
            }
            else if (!enraged && HpRatio <= 0.5f)
            {
                enraged = true;
                HideWarns();
                visual.localPosition = Vector3.zero;   // it may be mid-leap
                st = St.Roar;
                stT = 0f;
                roared = false;
                next = 0;
                Level6Frost.Pop("THE BEAST RAGES!");
            }
        }

        private void Splash()
        {
            Vector3 p = transform.position;
            L5Fx.Grains(p + Vector3.up * 0.4f, 44, 9f, new Color(0.65f, 0.86f, 1f, 1f), 0.19f);
            L5Fx.Puff(p, 30, 2.2f, 2.4f, L6Art.SnowPuff, 1.5f);
            for (int i = 0; i < 12; i++) L2Debris.Spawn(p + Vector3.up * 0.3f, L6Art.IceChip, 0.28f, 8f);
            Level6Frost.Shake(0.5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(p);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (st == St.Dead) { UpdateDeath(dt); return; }
            if (!Level2Arena.Running) { rig.Pose(L8Rig.WALK, walkT, 0f); return; }
            stT += dt;

            hud.Update(hp, maxHp, dt);
            flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
            Color tint = enraged ? Color.Lerp(Color.white, new Color(1.6f, 0.6f, 0.65f), 0.5f + 0.5f * Mathf.Sin(Time.time * 7f)) : Color.white;
            rig.Tint(Color.Lerp(tint, new Color(2f, 2.1f, 2.3f), flash * 0.6f));

            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            Vector3 lp = leader.transform.position;

            switch (st)
            {
                case St.Emerge:
                {
                    // climbs out of the hole it has smashed through the ice, then bellows
                    float k = Mathf.Clamp01(stT / 0.9f);
                    visual.localPosition = new Vector3(0f, -(HEIGHT + 0.4f) * (1f - k) * (1f - k), 0f);
                    rig.Pose(L8Rig.ROAR, Mathf.Max(0f, stT - 0.5f), dt);
                    if (stT >= 2.4f)
                    {
                        visual.localPosition = Vector3.zero;
                        hud.Show(true);
                        st = St.Walk;
                        stT = 0f;
                        L7Whelp.SpawnPair(transform, whelpHp);
                        Level6Frost.Pop("AND ITS DRAGONS!");
                    }
                    break;
                }
                case St.Approach:
                {
                    // the long walk in from the far end: heavy steps, the ground shaking, no attacks yet
                    Vector3 p = transform.position;
                    p.z -= APPROACH_SPEED * dt;
                    p.x = Mathf.MoveTowards(p.x, 0f, 0.5f * dt);
                    transform.position = p;
                    walkT += dt * Mathf.Clamp(APPROACH_SPEED * rig.Length(L8Rig.WALK) / rig.StrideM, 0.6f, 1.6f);
                    rig.Pose(L8Rig.WALK, walkT, dt);
                    if (Mathf.Repeat(walkT, rig.Length(L8Rig.WALK) * 0.5f) < dt * 1.2f) Level6Frost.Shake(0.08f);   // each footfall
                    if (p.z - lp.z <= APPROACH_UNTIL) { st = St.Walk; stT = 0f; attackCd = 0.8f; Level6Frost.Pop("HERE IT COMES!"); }
                    break;
                }
                case St.Walk: UpdateWalk(dt, lp); break;
                case St.Smash: UpdateSmash(dt, lp); break;
                case St.Charge: UpdateCharge(dt, lp); break;
                case St.Roar: UpdateRoar(dt, lp); break;
                case St.Maul: UpdateMaul(dt, lp); break;
            }
        }

        private void UpdateWalk(float dt, Vector3 lp)
        {
            Vector3 p = transform.position;
            float stopZ = lp.z + 3.4f;
            float speed = enraged ? 1.15f : 0.75f;
            if (p.z > stopZ)
            {
                p.z = Mathf.MoveTowards(p.z, stopZ, speed * (p.z - lp.z > 15f ? 2.5f : 1f) * dt);
                walkT += dt * Mathf.Min(1.8f, Mathf.Max(0.75f, speed * rig.Length(L8Rig.WALK) / rig.StrideM));
            }
            p.x = Mathf.MoveTowards(p.x, Mathf.Clamp(lp.x, -1.8f, 1.8f), 0.7f * dt);
            transform.position = p;
            rig.Pose(L8Rig.WALK, walkT, dt);

            if (p.z <= stopZ + 0.05f) { st = St.Maul; stT = 0f; struck = false; return; }
            attackCd -= dt;
            if (attackCd > 0f) return;
            int kind = next++ % 3;
            float dz = p.z - lp.z;
            struck = false;
            roared = false;
            stT = 0f;
            if (kind == 2) { st = St.Roar; return; }
            float x = Mathf.Clamp(lp.x, -2.2f, 2.2f);
            warnA = Strip(x, lp.z, kind == 1 ? 2.5f : 2.1f);
            if (kind == 1 && dz > 6f) { st = St.Charge; chargeX = x; homeZ = p.z; MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieGroan(); }
            else
            {
                st = St.Smash;
                if (enraged) warnB = Strip(x > 0f ? x - 2.3f : x + 2.3f, lp.z, 2.1f);
            }
        }

        private void UpdateSmash(float dt, Vector3 lp)
        {
            float windup = enraged ? 0.85f : 1.1f;
            float hitAt = rig.Length(L8Rig.ATTACK) * rig.ImpactFrac;
            rig.Pose(L8Rig.ATTACK, stT <= windup ? hitAt * (stT / windup) : hitAt + (stT - windup), dt);
            Pulse(warnA); Pulse(warnB);
            if (!struck && stT >= windup)
            {
                struck = true;
                if (warnA != null) Spikes(warnA.position.x, lp.z);
                if (warnB != null) Spikes(warnB.position.x, lp.z);
                HideWarns();
                Level6Frost.Shake(0.4f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(transform.position);
            }
            if (stT >= windup + 0.8f) Recover();
        }

        private void Spikes(float x, float lz)
        {
            Vector3 from = new Vector3(x, 0f, transform.position.z - 1.5f);
            L6SpikeWave.Spawn(from, 2f, Mathf.Max(3f, from.z - lz + 1.5f), enraged ? 8 : 6);
        }

        /// <summary>Warns, runs the length of the strip, slams at the end of it, then bounds back.</summary>
        private void UpdateCharge(float dt, Vector3 lp)
        {
            float windup = enraged ? 0.8f : 1.05f;
            const float RUN = 0.6f, HOLD = 0.45f, BACK = 0.7f;
            Vector3 p = transform.position;
            float endZ = lp.z + 1.9f;
            if (stT < windup)
            {
                p.x = Mathf.MoveTowards(p.x, chargeX, 6f * dt);
                transform.position = p;
                rig.Pose(L8Rig.ROAR, stT, dt);
                Pulse(warnA);
                return;
            }
            float k = stT - windup;
            if (k < RUN)
            {
                p.z = Mathf.Lerp(homeZ, endZ, (k / RUN) * (k / RUN));
                walkT += dt * 3.2f;
                rig.Pose(L8Rig.WALK, walkT, dt);
                L5Fx.Puff(p, 2, 1f, 1.4f, L6Art.SnowPuff, 1.1f);
            }
            else if (k < RUN + HOLD)
            {
                p.z = endZ;
                rig.Pose(L8Rig.ATTACK, rig.Length(L8Rig.ATTACK) * rig.ImpactFrac + (k - RUN) * 0.6f, dt);
                if (!struck)
                {
                    struck = true;
                    HideWarns();
                    if (Level3Bridge.SquadOverlap(chargeX - 1.25f, chargeX + 1.25f) > 0.15f)
                    {
                        Level3Bridge.HurtTeam(enraged ? 14 : 10, new Vector3(chargeX, 0f, lp.z), 0.3f);
                        Level6Frost.Pop("TRAMPLED!");
                    }
                    L5Fx.Grains(new Vector3(chargeX, 0.4f, lp.z + 1f), 28, 8f, L6Art.IceChip, 0.18f);
                    Level6Frost.Shake(0.55f);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(p);
                }
            }
            else
            {
                float b = Mathf.Clamp01((k - RUN - HOLD) / BACK);
                p.z = Mathf.Lerp(endZ, Mathf.Max(homeZ, lp.z + 11f), b);
                visual.localPosition = new Vector3(0f, Mathf.Sin(b * Mathf.PI) * 2.2f, 0f);   // a leap back
                rig.Pose(L8Rig.WALK, walkT, dt);
                if (b >= 1f) { visual.localPosition = Vector3.zero; transform.position = p; Splash(); Recover(); return; }
            }
            transform.position = p;
        }

        private void UpdateRoar(float dt, Vector3 lp)
        {
            rig.Pose(L8Rig.ROAR, stT, dt);
            if (!roared && stT >= 0.6f)
            {
                roared = true;
                int n = enraged ? 5 : 3;
                for (int i = 0; i < n; i++)
                {
                    float x = i == 0 ? Mathf.Clamp(lp.x, -2.4f, 2.4f) : Random.Range(-2.4f, 2.4f);
                    L6IceFall.Spawn(new Vector3(x, 0f, lp.z + (i == 0 ? 0f : Random.Range(1f, 6f))), 1.1f, 4, i * 0.35f);
                }
                L7Wolf.Pack(enraged ? 4 : 3, 18f, wolfHp, 5.2f);
                if (enraged) L7Whelp.SpawnPair(transform, whelpHp);   // brings back whichever was shot down
                Level6Frost.Shake(0.35f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            }
            if (stT >= 1.9f) Recover();
        }

        /// <summary>On top of the squad: it mauls until it dies.</summary>
        private void UpdateMaul(float dt, Vector3 lp)
        {
            float hitAt = rig.Length(L8Rig.ATTACK) * rig.ImpactFrac;
            rig.Pose(L8Rig.ATTACK, stT <= 0.85f ? hitAt * (stT / 0.85f) : hitAt + (stT - 0.85f), dt);
            if (!struck && stT >= 0.85f)
            {
                struck = true;
                Level3Bridge.HurtTeam(enraged ? 13 : 9, new Vector3(lp.x, 0f, lp.z + 0.6f), 0.3f);
                L5Fx.Puff(new Vector3(lp.x, 0.2f, lp.z + 1f), 14, 1.2f, 1.8f, L6Art.SnowPuff, 1.2f);
                Level6Frost.Shake(0.4f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(lp);
            }
            if (stT >= 1.6f) { stT = 0f; struck = false; }
        }

        private void Recover()
        {
            st = St.Walk;
            stT = 0f;
            attackCd = enraged ? Random.Range(0.85f, 1.35f) : Random.Range(1.5f, 2.1f);   // tougher (was 1.1-1.7 / 2-2.7)
        }

        private Transform Strip(float x, float lz, float width)
        {
            var go = L5Art.Prim(PrimitiveType.Quad, null, "L7_BeastWarn", Vector3.zero, Vector3.one, L6Art.Warn, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(go);
            float len = Mathf.Max(4f, transform.position.z - lz + 2f);
            go.transform.position = new Vector3(x, 0.05f, transform.position.z - len * 0.5f);
            go.transform.localScale = new Vector3(width, len, 1f);
            return go.transform;
        }

        private void Pulse(Transform w)
        {
            if (w == null) return;
            Color c = L6Art.Warn.color;
            c.a = 0.25f + 0.3f * Mathf.Abs(Mathf.Sin(stT * 11f));
            L6Art.Warn.color = c;
        }

        private void HideWarns()
        {
            if (warnA != null) Destroy(warnA.gameObject);
            if (warnB != null) Destroy(warnB.gameObject);
            warnA = warnB = null;
        }

        private bool burst;
        private void UpdateDeath(float dt)
        {
            stT += dt;
            visual.localPosition = new Vector3(0f, -Mathf.Max(0f, stT - 2.2f) * 2.4f, 0f);
            rig.Pose(L8Rig.DEATH, stT, dt);
            rig.Tint(Color.Lerp(Color.white, new Color(1.8f, 2.1f, 2.4f), Mathf.Clamp01(stT / 2f)));
            if (!burst && stT >= 2.2f) { burst = true; Splash(); }
            if (stT >= 3.8f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  WHELP — a small dragon that flies at the beast's side and takes turns diving forward to breathe frost
    //  down a lane. Shoot it down. Model: Resources/Level7/Whelp.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7Whelp : MonoBehaviour
    {
        private const float HALF_W = 0.65f, FLY_Y = 1.7f;
        private static readonly List<L7Whelp> s_all = new List<L7Whelp>();

        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private Transform master, body, warn;
        private int side, hp, shownHp = -1;
        private float t, cd, stT, flash, deadT;
        private bool attacking, fired, dead;
        private TMPro.TextMeshPro hpText;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;

        /// <summary>Fills whichever of the two flanks is empty.</summary>
        public static void SpawnPair(Transform master, int hp)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                bool taken = false;
                for (int i = 0; i < s_all.Count; i++) if (s_all[i] != null && !s_all[i].dead && s_all[i].side == side) taken = true;
                if (!taken) Spawn(master, side, hp);
            }
        }

        private static void Spawn(Transform master, int side, int hp)
        {
            var go = new GameObject("L7_Whelp");
            go.transform.position = master.position + new Vector3(side * 2.3f, 7f, 0f);
            var w = go.AddComponent<L7Whelp>();
            w.master = master;
            w.side = side;
            w.hp = Mathf.Max(5, hp);
            w.cd = side < 0 ? 3f : 5.5f;
            w.mpb = new MaterialPropertyBlock();
            w.body = new GameObject("Body").transform;
            w.body.SetParent(go.transform, false);
            if (L6Art.Place("Level7/Whelp/Whelp", w.body, new Vector3(0f, -0.6f, 0f), 2.2f, 180f, true, true) == null) Fallback(w.body);
            w.rends = w.body.GetComponentsInChildren<Renderer>(true);
            w.hpText = Level2Arena.Label(go.transform, new Vector3(0f, 1.35f, -0.4f), new Vector2(1.2f, 0.45f), "", Color.white, new Color32(0, 45, 90, 255));
            w.hpText.gameObject.AddComponent<L3FaceCamera>();
            L5Fx.Puff(go.transform.position, 8, 0.6f, 1f, L6Art.SnowPuff, 0.9f);
            s_all.Add(w);
        }

        private static void Fallback(Transform b)
        {
            L5Art.Prim(PrimitiveType.Capsule, b, "Torso", Vector3.zero, new Vector3(0.5f, 0.5f, 0.5f), L6Art.Ice, Quaternion.Euler(75f, 0f, 0f));
            L5Art.Prim(PrimitiveType.Sphere, b, "Head", new Vector3(0f, 0.3f, -0.55f), Vector3.one * 0.42f, L6Art.Ice);
            for (int s = -1; s <= 1; s += 2)
                L5Art.Prim(PrimitiveType.Cube, b, "Wing", new Vector3(s * 0.65f, 0.15f, 0f), new Vector3(1f, 0.05f, 0.55f), L6Art.Spike, Quaternion.Euler(0f, 0f, s * 18f));
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var w = s_all[i];
                if (w == null || w.dead) continue;
                Vector3 c = w.transform.position;
                if (Mathf.Abs(c.x - p.x) > HALF_W) continue;
                if (c.z + 0.6f < p.z || c.z - 0.6f > p.z + step) continue;
                if (c.z - Level2Arena.LeaderZ > 28f) continue;
                BulletImpactFx.Emit(new Vector3(p.x, c.y, c.z - 0.5f));
                w.hp -= Mathf.Max(1, damage);
                w.flash = 1f;
                if (w.hp <= 0) w.Die();
                return true;
            }
            return false;
        }

        public static void BlastNear(Vector3 at, float r)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var w = s_all[i];
                if (w == null || w.dead) continue;
                Vector3 d = w.transform.position - at; d.y = 0f;
                if (d.magnitude <= r) w.Die();
            }
        }

        public static void KillAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null && !s_all[i].dead) s_all[i].Die();
        }

        private void Die()
        {
            dead = true;
            HideWarn();
            hpText.gameObject.SetActive(false);
            L5Fx.Grains(transform.position, 20, 6f, L6Art.IceChip, 0.15f);
            for (int i = 0; i < 4; i++) L2Debris.Spawn(transform.position, L6Art.IceChip, 0.2f, 5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, true);
        }

        private void HideWarn()
        {
            if (warn != null) Destroy(warn.gameObject);
            warn = null;
        }

        private void OnDestroy()
        {
            HideWarn();
            s_all.Remove(this);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dead)
            {
                // spirals down onto the ice
                deadT += dt;
                transform.position += new Vector3(side * 1.2f, -2f - 8f * deadT, 0f) * dt;
                body.Rotate(260f * dt, 380f * dt, 0f);
                if (transform.position.y < 0.2f || deadT > 1.6f)
                {
                    L5Fx.Puff(transform.position, 10, 0.8f, 1.4f, L6Art.SnowPuff, 1f);
                    Destroy(gameObject);
                }
                return;
            }
            if (!Level2Arena.Running) return;
            t += dt;
            var leader = PlayerRunnerController.Instance;
            if (leader == null || master == null) return;
            Vector3 lp = leader.transform.position, m = master.position, p = transform.position;

            Vector3 goal = new Vector3(side * 2.35f, FLY_Y + Mathf.Sin(t * 2.4f + side) * 0.35f, Mathf.Max(lp.z + 6f, m.z - 1.5f));
            if (attacking)
            {
                stT += dt;
                // swoops in front of the squad, hangs over its lane, breathes
                goal = new Vector3(warn != null ? warn.position.x : p.x, 1.5f, lp.z + 6.5f);
                if (warn != null)
                {
                    Color c = L6Art.Warn.color;
                    c.a = 0.25f + 0.3f * Mathf.Abs(Mathf.Sin(stT * 11f));
                    L6Art.Warn.color = c;
                }
                if (!fired && stT >= 1.2f && warn != null)
                {
                    fired = true;
                    L7FrostBreath.Spawn(p + new Vector3(0f, 0.2f, -0.8f), new Vector3(warn.position.x, 0.4f, lp.z - 0.5f), 1.5f, 4);
                    HideWarn();
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieGroan();
                }
                if (stT >= 2f) { attacking = false; cd = Random.Range(4f, 6f); }
            }
            else
            {
                cd -= dt;
                if (cd <= 0f)
                {
                    attacking = true;
                    fired = false;
                    stT = 0f;
                    float x = Mathf.Clamp(lp.x, -2.2f, 2.2f);
                    var q = L5Art.Prim(PrimitiveType.Quad, null, "L7_WhelpWarn", new Vector3(x, 0.06f, lp.z + 2.5f), new Vector3(1.5f, 9f, 1f), L6Art.Warn, Quaternion.Euler(90f, 0f, 0f));
                    L5Art.NoShadow(q);
                    warn = q.transform;
                }
            }
            transform.position = Vector3.MoveTowards(p, goal, (attacking ? 7f : 5f) * dt);

            // wing beat: the spread squeezes and opens while the body bobs
            float beat = Mathf.Sin(t * 13f);
            body.localScale = new Vector3(1f - 0.16f * Mathf.Max(0f, beat), 1f + 0.06f * beat, 1f);
            body.localRotation = Quaternion.Euler(attacking ? 14f : 4f * beat, 0f, -side * 6f);
            if (hp != shownHp) { shownHp = hp; hpText.text = hp.ToString(); }
            if (flash > 0f)
            {
                flash = Mathf.MoveTowards(flash, 0f, dt * 8f);
                mpb.SetColor("_Color", Color.Lerp(Color.white, new Color(1.9f, 1.5f, 1.5f), flash));
                for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
            }
        }
    }
}
