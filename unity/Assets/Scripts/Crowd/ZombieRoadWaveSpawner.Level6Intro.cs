using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 6 INTRO — SNOW JET SKI DROP-IN, a ~7 s racing-game style cinematic (user: "at least 5 s, Forza type").
    ///   REVEAL  the squad sits on 2-4 snow jet skis at the back of the road, engines revving; low side camera
    ///           glides along them, cinema bars in, title.
    ///   GO      they blast off; the camera swoops round behind into a low chase cam (wide FOV for speed), then out to
    ///           a three-quarter shot as they hit the snow ramp.
    ///   AIR     SLOW MOTION: the camera swings round in front and looks up at them in the air; the riders back-flip off.
    ///   LAND    normal speed: the leader lands (BOOM), the empty jet skis crash into the roadside snowbanks; the
    ///           camera eases back to the gameplay view, bars out. Then the swipe prompt appears.
    /// The swipe is held while it plays (ZombieRunnerUIManager.IntroPlaying). Re-uses the Level 4 hide/freeze helpers;
    /// Level6Frost.ResetRun → L6Snowmobile.ClearAll restores the squad, the camera and the swipe if it is cut short.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L6I_RAMP_LIP = -3.0f;     // ramp lip, relative to the leader (behind the squad)
        private const float L6I_RAMP_H = 0.8f;
        private const float L6I_START = -20f;         // start line, behind the lip
        private const float L6I_IDLE = 1.5f;          // anim-time phases
        private const float L6I_RIDE = 2.3f;
        private const float L6I_AIR = 1.35f;
        private const float L6I_BAIL = 0.16f;         // into the flight, when the riders jump
        private const float L6I_JUMP = 0.85f;
        private const float L6I_SQUASH = 0.24f;
        private const float L6I_BANK_X = 4.4f;
        private const float L6I_SLOW = 0.27f;         // slow-motion speed in the air
        private const float L6I_RETURN = 1.1f;        // real seconds to glide back to the gameplay camera
        private float l6LipOffset = L6I_RAMP_LIP;     // moved back behind the last row of a big squad

        /// <summary>Lays the ramp + snowbanks on the course (before the swipe); returns each sled's crash point (world).</summary>
        private Vector3[] L6PlaceSledSet(Transform course, float lz, int sleds)
        {
            var crash = new Vector3[sleds];
            L6Snowmobile.Ramp(course, course.InverseTransformPoint(new Vector3(0f, 0f, lz + l6LipOffset)), 3.8f, L6I_RAMP_H, 2.6f);
            for (int s = 0; s < sleds; s++)
            {
                float side = s % 2 == 0 ? -1f : 1f;                       // alternate left / right banks
                float z = lz + 10f + (s / 2) * 2.8f;
                crash[s] = new Vector3(side * (L6I_BANK_X - 0.9f), 0.35f, z);
                L6Snowmobile.Snowbank(course, course.InverseTransformPoint(new Vector3(side * L6I_BANK_X, 0f, z + 0.4f)), 1f + 0.1f * (s / 2));
            }
            return crash;
        }

        private IEnumerator L6SnowmobileDrop(PlayerRunnerController leader, Vector3[] crash, Transform course)
        {
            if (leader == null || leader.IsDead) { Level4Graveyard.RestoreSquad(); ZombieRunnerUIManager.IntroPlaying = false; yield break; }
            ZombieRunnerUIManager.IntroPlaying = true;

            // ── squad onto the jet skis ──
            var bodies = new List<Transform> { leader.transform };
            Level4Graveyard.Freeze(leader, leader.transform);
            Level4Graveyard.LockShooting(leader);
            foreach (var ally in leader.SquadAllies) if (ally != null) { Level4Graveyard.Freeze(ally, ally.transform); bodies.Add(ally.transform); }
            int n = bodies.Count;
            int S = crash.Length;
            float lz = leader.transform.position.z;

            var land = new Vector3[n];
            var rot0 = new Quaternion[n];
            var scale0 = new Vector3[n];
            var from = new Vector3[n];
            var seat = new Vector3[n];
            var sledOf = new int[n];
            var state = new int[n];         // 0 riding, 1 in the air, 2 landed
            var bailAt = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = bodies[i].position;
                land[i] = new Vector3(p.x, 0f, p.z);
                rot0[i] = bodies[i].rotation;
                scale0[i] = bodies[i].localScale;
                sledOf[i] = i % S;
                int slot = i / S;
                seat[i] = Vector3.zero;   // set once the jet skis are built (the seat depends on the model)
                if (slot >= 2) bodies[i].localScale = Vector3.zero;       // a big squad: extras jump out of the spray
                bailAt[i] = L6I_BAIL + slot * 0.07f + sledOf[i] * 0.04f;
            }

            // ── the jet skis ──
            var sled = new Transform[S];
            var start = new Vector3[S];
            var lip = new Vector3[S];
            var crashed = new bool[S];
            for (int s = 0; s < S; s++)
            {
                float x = S == 1 ? 0f : Mathf.Lerp(-1.3f, 1.3f, s / (float)(S - 1));
                float stagger = -0.6f * Mathf.Abs(x);
                start[s] = new Vector3(x, 0f, lz + l6LipOffset + L6I_START + stagger);
                lip[s] = new Vector3(x, L6I_RAMP_H, lz + l6LipOffset + stagger);
                sled[s] = L6Snowmobile.Build(start[s], s);
            }
            for (int i = 0; i < n; i++)
            {
                int sIdx = sledOf[i], slot = i / S;
                seat[i] = new Vector3(0f, L6Snowmobile.SeatY(sIdx) - 0.05f, L6Snowmobile.SeatZ(sIdx) - slot * 0.42f);
            }

            // ── take the camera ──
            var cam = Camera.main;
            var follow = cam != null ? cam.GetComponent<MobControl.Core.SmoothCameraFollow>() : null;
            Vector3 gamePos = cam != null ? cam.transform.position : Vector3.zero;
            Quaternion gameRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            float gameFov = cam != null ? cam.fieldOfView : 60f;
            L6Snowmobile.TakeCamera(cam, follow);

            // camera rig (orbit around the group): angle 0 = behind, 90 = right side, 180 = in front
            float ang = 55f, rad = 3.6f, hgt = 1.5f, ahead = 0f, fov = 48f;
            float shake = 0f, speed = 1f, a = 0f, retT = -1f, bars = 0f;
            bool launched = false, titled = false;
            var sm = MobControl.Audio.ZombieSoundManager.Instance;
            float animEnd = L6I_IDLE + L6I_RIDE + Mathf.Max(L6I_AIR, L6I_BAIL + 0.07f * 2 + 0.04f * S + L6I_JUMP + L6I_SQUASH) + 0.05f;
            float airStart = L6I_IDLE + L6I_RIDE;

            while (isSpawningActive && (a < animEnd || retT < L6I_RETURN))
            {
                L1SetRoadSpeed(0f);
                if (L1Paused()) { yield return null; continue; }
                float rdt = Time.deltaTime;

                // slow motion while they are high in the air
                float slowTarget = (a >= airStart + 0.08f && a < airStart + 0.85f) ? L6I_SLOW : 1f;
                speed = Mathf.MoveTowards(speed, slowTarget, rdt * 5f);
                float dt = rdt * speed;
                a += dt;

                if (!titled && a > 0.25f) { titled = true; ZombieRunnerUIManager.Instance?.ShowMultiplierPop("LEVEL 6\n<size=55%>FROZEN PASS</size>"); }

                // ── jet skis ──
                for (int s = 0; s < S; s++)
                {
                    var sl = sled[s];
                    if (sl == null || crashed[s]) continue;
                    if (a < L6I_IDLE)
                    {
                        // engines revving at the start line
                        float rev = Mathf.Sin(a * 55f + s * 1.7f);
                        sl.position = start[s] + new Vector3(0f, 0.01f * rev, 0f);
                        sl.rotation = Quaternion.Euler(-1f + rev * 0.3f, 0f, rev * 0.2f);
                        if (Time.frameCount % 3 == s % 3) L5Fx.Puff(sl.TransformPoint(new Vector3(0f, 0.2f, -1.2f)), 1, 0.25f, 0.6f, L6Art.SnowPuff, 0.5f);
                        continue;
                    }
                    if (a < airStart)
                    {
                        float k = (a - L6I_IDLE) / L6I_RIDE;
                        Vector3 p = L6RidePos(start[s], lip[s], k, s);
                        Vector3 p2 = L6RidePos(start[s], lip[s], Mathf.Min(1f, k + 0.02f), s);
                        float rampK = Mathf.Clamp01((p.z - (lip[s].z - 2.6f)) / 2.6f);
                        p.y = rampK * L6I_RAMP_H + Mathf.Abs(Mathf.Sin(a * 17f + s)) * 0.05f * (1f - rampK);
                        sl.position = p;
                        float yaw = Mathf.Atan2(p2.x - p.x, Mathf.Max(0.01f, p2.z - p.z)) * Mathf.Rad2Deg;
                        float lean = -yaw * 0.5f;                                    // leans into the weave
                        sl.rotation = Quaternion.Euler(-rampK * 17f - 4f * (1f - rampK), yaw, lean);
                        // rooster tail of snow
                        // (perf: one puff every other frame per jet ski — big transparent puffs right in front of the camera were costly)
                        if ((Time.frameCount + s) % 2 == 0) L5Fx.Puff(sl.TransformPoint(new Vector3(0f, 0.25f, -1.25f)), 1, 0.3f, 2.2f, L6Art.SnowPuff, 0.8f);
                        continue;
                    }
                    if (!launched)
                    {
                        launched = true;
                        sm?.PlayLand(0.6f);
                        shake = Mathf.Max(shake, 0.12f);
                        for (int q = 0; q < S; q++) L5Fx.Puff(lip[q], 8, 0.6f, 2f, L6Art.SnowPuff, 1f);
                    }
                    float ak = Mathf.Clamp01((a - airStart) / L6I_AIR);
                    Vector3 ap = Vector3.Lerp(lip[s], crash[s], ak);
                    ap.y = Mathf.Lerp(lip[s].y, crash[s].y, ak) + Mathf.Sin(ak * Mathf.PI) * 3f;
                    sl.position = ap;
                    float side = Mathf.Sign(crash[s].x);
                    float ayaw = Mathf.Atan2(crash[s].x - lip[s].x, crash[s].z - lip[s].z) * Mathf.Rad2Deg * Mathf.Clamp01(ak * 2f);
                    // a little barrel-roll on the way down
                    sl.rotation = Quaternion.Euler(Mathf.Lerp(-14f, 20f, ak), ayaw, -side * (8f * Mathf.Sin(ak * Mathf.PI) + 14f * ak * ak));
                    if (ak >= 1f)
                    {
                        crashed[s] = true;
                        sl.rotation = Quaternion.Euler(28f, ayaw + side * 25f, side * 62f);
                        sl.position = crash[s] + new Vector3(side * 0.2f, -0.15f, 0.2f);
                        L5Fx.Puff(crash[s] + Vector3.up * 0.4f, 22, 1.2f, 2.4f, L6Art.SnowPuff, 1.4f);
                        L5Fx.Grains(crash[s] + Vector3.up * 0.5f, 20, 6.5f, Color.white, 0.14f);
                        for (int d = 0; d < 5; d++) L2Debris.Spawn(crash[s] + Vector3.up * 0.5f, d % 2 == 0 ? L6Snowmobile.BodyColor(s) : new Color(0.15f, 0.15f, 0.17f), 0.18f, 5.5f);
                        sm?.PlayExplosion(crash[s]);
                        shake = Mathf.Max(shake, 0.3f);
                        if (course != null) sl.SetParent(course, true);    // the wreck rolls away with the road
                    }
                }

                // ── riders: on the seat until they bail, then a back-flip down to their spot ──
                for (int i = 0; i < n; i++)
                {
                    var b = bodies[i];
                    if (b == null) continue;
                    var sl = sled[sledOf[i]];
                    float lt = a - airStart - bailAt[i];
                    if (state[i] == 0)
                    {
                        if (lt < 0f)
                        {
                            if (sl != null) { b.position = sl.TransformPoint(seat[i]); b.rotation = sl.rotation * rot0[i]; }
                            continue;
                        }
                        state[i] = 1;
                        from[i] = b.position;
                        b.localScale = scale0[i];
                    }
                    if (lt < L6I_JUMP)
                    {
                        float k = lt / L6I_JUMP;
                        Vector3 p = Vector3.Lerp(from[i], land[i], k);
                        p.y = Mathf.Lerp(from[i].y, 0f, k * k) + Mathf.Sin(k * Mathf.PI) * 1.4f;
                        b.position = p;
                        float fk = Mathf.Clamp01((k - 0.05f) / 0.82f);
                        float flip = -360f * fk * fk * (3f - 2f * fk);
                        b.rotation = Quaternion.AngleAxis(flip, Vector3.right) * Quaternion.AngleAxis((i % 2 == 0 ? 1f : -1f) * 25f * Mathf.Sin(k * Mathf.PI), Vector3.forward) * rot0[i];
                        b.localScale = scale0[i] * (1f - 0.12f * Mathf.Sin(k * Mathf.PI));
                    }
                    else
                    {
                        if (state[i] == 1)
                        {
                            state[i] = 2;
                            b.position = land[i];
                            b.rotation = rot0[i];
                            if (i == 0)
                            {
                                L5Fx.Puff(land[i] + Vector3.up * 0.08f, 18, 1f, 1.5f, L6Art.SnowPuff, 0.95f);
                                L5Fx.Grains(land[i] + Vector3.up * 0.1f, 12, 3.5f, Color.white, 0.1f);
                                sm?.PlayLand(1f);
                                shake = Mathf.Max(shake, 0.25f);
                            }
                            else
                            {
                                L5Fx.Puff(land[i] + Vector3.up * 0.08f, 6, 0.45f, 1f, L6Art.SnowPuff, 0.65f);
                                sm?.PlayLand(0.35f);
                            }
                        }
                        float w = Mathf.Sin(Mathf.Clamp01((lt - L6I_JUMP) / L6I_SQUASH) * Mathf.PI);
                        b.localScale = Vector3.Scale(scale0[i], new Vector3(1f + 0.12f * w, 1f - 0.22f * w, 1f + 0.12f * w));
                    }
                }

                // ── camera ──
                if (cam != null)
                {
                    Vector3 c = Vector3.zero;
                    int cn = 0;
                    for (int s = 0; s < S; s++) if (sled[s] != null && !crashed[s]) { c += sled[s].position; cn++; }
                    if (cn == 0) c = new Vector3(0f, 0f, lz);
                    else c /= cn;

                    // user: fewer angles, not so close — ONE steady wide shot from behind-right that slowly drifts
                    // while it follows them (reveal → ride → jump), then it glides back to the gameplay view
                    float tAng, tRad, tHgt, tAhead, tFov;
                    if (a < L6I_IDLE)  { float k = a / L6I_IDLE; tAng = Mathf.Lerp(38f, 28f, k); tRad = 7.5f; tHgt = 3.0f; tAhead = 1.5f; tFov = 50f; }
                    else if (a < airStart) { tAng = 22f; tRad = 7.8f; tHgt = 3.3f; tAhead = 4f; tFov = 54f; }
                    else               { tAng = 30f; tRad = 8.2f; tHgt = 3.1f; tAhead = 3f; tFov = 54f; }
                    if (a < 0.02f) { ang = tAng; rad = tRad; hgt = tHgt; ahead = tAhead; fov = tFov; }
                    float sk = 1f - Mathf.Exp(-rdt * 1.6f);
                    ang = Mathf.Lerp(ang, tAng, sk); rad = Mathf.Lerp(rad, tRad, sk); hgt = Mathf.Lerp(hgt, tHgt, sk);
                    ahead = Mathf.Lerp(ahead, tAhead, sk); fov = Mathf.Lerp(fov, tFov, sk);

                    float ar = ang * Mathf.Deg2Rad;
                    Vector3 rigPos = c + new Vector3(Mathf.Sin(ar) * rad, hgt + c.y * 0.35f, -Mathf.Cos(ar) * rad);
                    rigPos.y = Mathf.Max(0.35f, rigPos.y);
                    Vector3 look = c + new Vector3(0f, 0.7f, ahead);
                    Quaternion rigRot = Quaternion.LookRotation(look - rigPos, Vector3.up);

                    // glide back to the gameplay camera once they are coming down
                    if (retT < 0f && a >= airStart + 0.9f) retT = 0f;
                    float bk = 0f;
                    if (retT >= 0f)
                    {
                        retT += rdt;
                        bk = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(retT / L6I_RETURN));
                    }
                    Vector3 pos = Vector3.Lerp(rigPos, gamePos, bk);
                    cam.transform.rotation = Quaternion.Slerp(rigRot, gameRot, bk);
                    cam.fieldOfView = Mathf.Lerp(fov, gameFov, bk);
                    if (shake > 0.001f)
                    {
                        pos += new Vector3(Random.Range(-1f, 1f), Random.Range(-0.7f, 0.7f), 0f) * shake;
                        shake = Mathf.MoveTowards(shake, 0f, rdt * 1.2f);
                    }
                    cam.transform.position = pos;
                    bars = Mathf.MoveTowards(bars, bk > 0.5f ? 0f : 1f, rdt * 2.5f);
                    L6Snowmobile.CinemaBars(bars);
                }
                else if (a >= animEnd) retT = L6I_RETURN;
                yield return null;
            }

            // ── hand everything back ──
            for (int i = 0; i < n; i++)
            {
                if (bodies[i] == null) continue;
                bodies[i].position = land[i];
                bodies[i].rotation = rot0[i];
                bodies[i].localScale = scale0[i];
            }
            for (int s = 0; s < S; s++)
                if (sled[s] != null && !crashed[s]) { sled[s].position = crash[s]; if (course != null) sled[s].SetParent(course, true); }
            if (cam != null) { cam.transform.position = gamePos; cam.transform.rotation = gameRot; cam.fieldOfView = gameFov; }
            L6Snowmobile.ReleaseCamera();
            L6Snowmobile.CinemaBars(0f);
            Level4Graveyard.RestoreSquad();
            ZombieRunnerUIManager.IntroPlaying = false;   // the swipe prompt fades in

            // the crash shook the mountain: a low rumble while the swipe prompt waits
            for (int r = 0; r < 2 && isSpawningActive; r++)
            {
                yield return L6IntroWait(0.4f);
                Level6Frost.Shake(0.12f + 0.08f * r);
            }
        }

        /// <summary>Start line → ramp lip: accelerating, weaving a little (settles straight onto the ramp).</summary>
        private static Vector3 L6RidePos(Vector3 start, Vector3 lip, float k, int s)
        {
            float u = 0.3f * k + 0.7f * k * k;
            Vector3 p = Vector3.Lerp(start, lip, u);
            p.x += Mathf.Sin(k * Mathf.PI * 2.2f + s * 1.3f) * 0.6f * (1f - k) * (1f - k);
            return p;
        }

        private IEnumerator L6IntroWait(float sec)
        {
            float e = 0f;
            while (e < sec && isSpawningActive)
            {
                L1SetRoadSpeed(0f);
                if (!L1Paused()) e += Time.deltaTime;
                yield return null;
            }
        }
    }
}
