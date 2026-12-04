using UnityEngine;
using TMPro;

namespace MobControl.Level
{
    /// <summary>
    /// GIANT ALLY (the "HELP!" cage from Mob Control).
    ///
    ///  • A giant copy of your soldier (same model, 2.2× size) is locked in a yellow cage, shouting HELP!
    ///  • Shoot the cage to 0 HP → he breaks out ("NEW ALLY!") and walks 3 m in front of your army.
    ///  • Any red soldier that reaches him is punched dead (Fist Fight clip); each one costs him 1 HP (heavy: 2).
    ///  • During boss fights he walks up to the boss and punches it: 30 damage every 0.25 s.
    ///  • 60 HP. At 0 he plays the Death clip, "ALLY DOWN!", and sinks away.
    ///  • Level 1 offers him twice: the first cage gives him for 60 s (countdown on his label, then "ALLY LEFT"),
    ///    the second cage right before the Master Tyrant gives him for the whole boss fight.
    /// </summary>
    public partial class ArmyRunLevel
    {
        private const float ALLY_SCALE = 2.2f;
        private const float ALLY_HP = 60f;
        private const float ALLY_BOSS_HIT = 30f;
        private const float ALLY_REACH = 1.5f;
        private const float ALLY_LIFE = 15f;                // seconds a freed giant fights for you (guns are silent meanwhile)
        private static float ALLY_AHEAD => BULLET_RANGE + 2.5f; // runs just past bullet reach and clears the road there
        private const float ALLY_SMASH_EVERY = 0.4f;
        private const float ALLY_SMASH_RADIUS = 2.5f;
        private const float ALLY_SMASH_DAMAGE = 60f;        // per smash to barrels / ice / gunners / red soldiers in reach
        private const float ALLY_RUN_SPEED = 9f;

        private class Ally
        {
            public Transform tr;
            public Animator anim;
            public float hp;
            public TextMeshPro label;
            public float hitTimer, punchAnimTimer, smashTimer, deadT = -1f;
            public ArmyRigBase rig;
            public int shownHp = -1, shownSec = -1;
            public float life = -1f;              // seconds left (-1 = stays until he falls)
            public bool leaving;
        }
        private Ally ally;

        private void SpawnAlly(Vector3 at, float life = -1f)
        {
            if (ally != null && ally.tr != null) { Destroy(ally.tr.gameObject); if (ally.label != null) Destroy(ally.label.gameObject); ally = null; }
            bool gen = allyGenTemplate != null;
            var go = Instantiate(gen ? allyGenTemplate : unitTemplate);
            go.name = "GiantAlly";
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(at.x, 0f, at.z);
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * (gen ? 1f : UNIT_SCALE * ALLY_SCALE);
            go.SetActive(true);
            ally = new Ally { tr = go.transform, anim = gen ? null : go.GetComponentInChildren<Animator>(), hp = ALLY_HP, rig = go.GetComponent<ArmyRigBase>(), life = life };
            if (ally.rig != null) { ally.rig.helpPose = false; ally.rig.forceWalk = true; }   // marches with the army
            if (hasArmyAnim && ally.anim != null) { ally.anim.Rebind(); ally.anim.SetBool(P_MOVING, true); }
            ally.label = CreateLabel(root, $"ALLY {Mathf.CeilToInt(ally.hp)}", Vector3.zero, 5f, new Color(0.6f, 0.9f, 1f), new Color(0.02f, 0.15f, 0.45f));
            fx?.Shockwave(at, 6f, new Color(0.5f, 0.85f, 1f, 1f));
            fx?.Sparkle(at + Vector3.up * 2f, new Color(0.5f, 0.85f, 1f), 30, 1.5f);
            SpawnFloatText(at + Vector3.up * 4.5f, "ALLY JOINED!", new Color(0.5f, 0.9f, 1f), 10f);
            Snd?.PlayUpgradeSuccess();
            Shake(0.15f);
        }

        private void UpdateAlly(float dt)
        {
            if (ally == null || ally.tr == null) return;

            // ── dead: lie down, sink, disappear ──
            if (ally.deadT >= 0f)
            {
                ally.deadT += dt;
                if (ally.deadT > 1.2f) ally.tr.position += Vector3.down * dt * 2f;
                if (ally.deadT > 2f)
                {
                    fx?.AllyDeath(ally.tr.position + Vector3.up);
                    Destroy(ally.tr.gameObject);
                    if (ally.label != null) Destroy(ally.label.gameObject);
                    ally = null;
                }
                return;
            }

            // timed ally: counts down, then leaps away in a flash (the label shows the seconds left)
            if (ally.life >= 0f)
            {
                ally.life -= dt;
                if (ally.life <= 0f)
                {
                    Vector3 ap = ally.tr.position;
                    fx?.Shockwave(ap, 6f, new Color(0.5f, 0.85f, 1f, 1f));
                    fx?.Sparkle(ap + Vector3.up * 2f, new Color(0.6f, 0.9f, 1f), 30, 1.5f);
                    SpawnFloatText(ap + Vector3.up * 4f, "ALLY LEFT", new Color(0.6f, 0.85f, 1f), 9f);
                    Destroy(ally.tr.gameObject);
                    if (ally.label != null) Destroy(ally.label.gameObject);
                    ally = null;
                    return;
                }
            }

            Vector3 lp = LeaderPos;
            // runs ahead to just past bullet reach and ploughs the road clear there, steering left / right onto the
            // nearest zombies in front of him (the squad holds fire while he fights)
            float aheadZ = lp.z + ALLY_AHEAD;
            float gx = ally.tr.position.x;
            if (SwarmNearestInBand(aheadZ - 1f, aheadZ + 9f, out float mx)) gx = mx;
            else gx = Mathf.MoveTowards(gx, -0.8f, dt);                            // nothing near: drift to the middle of the lane
            Vector3 goal = new Vector3(Mathf.Clamp(gx, ArmyRunEnvironment.ROAD_LEFT + 0.8f, ArmyRunEnvironment.ROAD_RIGHT - 0.8f), 0f, aheadZ);

            // boss fight: walk up to the closest big enemy and punch it
            Target bigT = null;
            for (int i = 0; i < bigs.Count; i++)
            {
                var b = bigs[i];
                if (b.t != null && b.t.alive && b.t.tr != null && b.landed && b.engaged && b.t.tr.position.z - lp.z < 22f) { bigT = b.t; break; }
            }
            if (bigT != null)
                goal = bigT.tr.position + new Vector3(0f, 0f, -(bigT.halfWidth + 1.1f));
            goal.y = 0f;

            Vector3 p = ally.tr.position;
            p = Vector3.MoveTowards(p, goal, ALLY_RUN_SPEED * dt);
            p.y = 0f;
            ally.tr.position = p;

            // club smash: clears every zombie around the spot in front of him, and hits props / soldiers in reach
            ally.smashTimer -= dt;
            if (ally.smashTimer <= 0f && bigT == null)
            {
                Vector3 c = p + Vector3.forward * 1.3f;
                int kills = SwarmSmash(c, ALLY_SMASH_RADIUS);
                bool hitSomething = kills > 0;
                for (int i = 0; i < targets.Count; i++)
                {
                    var t = targets[i];
                    if (!t.alive || t.tr == null) continue;
                    if (t.kind == Kind.Cage || t.kind == Kind.Brute || t.kind == Kind.Boss) continue;   // bosses: punched below
                    if (t.kind == Kind.Enemy && !t.spawned) continue;
                    Vector3 d = t.tr.position - c;
                    if (d.x * d.x + d.z * d.z > (ALLY_SMASH_RADIUS + t.halfWidth) * (ALLY_SMASH_RADIUS + t.halfWidth)) continue;
                    DamageTarget(t, ALLY_SMASH_DAMAGE);
                    hitSomething = true;
                }
                if (hitSomething)
                {
                    ally.smashTimer = ALLY_SMASH_EVERY;
                    fx?.Shockwave(new Vector3(c.x, 0.05f, c.z), ALLY_SMASH_RADIUS * 2f, new Color(0.55f, 0.85f, 1f, 1f));
                    if (kills >= 6) Snd?.PlayExplosion(c);
                    PunchAnim();
                }
                else ally.smashTimer = 0.1f;                                      // nothing in reach: check again soon
            }

            // punch red soldiers that reach him
            for (int i = 0; i < targets.Count; i++)
            {
                var t = targets[i];
                if (t.kind != Kind.Enemy || !t.alive || !t.spawned || t.tr == null) continue;
                Vector3 d = t.tr.position - p;
                if (d.z > ALLY_REACH || d.z < -1f || Mathf.Abs(d.x) > ALLY_REACH) continue;
                fx?.BulletHit(t.tr.position + Vector3.up * 0.8f, new Color(0.6f, 0.85f, 1f));
                AddCoins(t.coins, t.tr.position);
                KillTarget(t, true);
                ally.hp -= t.contactKills;
                PunchAnim();
                if (ally.hp <= 0f) break;
            }

            // punch the boss
            if (bigT != null && (bigT.tr.position - p).magnitude < bigT.halfWidth + 1.8f)
            {
                ally.hitTimer -= dt;
                if (ally.hitTimer <= 0f)
                {
                    ally.hitTimer = 0.25f;
                    fx?.BulletHit(bigT.tr.position + Vector3.up * soldierHeight * 1.5f + Vector3.back, new Color(0.6f, 0.85f, 1f));
                    Snd?.PlayBulletHit(bigT.tr.position);
                    PunchAnim();
                    DamageTarget(bigT, ALLY_BOSS_HIT);
                }
            }

            if (ally == null) return;
            if (ally.label != null)
            {
                int shown = Mathf.Max(0, Mathf.CeilToInt(ally.hp));
                int sec = ally.life >= 0f ? Mathf.CeilToInt(ally.life) : -1;
                if (shown != ally.shownHp || sec != ally.shownSec)                // rebuild the text only when it changes
                {
                    ally.shownHp = shown; ally.shownSec = sec;
                    ally.label.text = sec >= 0 ? $"ALLY {shown}  <color=#FFE066>{sec}s</color>" : "ALLY " + shown;
                }
                ally.label.transform.position = p + Vector3.up * (soldierHeight * ALLY_SCALE + 0.9f);
                if (cam != null) ally.label.transform.rotation = cam.transform.rotation;
            }

            if (ally.hp <= 0f)
            {
                ally.deadT = 0f;
                if (hasArmyAnim && ally.anim != null) ally.anim.SetTrigger(P_DIE);
                ally.rig?.Die();
                SpawnFloatText(p + Vector3.up * 4f, "ALLY DOWN", new Color(0.6f, 0.8f, 1f), 9f);
                if (ally.label != null) ally.label.gameObject.SetActive(false);
            }
        }

        private void PunchAnim()
        {
            if (ally == null) return;
            if (Time.time < ally.punchAnimTimer) return;
            ally.punchAnimTimer = Time.time + 0.3f;
            if (ally.rig != null) { ally.rig.Punch(); return; }
            if (!hasArmyAnim || ally.anim == null) return;
            ally.anim.SetTrigger(P_ATTACK);
        }

        /// <summary>"HELP!" bubbles bounce so the cage catches the eye.</summary>
        private void UpdateHelpBubbles()
        {
            float t = Time.time;
            for (int i = 0; i < targets.Count; i++)
            {
                var tg = targets[i];
                if (tg.helpLabel == null || !tg.alive) continue;
                float s = 1f + 0.12f * Mathf.Abs(Mathf.Sin(t * 6f));
                tg.helpLabel.transform.localScale = Vector3.one * s;
                if (cam != null) tg.helpLabel.transform.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, Mathf.Sin(t * 5f) * 8f);
            }
        }
    }
}
