using UnityEngine;
using MobControl.Combat;
using MobControl.UI;

namespace MobControl.Level
{
    /// <summary>
    /// Level 1: the team stands still, so the gates lane is a conveyor. Every 30 m of travel a new chunk
    /// ("+N" banner / "+1" column / wooden HP crate / hero jar, see EndlessRoadManager.PopulateLevel1Chunk) is laid
    /// on a moving belt far up the right lane and rolls toward the team; anything that has passed the team is removed.
    /// Also owns the static centre barricade (it ends before the team, leaving open space to slide across).
    /// </summary>
    public class Level1Conveyor : MonoBehaviour
    {
        public static Level1Conveyor Instance { get; private set; }

        public const float SPEED = 2.4f;          // how fast the gates lane rolls toward the team (m/s)
        private const float CHUNK = 30f;
        private const float SPAWN_Z = 40f;        // a new chunk starts here (world Z, team at 0)
        private const float FIRST_CHUNK_Z = 7f;   // the opening chunk starts right in front of the team
        private const float DESPAWN_Z = -6f;

        private Transform belt;
        private GameObject divider;
        private float traveled, nextChunkAt;
        private int step;
        private bool running;

        public static Level1Conveyor Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("Level1_Conveyor");
            return go.AddComponent<Level1Conveyor>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Fresh level: empty belt, divider in place, the opening +1 column already waiting.</summary>
        public void ResetLevel()
        {
            if (belt != null) Destroy(belt.gameObject);
            belt = new GameObject("Level1_Belt").transform;
            belt.SetParent(transform, false);
            belt.position = Vector3.zero;
            if (divider == null) divider = Level1Lanes.BuildStaticDivider();
            traveled = 0f;
            step = 0;
            nextChunkAt = 0f;
            running = true;

            // opening chunk (a +1 column right in front of the team), then the first real chunk behind it
            LayChunk(-1, FIRST_CHUNK_Z);
            LayChunk(step++, FIRST_CHUNK_Z + CHUNK);
            nextChunkAt = FIRST_CHUNK_Z + 2f * CHUNK - SPAWN_Z;
        }

        /// <summary>Level 1 left: remove belt + divider.</summary>
        public void Shutdown()
        {
            running = false;
            if (belt != null) Destroy(belt.gameObject);
            if (divider != null) Destroy(divider);
            belt = null;
            divider = null;
        }

        private void LayChunk(int chunkStep, float worldZ)
        {
            var road = EndlessRoadManager.Instance;
            if (road == null || belt == null) return;
            var chunk = new GameObject("Chunk_" + chunkStep).transform;
            chunk.SetParent(belt, false);
            chunk.position = new Vector3(0f, 0f, worldZ);
            road.PopulateLevel1Chunk(chunk, chunkStep);
        }

        private void Update()
        {
            if (!running || belt == null) return;
            var ui = ZombieRunnerUIManager.Instance;
            var leader = PlayerRunnerController.Instance;
            if (ui != null && ui.CurrentState != ZombieRunnerUIManager.ScreenState.Gameplay) return;
            bool moving = leader != null && !leader.IsDead &&
                          (ui == null || (ui.IsGameActive && !ui.IsModalOpen && !ui.IsWaitingForFirstSwipe));
            if (!moving) return;
            float d = SPEED * Time.deltaTime;

            // A stopper barrel waits at the hold row: everything BEHIND it waits too, but the gates already in front
            // of it (the column the previous barrel released) keep rolling to the team.
            float heldZ = Level1Barrel.HeldZ;
            if (heldZ < float.MaxValue)
            {
                for (int i = 0; i < belt.childCount; i++)
                {
                    Transform chunk = belt.GetChild(i);
                    for (int k = 0; k < chunk.childCount; k++)
                    {
                        Transform item = chunk.GetChild(k);
                        if (item.position.z < heldZ - 0.6f && item.position.z > DESPAWN_Z - 30f)
                            item.position += Vector3.back * d;
                    }
                }
                return;
            }

            belt.position += Vector3.back * d;
            traveled += d;

            if (traveled >= nextChunkAt)
            {
                LayChunk(step++, SPAWN_Z);
                nextChunkAt += CHUNK;
            }

            // drop chunks that have fully passed the team
            for (int i = belt.childCount - 1; i >= 0; i--)
            {
                Transform c = belt.GetChild(i);
                if (c.position.z + CHUNK < DESPAWN_Z) Destroy(c.gameObject);
            }
        }
    }
}
