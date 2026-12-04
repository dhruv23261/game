using System.Collections.Generic;
using UnityEngine;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  LEVEL 8 INTRO (user: "the bosses' court", at the citadel itself): the shades of the old bosses (Grave Lord,
    //  Dune Titan, Frost Giant, Ice Behemoth) rise before the citadel gate and bow; behind it the OVERLORD's huge
    //  shape rises, its red eyes ignite, it roars and draws the shades into itself.
    //  Pieces here; the timeline is ZombieRoadWaveSpawner.L8CourtIntro. Cleared by ClearAll (Level8Citadel.ResetRun).
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L8Intro
    {
        private static readonly List<GameObject> s_all = new List<GameObject>();
        private static Material s_eye;

        public static Material Eye => s_eye != null ? s_eye : (s_eye = Level2Arena.Unlit("M_L8_Eye", new Color(1f, 0.16f, 0.08f, 1f)));

        public static GameObject Track(GameObject go) { s_all.Add(go); return go; }

        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Object.Destroy(s_all[i]);
            s_all.Clear();
        }

        /// <summary>A small glowing soul flying from a shade into the Overlord.</summary>
        public static Transform Soul(Vector3 at)
        {
            var go = Track(L5Art.Prim(PrimitiveType.Sphere, null, "L8_Soul", at, Vector3.one * 0.55f, Level8Citadel.Glow));
            L5Art.NoShadow(go);
            return go.transform;
        }
    }

    /// <summary>A boss shade for the intro: rigged model, dimly tinted in its own colour; rises, bows, sinks.</summary>
    public class L8IntroShade : MonoBehaviour
    {
        private L8Rig rig;
        private Transform visual;
        private float height;
        public Transform Head { get; private set; }

        public static L8IntroShade Spawn(Vector3 worldPos, Vector3 lookAt, string folder, float height, Color tint)
        {
            var go = L8Intro.Track(new GameObject("L8_Shade_" + folder.Replace('/', '_')));
            go.transform.position = worldPos;
            Vector3 d = lookAt - worldPos; d.y = 0f;
            go.transform.rotation = Quaternion.LookRotation(d.sqrMagnitude > 0.01f ? d : Vector3.back);
            var s = go.AddComponent<L8IntroShade>();
            s.height = height;
            s.visual = new GameObject("Visual").transform;
            s.visual.SetParent(go.transform, false);
            s.rig = new L8Rig(s.visual, folder, height, tint);
            s.rig.Tint(tint);
            s.rig.NoShadows();   // perf: five big skinned shades must not also draw into the shadow map
            foreach (var t in s.visual.GetComponentsInChildren<Transform>(true))
                if (t.name.EndsWith("Head")) { s.Head = t; break; }
            s.Tick(0f, 0f, -1f, 0f);
            return s;
        }

        public float RoarLength => rig != null ? rig.Length(L8Rig.ROAR) : 2f;

        /// <param name="rise">0 under the ground … 1 standing</param>
        /// <param name="bow">0 upright … 1 bowed toward the gate</param>
        /// <param name="roarT">seconds into the roar clip (&lt; 0: standing pose)</param>
        public void Tick(float rise, float bow, float roarT, float dt)
        {
            visual.localPosition = new Vector3(0f, -height * 1.05f * (1f - rise) - 0.25f * bow, 0f);
            visual.localRotation = Quaternion.Euler(30f * bow, 0f, 0f);
            if (rig == null) return;
            if (roarT >= 0f) rig.Pose(L8Rig.ROAR, roarT, dt);
            else rig.Pose(L8Rig.WALK, 0.25f, dt);
        }

        private void OnDestroy() => rig?.Dispose();
    }
}
