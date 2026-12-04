using System.Collections;
using UnityEngine;
using MobControl.Combat;
using MobControl.Level;
using MobControl.UI;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 8 INTRO — "the court of the Overlord", played AT THE CITADEL (user: at the castle, nothing else on screen —
    /// no gates/tiles from the road). ~8 s, one wide shot behind the court that slowly pushes in, black fades at both ends:
    ///   0.0  fade in on the citadel gate, cinema bars, title.
    ///   0.6  the shades of the old bosses rise one by one in front of the gate (Grave Lord, Dune Titan, Frost Giant, Ice Behemoth)
    ///   2.8  they bow to the gate
    ///   3.1  the OVERLORD rises behind the gate, red eyes ignite, ROAR
    ///   4.7  the shades sink; their souls fly into the Overlord; it sinks back into the dark
    ///   6.6  fade to black → camera back on the squad → fade in → swipe.
    /// The road's own pieces near the citadel ("+1" lane, supply tiles) are hidden while it plays.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float L8I_RISE0 = 0.6f, L8I_RISE_GAP = 0.45f, L8I_RISE = 0.6f;
        private const float L8I_BOW = 2.8f, L8I_LORD = 3.1f, L8I_EYES = 3.9f;
        private const float L8I_SINK = 4.7f, L8I_LORD_SINK = 5.6f;
        private const float L8I_FADE_IN = 0.6f, L8I_FADE_OUT0 = 6.6f, L8I_FADE = 0.55f, L8I_BACK_IN = 0.6f;

        /// <param name="gateWorldZ">world Z of the citadel gate</param>
        /// <param name="hide">road pieces to keep out of the shot while it plays</param>
        private IEnumerator L8CourtIntro(float gateWorldZ, GameObject[] hide)
        {
            ZombieRunnerUIManager.IntroPlaying = true;
            float gz = gateWorldZ;
            Vector3 gate = new Vector3(0f, 0f, gz);
            for (int i = 0; i < hide.Length; i++) if (hide[i] != null) hide[i].SetActive(false);

            // the old bosses, each a dim shade in its own colour, standing in a court before the gate
            string[] folders = { "Level4/GraveLord", "Level3/Brute", "Level6/Giant", "Level7/Behemoth" };
            Color[] tints = { new Color(0.28f, 0.55f, 0.32f), new Color(0.6f, 0.46f, 0.27f), new Color(0.38f, 0.55f, 0.78f), new Color(0.55f, 0.63f, 0.78f) };
            Vector3[] at = { new Vector3(-3.3f, 0f, gz - 10f), new Vector3(3.3f, 0f, gz - 10f), new Vector3(-5.4f, 0f, gz - 5f), new Vector3(5.4f, 0f, gz - 5f) };
            float[] heights = { 4.6f, 4.8f, 5.6f, 5.6f };
            var shades = new L8IntroShade[4];
            var shadeRoared = new bool[4];

            L8IntroShade lord = null;
            Transform[] eyes = new Transform[2];
            Vector3 lordAt = new Vector3(0f, 0f, gz + 9f);
            const float LORD_H = 18f;
            Transform[] souls = new Transform[4];
            Vector3[] soulFrom = new Vector3[4];

            // camera: behind the court, low, looking up at the gate; a slow push in
            var cam = Camera.main;
            var follow = cam != null ? cam.GetComponent<MobControl.Core.SmoothCameraFollow>() : null;
            Vector3 gamePos = cam != null ? cam.transform.position : Vector3.zero;
            Quaternion gameRot = cam != null ? cam.transform.rotation : Quaternion.identity;
            float gameFov = cam != null ? cam.fieldOfView : 60f;
            L6Snowmobile.TakeCamera(cam, follow);
            Vector3 camPos0 = new Vector3(0f, 3.4f, gz - 25f), camLook = new Vector3(0f, 7f, gz + 2f);
            L6Snowmobile.Fade(1f);

            var sm = MobControl.Audio.ZombieSoundManager.Instance;
            float t = 0f, shake = 0f, bars = 0f;
            bool titled = false, lordRoared = false, sunk = false, cutBack = false;
            float endAt = L8I_FADE_OUT0 + L8I_FADE + L8I_BACK_IN;

            while (isSpawningActive && t < endAt)
            {
                L1SetRoadSpeed(0f);
                if (L1Paused()) { yield return null; continue; }
                float dt = Time.deltaTime;
                t += dt;

                if (!titled && t > 0.5f) { titled = true; ZombieRunnerUIManager.Instance?.ShowMultiplierPop("LEVEL 8\n<size=55%>FINAL BATTLE</size>"); }

                // ── the shades rise, bow, sink ──
                for (int i = 0; i < 4; i++)
                {
                    float t0 = L8I_RISE0 + i * L8I_RISE_GAP;
                    if (t < t0) continue;
                    if (shades[i] == null && !sunk)
                    {
                        shades[i] = L8IntroShade.Spawn(at[i], gate, folders[i], heights[i], tints[i]);
                        L5Fx.Puff(at[i] + Vector3.up * 0.5f, 14, 1.5f, 1.6f, Level8Citadel.Smoke, 2f);
                        shake = Mathf.Max(shake, 0.08f);
                    }
                    if (shades[i] == null) continue;
                    float rise = Mathf.SmoothStep(0f, 1f, (t - t0) / L8I_RISE);
                    if (t >= L8I_SINK) rise = 1f - Mathf.SmoothStep(0f, 1f, (t - L8I_SINK - i * 0.08f) / 0.7f);
                    float bow = Mathf.SmoothStep(0f, 1f, (t - L8I_BOW) / 0.55f);
                    float roarT = (t - t0) > 0.35f && t < L8I_BOW ? (t - t0 - 0.35f) : -1f;
                    if (!shadeRoared[i] && roarT >= 0f) { shadeRoared[i] = true; sm?.PlayRoar(at[i], 0.35f); }
                    shades[i].Tick(rise, bow, roarT, dt);
                    if (t >= L8I_SINK && souls[i] == null && rise < 0.85f)
                    {
                        soulFrom[i] = at[i] + Vector3.up * heights[i] * 0.6f;
                        souls[i] = L8Intro.Soul(soulFrom[i]);
                        L5Fx.Puff(at[i] + Vector3.up * 0.5f, 10, 1.4f, 1.4f, Level8Citadel.Smoke, 1.8f);
                    }
                    if (t >= L8I_SINK + 0.9f) { Destroy(shades[i].gameObject); shades[i] = null; }
                }
                if (t >= L8I_SINK + 0.9f) sunk = true;

                // ── souls fly into the Overlord ──
                for (int i = 0; i < 4; i++)
                {
                    if (souls[i] == null) continue;
                    float k = Mathf.Clamp01((t - L8I_SINK - 0.15f - i * 0.08f) / 0.8f);
                    Vector3 to = lordAt + Vector3.up * LORD_H * 0.6f;
                    Vector3 p = Vector3.Lerp(soulFrom[i], to, k * k);
                    p.y += Mathf.Sin(k * Mathf.PI) * 2.5f;
                    souls[i].position = p;
                    if (k >= 1f) { Destroy(souls[i].gameObject); souls[i] = null; shake = Mathf.Max(shake, 0.12f); }
                }

                // ── the Overlord rises behind the gate, eyes ignite, roars, sinks ──
                if (lord == null && t >= L8I_LORD && t < L8I_LORD_SINK + 1f)
                {
                    lord = L8IntroShade.Spawn(lordAt, new Vector3(0f, 0f, gz - 30f), "Level8/Overlord", LORD_H, new Color(0.17f, 0.1f, 0.24f));
                    for (int e = 0; e < 2; e++)
                    {
                        eyes[e] = L8Intro.Track(L5Art.Prim(PrimitiveType.Sphere, null, "L8_LordEye", lordAt, Vector3.zero, L8Intro.Eye)).transform;
                        L5Art.NoShadow(eyes[e].gameObject);
                    }
                }
                if (lord != null)
                {
                    float rise = Mathf.SmoothStep(0f, 1f, (t - L8I_LORD) / 0.9f);
                    if (t >= L8I_LORD_SINK) rise = 1f - Mathf.SmoothStep(0f, 1f, (t - L8I_LORD_SINK) / 0.9f);
                    float roarT = t >= L8I_EYES ? t - L8I_EYES : -1f;
                    lord.Tick(rise, 0f, roarT, dt);
                    float eyeK = t < L8I_EYES ? 0f : t < L8I_LORD_SINK ? Mathf.Clamp01((t - L8I_EYES) / 0.25f) : Mathf.Clamp01(1f - (t - L8I_LORD_SINK) / 0.5f);
                    if (t > L8I_SINK + 0.9f && t < L8I_LORD_SINK) eyeK *= 1.35f;                    // flares as the souls arrive
                    Vector3 head = lord.Head != null ? lord.Head.position : lordAt + Vector3.up * LORD_H * 0.9f * rise;
                    for (int e = 0; e < 2; e++)
                    {
                        if (eyes[e] == null) continue;
                        eyes[e].position = head + new Vector3((e == 0 ? -1f : 1f) * LORD_H * 0.028f, LORD_H * 0.012f, -LORD_H * 0.05f);
                        eyes[e].localScale = Vector3.one * LORD_H * 0.035f * eyeK * (1f + 0.15f * Mathf.Sin(t * 20f));
                    }
                    if (!lordRoared && t >= L8I_EYES)
                    {
                        lordRoared = true;
                        sm?.PlayRoar(lordAt, 1f);
                        sm?.PlayBossSpawn();
                        shake = Mathf.Max(shake, 0.35f);
                    }
                    if (t >= L8I_LORD_SINK + 0.95f)
                    {
                        Destroy(lord.gameObject);
                        for (int e = 0; e < 2; e++) if (eyes[e] != null) Destroy(eyes[e].gameObject);
                        lord = null;
                    }
                }

                // ── camera + fades: in at the citadel, out to black, cut back to the squad, in again ──
                if (cam != null)
                {
                    if (!cutBack && t >= L8I_FADE_OUT0 + L8I_FADE)
                    {
                        cutBack = true;
                        for (int i = 0; i < hide.Length; i++) if (hide[i] != null) hide[i].SetActive(true);
                    }
                    if (!cutBack)
                    {
                        Vector3 pos = camPos0 + Vector3.forward * (Mathf.Min(t, L8I_FADE_OUT0 + L8I_FADE) * 0.6f);
                        cam.transform.rotation = Quaternion.LookRotation(camLook - pos, Vector3.up);
                        cam.fieldOfView = 54f;
                        if (shake > 0.001f)
                        {
                            pos += new Vector3(Random.Range(-1f, 1f), Random.Range(-0.7f, 0.7f), 0f) * shake;
                            shake = Mathf.MoveTowards(shake, 0f, dt * 1.1f);
                        }
                        cam.transform.position = pos;
                    }
                    else { cam.transform.position = gamePos; cam.transform.rotation = gameRot; cam.fieldOfView = gameFov; }

                    float fade = t < L8I_FADE_IN ? 1f - t / L8I_FADE_IN
                               : t < L8I_FADE_OUT0 ? 0f
                               : t < L8I_FADE_OUT0 + L8I_FADE ? (t - L8I_FADE_OUT0) / L8I_FADE
                               : 1f - (t - L8I_FADE_OUT0 - L8I_FADE) / L8I_BACK_IN;
                    L6Snowmobile.Fade(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fade)));
                    bars = Mathf.MoveTowards(bars, cutBack ? 0f : 1f, dt * 2.5f);
                    L6Snowmobile.CinemaBars(bars);
                }
                yield return null;
            }

            for (int i = 0; i < hide.Length; i++) if (hide[i] != null) hide[i].SetActive(true);
            if (cam != null) { cam.transform.position = gamePos; cam.transform.rotation = gameRot; cam.fieldOfView = gameFov; }
            L6Snowmobile.ReleaseCamera();
            L6Snowmobile.CinemaBars(0f);
            L6Snowmobile.Fade(0f);
            L8Intro.ClearAll();
            ZombieRunnerUIManager.IntroPlaying = false;
        }
    }
}
