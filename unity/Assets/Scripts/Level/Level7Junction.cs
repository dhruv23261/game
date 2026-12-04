using UnityEngine;
using UnityEngine.Rendering;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  LEVEL 7 FINAL SCENE — THE JUNCTION (user design, replaces the shipwreck harbour that looked like Level 6):
    //  three roads join right where the squad holds.
    //    LEFT   small red zombies stream down it
    //    MIDDLE big (brute) zombies
    //    RIGHT  "+1" tiles and powers — behind a DRUM that has to be shot open first
    //  Each road runs straight for STRAIGHT metres in front of the squad, then bends away at an angle.
    //  Road geometry in course-local metres from the hold line (d = distance ahead).
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L7Junction
    {
        public const int LEFT = 0, MIDDLE = 1, RIGHT = 2;
        public static readonly float[] X0 = { -2.05f, 0f, 2.2f };          // where each road meets the hold line
        private const float ANGLE = 0f;                                      // user: all three roads straight (was 13° bend)
        public static readonly float[] SLOPE = { -Mathf.Tan(ANGLE * Mathf.Deg2Rad), 0f, Mathf.Tan(ANGLE * Mathf.Deg2Rad) };
        public const float STRAIGHT = 7f;                                    // straight run in front of the squad
        public const float WIDTH = 1.9f, LENGTH = 62f;

        /// <summary>Road <paramref name="road"/>'s centre X at distance <paramref name="d"/> ahead of the hold line.</summary>
        public static float X(int road, float d) => X0[road] + SLOPE[road] * Mathf.Max(0f, d - STRAIGHT);

        private static Material s_edge;
        private static Material Edge => s_edge != null ? s_edge : (s_edge = Level2Arena.Lit("M_L7_RoadEdge", new Color(0.9f, 0.96f, 1f), 0.15f));

        public static Transform Build(Transform course, float arenaLocalZ)
        {
            var root = new GameObject("L7_Junction").transform;
            root.SetParent(course, false);
            root.localPosition = new Vector3(0f, 0f, arenaLocalZ);
            for (int r = 0; r < 3; r++)
            {
                // straight part (from just behind the squad to the bend)
                Strip(root, new Vector3(X0[r], 0f, -1.6f), new Vector3(X0[r], 0f, STRAIGHT + 0.4f), r);
                // the long part bending away
                if (SLOPE[r] == 0f) Strip(root, new Vector3(X0[r], 0f, STRAIGHT), new Vector3(X0[r], 0f, LENGTH), r);
                else Strip(root, new Vector3(X0[r], 0f, STRAIGHT - 0.3f), new Vector3(X(r, LENGTH), 0f, LENGTH), r);
            }
            // night lamps along the roads, ice crystals in the wedges between them
            for (float d = 10f; d < LENGTH; d += 12f)
                for (int r = 0; r < 3; r += 2)
                {
                    float side = r == LEFT ? -1f : 1f;
                    Lamp(root, new Vector3(X(r, d) + side * (WIDTH * 0.5f + 0.5f), 0f, d));
                }
            // (user: road must be clear — no crystals on it, only out on the lake)
            L6Art.Crystals(root, new Vector3(-6.5f, 0f, 9f), 1.8f, 20f);
            L6Art.Crystals(root, new Vector3(6.8f, 0f, 11f), 2f, 250f);
            return root;
        }

        /// <summary>One road piece from <paramref name="a"/> to <paramref name="b"/> (local): packed-snow surface + snow ridges on both edges.</summary>
        private static void Strip(Transform root, Vector3 a, Vector3 b, int road)
        {
            Vector3 dir = b - a;
            float len = dir.magnitude;
            Quaternion yaw = Quaternion.LookRotation(dir.normalized, Vector3.up);
            Vector3 mid = (a + b) * 0.5f;
            var surf = L5Art.Prim(PrimitiveType.Quad, root, "L7_Road" + road, mid + Vector3.up * (0.02f + 0.004f * road), new Vector3(WIDTH, len, 1f),
                                  L6Art.Road, yaw * Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(surf);
            var mpb = new MaterialPropertyBlock();
            mpb.SetVector("_MainTex_ST", new Vector4(1f, len / 4f, 0f, 0f));
            surf.GetComponent<MeshRenderer>().SetPropertyBlock(mpb);
            Vector3 right = yaw * Vector3.right;
            for (int s = -1; s <= 1; s += 2)
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, root, "L7_RoadEdge", mid + right * (s * (WIDTH * 0.5f + 0.08f)) + Vector3.up * 0.1f,
                                          new Vector3(0.22f, 0.2f, len), Edge, yaw));
        }

        private static void Lamp(Transform root, Vector3 p)
        {
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cylinder, root, "L7J_LampPost", p + new Vector3(0f, 0.55f, 0f), new Vector3(0.12f, 0.55f, 0.12f), L6Art.Metal));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Quad, root, "L7J_Lamp", p + new Vector3(0f, 1.25f, 0f), new Vector3(0.9f, 0.9f, 1f), Level7Lake.Lamp, Quaternion.Euler(35f, 0f, 0f)));
        }

        /// <summary>The lakeside dressing of the endless road (berms, lamps, crystals) that would sit ON the side roads
        /// is switched off. Call when the junction is close and again once the road has stopped.</summary>
        public static void ClearRoadsideProps(Transform junction)
        {
            var rm = EndlessRoadManager.Instance;
            if (rm == null || junction == null) return;
            foreach (var t in rm.GetComponentsInChildren<Transform>(false))
            {
                string n = t.name;
                if (n != "L7_Berm" && n != "L7_LampPost" && n != "L7_Lamp" && n != "L7_Floe" && n != "L6_IceCrystals" && n != "L6_CrystalsFb") continue;
                Vector3 local = junction.InverseTransformPoint(t.position);
                if (local.z < -2f || local.z > LENGTH) continue;
                for (int r = 0; r < 3; r += 2)
                {
                    // only what actually sits on a road (straight roads stay inside the snow berms)
                    if (Mathf.Abs(local.x - X(r, local.z)) < WIDTH * 0.5f + 0.25f) { t.gameObject.SetActive(false); break; }
                }
            }
        }
    }

    /// <summary>Something (tile, drum, frozen soldier, crystal) that slides down a junction road toward the squad once armed.</summary>
    public class L7PathDrift : MonoBehaviour
    {
        public bool armed;
        public float speed = 1.6f;
        private int road;
        private float d, arenaZ;

        /// <param name="d">distance ahead of the hold line, along the road</param>
        public static L7PathDrift Place(Transform t, int road, float d, float arenaLocalZ, float speed, bool armed)
        {
            var p = t.gameObject.AddComponent<L7PathDrift>();
            p.road = road;
            p.d = d;
            p.arenaZ = arenaLocalZ;
            p.speed = speed;
            p.armed = armed;
            p.Apply();
            return p;
        }

        private void Apply()
        {
            transform.localPosition = new Vector3(L7Junction.X(road, d), 0f, arenaZ + d);
            float slope = d > L7Junction.STRAIGHT ? L7Junction.SLOPE[road] : 0f;
            transform.localRotation = Quaternion.Euler(0f, Mathf.Atan(slope) * Mathf.Rad2Deg, 0f);
        }

        private void Update()
        {
            if (!armed || !Level2Arena.Running || Level2Arena.RoadSpeed > 0.05f) return;
            d -= speed * Time.deltaTime;
            Apply();
            if (d < -6f) Destroy(gameObject);
        }
    }
}
