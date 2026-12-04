using System.Collections;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 7 INTRO — BOSS TEASER (~6 s, one wide camera shot). The submarine part was removed (user).
    ///   0.0  calm night, aurora; camera behind the start looking down the lake. Cinema bars, title.
    ///   0.8  the Behemoth's two dragons sweep over the camera, screeching, and fly off down the lake.
    ///   2.3  far away the BEHEMOTH's dark shape rises out of the mist, ROARS, sinks back.
    ///   then the camera glides back to the gameplay view and the swipe prompt appears.
    /// The squad just stands at the start (no gun in the pre-start pose). Camera/bars via L6Snowmobile;
    /// everything is undone by Level7Lake.ResetRun.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L7I_FLY0 = 0.8f, L7I_FLY = 1.9f;
        private const float L7I_SHADOW0 = 2.3f, L7I_RISE = 0.7f, L7I_SINK = 0.7f;
        private const float L7I_RETURN = 1.3f;

        private IEnumerator L7BossTeaser(PlayerRunnerController leader)
        {
            ZombieRunnerUIManager.IntroPlaying = true;
            float lz = leader != null ? leader.transform.position.z : Level2Arena.LeaderZ;

            var flyer = new Transform[2];
            for (int f = 0; f < 2; f++) { flyer[f] = L7Intro.BuildFlyer(); flyer[f].position = new Vector3(0f, -50f, lz); }
            L7Silhouette shadow = null;
            bool shadowDone = false;
            Vector3 shadowAt = new Vector3(0f, 0f, lz + 46f);
            float roarLen = 2f;

            // ── camera: one wide shot behind the start looking down the lake, then back to gameplay ──
            var cam = Camera.main;
            var follow = cam != null ? cam.GetComponent<MobControl.Core.SmoothCameraFollow>() : null;
            Vector3 gamePos = cam != null ? cam.transform.position : Vector3.zero;
            Quaternion gameRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            float gameFov = cam != null ? cam.fieldOfView : 60f;
            L6Snowmobile.TakeCamera(cam, follow);
            Vector3 c1Pos = new Vector3(0f, 3.6f, lz - 9f), c1Look = new Vector3(0f, 4.2f, lz + 30f);

            var sm = MobControl.Audio.ZombieSoundManager.Instance;
            float t = 0f, shake = 0f, bars = 0f, returnAt = -1f;
            bool titled = false, scr1 = false, scr2 = false, roared = false;

            while (isSpawningActive && (returnAt < 0f || t < returnAt + L7I_RETURN))
            {
                L1SetRoadSpeed(0f);
                if (L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                t += dt;

                if (!titled && t > 0.35f) { titled = true; ZombieRunnerUIManager.Instance?.ShowMultiplierPop("LEVEL 7\n<size=55%>FROZEN LAKE</size>"); }

                // ── dragons sweep over the camera ──
                for (int f = 0; f < 2; f++)
                {
                    if (flyer[f] == null) continue;
                    float k = (t - L7I_FLY0 - f * 0.35f) / L7I_FLY;
                    if (k < 0f || k > 1f) { flyer[f].position = new Vector3(0f, -50f, lz); continue; }
                    float side = f == 0 ? -1f : 1f;
                    float z = Mathf.Lerp(lz - 14f, lz + 52f, k);
                    float y = Mathf.Lerp(6.5f, 10f, k) - Mathf.Sin(k * Mathf.PI) * 3.2f;          // swoops low over the camera
                    float x = side * (2.2f + Mathf.Sin(k * Mathf.PI * 2f) * 1.2f);
                    flyer[f].position = new Vector3(x, y, z);
                    float flap = Mathf.Sin(t * 14f + f);
                    flyer[f].rotation = Quaternion.Euler(-6f + flap * 4f, -side * 6f, side * 10f * Mathf.Sin(k * Mathf.PI * 2f) + flap * 6f);
                }
                if (!scr1 && t > L7I_FLY0 + 0.5f) { scr1 = true; sm?.PlayRoar(new Vector3(-2f, 5f, lz - 2f), 0.5f); }
                if (!scr2 && t > L7I_FLY0 + 0.95f) { scr2 = true; sm?.PlayRoar(new Vector3(2f, 5f, lz + 2f), 0.4f); }

                // ── the Behemoth's shape far down the lake ──
                if (!shadowDone && shadow == null && t >= L7I_SHADOW0)
                {
                    shadow = L7Silhouette.Spawn(shadowAt, 9f);
                    roarLen = Mathf.Clamp(shadow.RoarLength, 1.2f, 2.2f);
                    L5Fx.Puff(shadowAt + Vector3.up * 1.5f, 14, 4f, 1.5f, L6Art.SnowPuff, 4f);
                }
                if (shadow != null)
                {
                    float st = t - L7I_SHADOW0;
                    float rise = st < L7I_RISE ? Mathf.SmoothStep(0f, 1f, st / L7I_RISE)
                               : st < L7I_RISE + roarLen ? 1f
                               : 1f - Mathf.SmoothStep(0f, 1f, (st - L7I_RISE - roarLen) / L7I_SINK);
                    float roarT = st >= L7I_RISE ? Mathf.Min(st - L7I_RISE, roarLen) / roarLen * shadow.RoarLength : -1f;
                    shadow.Tick(rise, roarT, dt);
                    if (!roared && st >= L7I_RISE + 0.15f)
                    {
                        roared = true;
                        sm?.PlayRoar(shadowAt, 1f);
                        shake = Mathf.Max(shake, 0.22f);
                    }
                    if (st > L7I_RISE + roarLen + L7I_SINK)
                    {
                        L5Fx.Puff(shadowAt + Vector3.up, 10, 4f, 1.2f, L6Art.SnowPuff, 4f);
                        Destroy(shadow.gameObject);
                        shadow = null;
                        shadowDone = true;
                        returnAt = t;
                    }
                }
                if (returnAt < 0f && t > 8f) returnAt = t;                        // safety

                // ── camera ──
                if (cam != null)
                {
                    float push = Mathf.Min(t, 5f) * 0.45f;                          // slow push down the lake
                    Vector3 pos = c1Pos + Vector3.forward * push;
                    Quaternion rot = Quaternion.LookRotation(c1Look - pos, Vector3.up);
                    float bk = returnAt < 0f ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - returnAt) / L7I_RETURN));
                    pos = Vector3.Lerp(pos, gamePos, bk);
                    cam.transform.rotation = Quaternion.Slerp(rot, gameRot, bk);
                    cam.fieldOfView = Mathf.Lerp(56f, gameFov, bk);
                    if (shake > 0.001f)
                    {
                        pos += new Vector3(Random.Range(-1f, 1f), Random.Range(-0.7f, 0.7f), 0f) * shake;
                        shake = Mathf.MoveTowards(shake, 0f, dt * 1.1f);
                    }
                    cam.transform.position = pos;
                    bars = Mathf.MoveTowards(bars, bk > 0.5f ? 0f : 1f, dt * 2.5f);
                    L6Snowmobile.CinemaBars(bars);
                }
                yield return null;
            }

            if (cam != null) { cam.transform.position = gamePos; cam.transform.rotation = gameRot; cam.fieldOfView = gameFov; }
            L6Snowmobile.ReleaseCamera();
            L6Snowmobile.CinemaBars(0f);
            L7Intro.ClearAll();
            ZombieRunnerUIManager.IntroPlaying = false;
        }
    }
}
