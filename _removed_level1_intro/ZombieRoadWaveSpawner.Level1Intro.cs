using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 1 INTRO — boss teaser like Level 7's (user), with Level 1's own monsters. ~6.5 s, one wide shot:
    ///   0.0  cinema bars, title; camera behind the squad looking up the highway (slow push).
    ///   0.6  two GREEN GIANTS burst up out of the road far ahead, pound the ground and roar.
    ///   2.4  behind them the RED DEVIL (the final boss) rises, huge, and roars; the ground shakes.
    ///   4.0  they all sink back into the haze; the camera glides back to the gameplay view → swipe.
    /// Level 1's routine only starts at the swipe, so this runs from PrepareForLevelStart. The right-lane conveyor
    /// (barrels / +1 gates) is hidden while it plays; the swipe is held (ZombieRunnerUIManager.IntroPlaying).
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L1I_GREEN0 = 0.6f, L1I_GREEN_GAP = 0.45f, L1I_RISE = 0.6f;
        private const float L1I_DEVIL = 2.4f, L1I_DEVIL_RISE = 0.8f;
        private const float L1I_SINK = 4.0f, L1I_SINK_DUR = 0.8f;
        private const float L1I_RETURN0 = 5.2f, L1I_RETURN = 1.2f;

        private Coroutine l1IntroRoutine;
        private readonly List<GameObject> l1IntroObjs = new List<GameObject>();

        private void StartLevel1Intro()
        {
            if (l1IntroRoutine != null) StopCoroutine(l1IntroRoutine);
            L1IntroCleanup();
            ZombieRunnerUIManager.IntroPlaying = true;
            l1IntroRoutine = StartCoroutine(L1BossTeaser());
        }

        private void L1IntroCleanup()
        {
            for (int i = l1IntroObjs.Count - 1; i >= 0; i--) if (l1IntroObjs[i] != null) Destroy(l1IntroObjs[i]);
            l1IntroObjs.Clear();
        }

        private IEnumerator L1BossTeaser()
        {
            yield return null;   // let the level finish laying out (conveyor, camera) first
            var leader = PlayerRunnerController.Instance;
            float lz = leader != null ? leader.transform.position.z : 0f;
            var conveyor = Level1Conveyor.Instance != null ? Level1Conveyor.Instance.gameObject : null;
            if (conveyor != null) conveyor.SetActive(false);

            // the monsters: two green giants, then the red devil behind them
            Vector3[] greenAt = { new Vector3(-1.4f, 0f, lz + 44f), new Vector3(1.5f, 0f, lz + 49f) };
            const float GREEN_H = 4.2f, DEVIL_H = 8.5f;
            Vector3 devilAt = new Vector3(0f, 0f, lz + 64f);
            var greens = new Transform[2];
            var greenRig = new MonsterRig[2];
            var greenPunched = new bool[2];
            Transform devil = null;
            MonsterRig devilRig = null;
            bool devilPunched = false;

            // camera: one wide shot behind the squad looking up the highway, then back to gameplay
            var cam = Camera.main;
            var follow = cam != null ? cam.GetComponent<MobControl.Core.SmoothCameraFollow>() : null;
            Vector3 gamePos = cam != null ? cam.transform.position : Vector3.zero;
            Quaternion gameRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            float gameFov = cam != null ? cam.fieldOfView : 60f;
            L6Snowmobile.TakeCamera(cam, follow);
            Vector3 camPos0 = new Vector3(0f, 3.8f, lz - 7f), camLook = new Vector3(0f, 4.6f, lz + 50f);

            var sm = MobControl.Audio.ZombieSoundManager.Instance;
            Color dust = new Color(0.55f, 0.5f, 0.42f, 0.85f);
            float t = 0f, shake = 0f, bars = 0f;
            bool titled = false;

            while (t < L1I_RETURN0 + L1I_RETURN)
            {
                var ui = ZombieRunnerUIManager.Instance;
                if (ui == null || ui.CurrentState != ZombieRunnerUIManager.ScreenState.Gameplay) break;   // left the level
                float dt = Time.deltaTime;
                t += dt;

                if (!titled && t > 0.3f) { titled = true; ui.ShowMultiplierPop("LEVEL 1\n<size=55%>OVERGROWN HIGHWAY</size>"); }

                // ── green giants burst up, pound, roar, sink ──
                for (int i = 0; i < 2; i++)
                {
                    float t0 = L1I_GREEN0 + i * L1I_GREEN_GAP;
                    if (t < t0) continue;
                    if (greens[i] == null && t < L1I_SINK)
                    {
                        var body = MonsterSkin.BuildBody("GreenMonster", GREEN_H, null, out greenRig[i]);
                        if (body == null) continue;
                        l1IntroObjs.Add(body);
                        greens[i] = body.transform;
                        greens[i].rotation = Quaternion.LookRotation(Vector3.back);
                        L5Fx.Puff(greenAt[i] + Vector3.up * 0.3f, 14, 1.3f, 1.8f, dust, 1.6f);
                        L5Fx.Grains(greenAt[i] + Vector3.up * 0.4f, 18, 6f, new Color(0.4f, 0.36f, 0.3f), 0.15f);
                        shake = Mathf.Max(shake, 0.12f);
                    }
                    if (greens[i] == null) continue;
                    float rise = Mathf.SmoothStep(0f, 1f, (t - t0) / L1I_RISE);
                    if (t >= L1I_SINK) rise = 1f - Mathf.SmoothStep(0f, 1f, (t - L1I_SINK - i * 0.1f) / L1I_SINK_DUR);
                    greens[i].position = greenAt[i] + Vector3.down * GREEN_H * 1.05f * (1f - rise);
                    if (!greenPunched[i] && t >= t0 + L1I_RISE)
                    {
                        greenPunched[i] = true;
                        greenRig[i]?.Punch();                                          // pounds the ground
                        sm?.PlayRoar(greenAt[i], 0.55f);
                        shake = Mathf.Max(shake, 0.16f);
                    }
                }

                // ── the red devil rises behind them, roars, sinks ──
                if (devil == null && t >= L1I_DEVIL && t < L1I_SINK)
                {
                    var body = MonsterSkin.BuildBody("RedDevil", DEVIL_H, null, out devilRig);
                    if (body != null)
                    {
                        l1IntroObjs.Add(body);
                        devil = body.transform;
                        devil.rotation = Quaternion.LookRotation(Vector3.back);
                        L5Fx.Puff(devilAt + Vector3.up * 0.5f, 22, 3f, 2.2f, dust, 3f);
                    }
                }
                if (devil != null)
                {
                    float rise = Mathf.SmoothStep(0f, 1f, (t - L1I_DEVIL) / L1I_DEVIL_RISE);
                    if (t >= L1I_SINK + 0.3f) rise = 1f - Mathf.SmoothStep(0f, 1f, (t - L1I_SINK - 0.3f) / L1I_SINK_DUR);
                    devil.position = devilAt + Vector3.down * DEVIL_H * 1.05f * (1f - rise);
                    if (!devilPunched && t >= L1I_DEVIL + L1I_DEVIL_RISE)
                    {
                        devilPunched = true;
                        devilRig?.Punch();
                        sm?.PlayRoar(devilAt, 1f);
                        sm?.PlayBossSpawn();
                        shake = Mathf.Max(shake, 0.32f);
                    }
                }

                // ── camera ──
                if (cam != null)
                {
                    Vector3 pos = camPos0 + Vector3.forward * (Mathf.Min(t, L1I_RETURN0) * 0.5f);
                    Quaternion rot = Quaternion.LookRotation(camLook - pos, Vector3.up);
                    float bk = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - L1I_RETURN0) / L1I_RETURN));
                    pos = Vector3.Lerp(pos, gamePos, bk);
                    cam.transform.rotation = Quaternion.Slerp(rot, gameRot, bk);
                    cam.fieldOfView = Mathf.Lerp(54f, gameFov, bk);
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
            L1IntroCleanup();
            if (conveyor != null) conveyor.SetActive(true);
            ZombieRunnerUIManager.IntroPlaying = false;
            l1IntroRoutine = null;
        }
    }
}
