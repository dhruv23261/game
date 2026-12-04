using UnityEngine;
using MobControl.Level;

namespace MobControl.Crowd
{
    /// <summary>
    /// Level 1's army, shared by Levels 2-8 (user: "only Level 1 feels hard — give the other levels its zombie
    /// strength and its non-stop stream"). Level 1 itself does NOT use this file and is unchanged.
    ///
    /// STRENGTH: Level 1's squad stays small (≈20, "+1" tiles only), so each bullet kills about one 1-HP zombie.
    /// The later levels' math gates (x3, x5, +25) build squads of 100+, and bullet damage grows with the squad
    /// (VolleyDamageScale / reserve power) and pierces up to 6 zombies, so a 1-HP horde melted. ArmyHp scales
    /// zombie HP by squad size over Level 1's typical squad: each bullet kills about as many as in Level 1.
    ///
    /// STREAM: Level 1's army never stops — a new row of 5 every 0.6 m it walks (3.2 m/s), green brutes in
    /// pairs every 10th row after 10 s (3 after 40 s). ArmyTick does exactly that and is used through the holds,
    /// the big-monster acts and the boss fights, where those levels used to send only a thin line.
    /// </summary>
    public partial class ZombieRoadWaveSpawner
    {
        private const float ARMY_REF_SQUAD = 20f;   // a typical Level 1 squad
        private const float ARMY_MAX_SCALE = 10f;
        private const int   ARMY_ALIVE_CAP = 320;   // phone budget (Level 4's flood cap)

        /// <summary>Running state of one Level-1-style army feed (one per act).</summary>
        private sealed class ArmyFeed
        {
            public float acc, t;
            public int rows;
        }

        /// <summary>Zombie HP scaled to the squad so a big squad does not melt the horde (1 HP at Level 1 size).</summary>
        private static int ArmyHp(int baseHp)
        {
            float scale = Mathf.Clamp(L1Squad / ARMY_REF_SQUAD, 1f, ARMY_MAX_SCALE);
            return Mathf.Max(1, Mathf.RoundToInt(baseHp * scale));
        }

        /// <summary>
        /// One frame of Level 1's endless army: a row of <see cref="L1_ARMY_COLS"/> zombies each time it has walked
        /// one row gap, spawned <paramref name="aheadZ"/> metres ahead of the squad between xMin and xMax.
        /// </summary>
        private void ArmyTick(ArmyFeed f, HordeCrowd crowd, float dt, float aheadZ, float xMin, float xMax,
                              float walk = L1_CROWD_WALK, int cap = ARMY_ALIVE_CAP, int cols = L1_ARMY_COLS)
        {
            if (f == null || crowd == null) return;
            f.t += dt;
            f.acc += walk * dt;
            if (f.acc < L1_ARMY_MIN_GAP) return;
            f.acc = 0f;
            if (crowd.AliveCount >= cap) return;

            crowd.SpawnBlock(aheadZ, 1, cols, xMin, xMax, L1_ARMY_MIN_GAP, walk, ArmyHp(1), false);
            Level2Arena.ArmyMarching = true;

            // Level 1's green brutes: a pair every 10th row after the first 10 s, three after 40 s
            if (++f.rows % 10 == 0 && f.t > 10f)
            {
                float lz = Level2Arena.LeaderZ;
                int n = f.t > 40f ? 3 : 2;
                int bruteHp = ArmyHp(L1_BRUTE_HP);
                for (int g = 0; g < n; g++)
                    crowd.SpawnBrute(new Vector3(Mathf.Lerp(xMin + 0.45f, xMax - 0.45f, g / (float)(n - 1)), 0f, lz + aheadZ + 0.5f),
                                     walk, bruteHp);
            }
        }
    }
}
