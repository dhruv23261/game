using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MobControl.Core;
using MobControl.UI;
using MobControl.Combat;

namespace MobControl.Crowd
{
    /// <summary>
    /// Structured 3-Phase Zombie Wave System:
    ///
    ///  PHASE 1 (0–10s)  → Scout Rush:    Only small fast Red zombies (2-3 at a time)
    ///  PHASE 2 (10–22s) → Mixed Assault: Small scouts + Moderate green zombies alternating
    ///  PHASE 3 (22–33s) → Heavy Push:    Large moderate packs (3-4), occasional scouts mixed in
    ///  BOSS   (33s+)    → Boss Monster emerges. Progress bar switches to Boss HP.
    /// </summary>
    public partial class ZombieRoadWaveSpawner : MonoBehaviour   // Level 2 arena routine: ZombieRoadWaveSpawner.Level2Arena.cs
    {
        public static ZombieRoadWaveSpawner Instance { get; private set; }

        [Header("Zombie Prefabs (Meshy AI 3D Assets)")]
        [SerializeField] private GameObject smallZombiePrefab;
        [SerializeField] private GameObject moderateZombiePrefab;
        [SerializeField] private GameObject bossZombiePrefab;
        [Tooltip("Level 2 Meshy plant zombie (Resources/Prefabs/Zombie_Plant). Falls back to Zombie_Moderate if missing.")]
        [SerializeField] private GameObject plantZombiePrefab;

        [Header("Road Spawning Settings")]
        [SerializeField] private float spawnAheadDistanceZ = 42.0f;
        [SerializeField] private float laneMinX = -2.0f;
        [SerializeField] private float laneMaxX = 2.0f;

        [Header("Phase Durations (seconds)")]
        [SerializeField] private float phase1Duration = 10.0f;  // Scout Rush
        [SerializeField] private float phase2Duration = 12.0f;  // Mixed Assault
        [SerializeField] private float phase3Duration = 11.0f;  // Heavy Push

        [Header("Stats Tuning")]
        [Tooltip("Small Red Zombie: high speed, 8 bullets to kill")]
        [SerializeField] private float smallZombieSpeed = 5.2f;
        [SerializeField] private int smallZombieHealth = 8;

        [Header("Level")]
        [SerializeField] private int currentLevel = 1;
        public int CurrentLevel
        {
            get => currentLevel;
            set => currentLevel = value;
        }

        [Tooltip("Moderate Green Zombie: normal walk speed, 5 bullets to kill")]
        [SerializeField] private float moderateZombieSpeed = 3.4f;
        [SerializeField] private int moderateZombieHealth = 5;

        [Tooltip("Boss Monster: slow stomp, 60 bullets to kill")]
        [SerializeField] private float bossZombieSpeed = 1.4f;
        [SerializeField] private int bossZombieHealth = 60;

        private bool isSpawningActive = false;
        private Coroutine waveCoroutine;
        private bool routinePrebuilt;   // arena routine started at level open, course built, waiting for the swipe

        private void Awake()
        {
            if (Instance == null) Instance = this;
            LoadPrefabsIfMissing();
        }

        private void Start()
        {
            RegisterZombiePools();
            ClearStrayZombies();

            if (ZombieRunnerUIManager.Instance != null &&
                ZombieRunnerUIManager.Instance.CurrentState == ZombieRunnerUIManager.ScreenState.Gameplay &&
                !ZombieRunnerUIManager.Instance.IsWaitingForFirstSwipe)
            {
                StartSpawning();
            }
        }

        // ────────────────────────────────────────────
        //  Public API
        // ────────────────────────────────────────────

        public void LoadPrefabsIfMissing()
        {
            if (smallZombiePrefab == null)
            {
                smallZombiePrefab = Resources.Load<GameObject>("Prefabs/Zombie_Small");
#if UNITY_EDITOR
                if (smallZombiePrefab == null)
                    smallZombiePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Zombie_Small.prefab");
#endif
            }
            if (moderateZombiePrefab == null)
            {
                moderateZombiePrefab = Resources.Load<GameObject>("Prefabs/Zombie_Moderate");
#if UNITY_EDITOR
                if (moderateZombiePrefab == null)
                    moderateZombiePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Zombie_Moderate.prefab");
#endif
            }
            if (bossZombiePrefab == null)
            {
                bossZombiePrefab = Resources.Load<GameObject>("Prefabs/Zombie_Boss");
#if UNITY_EDITOR
                if (bossZombiePrefab == null)
                    bossZombiePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Zombie_Boss.prefab");
#endif
            }
            if (plantZombiePrefab == null)
                plantZombiePrefab = Resources.Load<GameObject>("Prefabs/" + PLANT_ZOMBIE_TAG);
        }

        public void RegisterZombiePools()
        {
            LoadPrefabsIfMissing();
            if (ObjectPooler.Instance != null)
            {
                if (smallZombiePrefab    != null) ObjectPooler.Instance.RegisterPool("Zombie_Small",    smallZombiePrefab,    24);
                if (moderateZombiePrefab != null) ObjectPooler.Instance.RegisterPool("Zombie_Moderate", moderateZombiePrefab, 20);
                if (bossZombiePrefab     != null) ObjectPooler.Instance.RegisterPool("Zombie_Boss",     bossZombiePrefab,      6);
                if (plantZombiePrefab    != null) ObjectPooler.Instance.RegisterPool(PLANT_ZOMBIE_TAG,  plantZombiePrefab,    16);
            }
        }

        private Coroutine levelFadeRoutine;

        /// <summary>Smooth level opening: the screen starts black for the couple of frames the level is being built
        /// (art prewarm, course) and fades in — no hard cut, no visible hitch. Not a splash: ~0.45 s.</summary>
        private IEnumerator LevelOpenFade()
        {
            MobControl.Level.L6Snowmobile.Fade(1f);
            yield return null;
            yield return null;                                   // let the heavy first frames pass under the black
            const float DUR = 0.45f;
            float t = 0f;
            while (t < DUR)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);   // a long hitch frame doesn't skip the fade
                MobControl.Level.L6Snowmobile.Fade(1f - Mathf.SmoothStep(0f, 1f, t / DUR));
                yield return null;
            }
            MobControl.Level.L6Snowmobile.Fade(0f);
            levelFadeRoutine = null;
        }

        public void PrepareForLevelStart()
        {
            StopSpawning();
            ClearStrayZombies();
            l1Horde.Clear();
            if (HordeCrowd.Instance != null) HordeCrowd.Instance.Clear();
            foreach (var g in Object.FindObjectsByType<MobControl.Level.LaneGiant>()) if (g != null) Destroy(g.gameObject);

            // Level 1: nothing stands on the road at the start — the game starts first, then the horde walks in
            // from far up the road. Only the crowd art is prepared here (baked once, before the first swipe).
            if (MobControl.Level.PowerStripManager.IsActive)
            {
                LoadPrefabsIfMissing();
                var crowd = HordeCrowd.Ensure();
                crowd.OnLeak = () => l1Mercy = Mathf.Min(1f, l1Mercy + 0.04f);
                crowd.EnsureBaked(smallZombiePrefab);
                bool arena = (currentLevel == 3 || currentLevel == 4 || currentLevel == 5 || currentLevel == 6 || currentLevel == 7 || currentLevel == 8 || currentLevel == 9 || currentLevel == 10 || currentLevel == 11 || currentLevel == 12) && MobControl.Level.Level2Arena.IsActive;
                // Level 2 blocks spawn nearer (no long far-up-the-road march); Level 1 keeps its original 34 m
                crowd.EntryRushZ = arena ? L2A_ENTRY_RUSH_Z : 34f;
                if (arena)
                {
                    crowd.ClampMinX = MobControl.Level.Level2Arena.FIELD_MIN_X;
                    crowd.ClampMaxX = MobControl.Level.Level2Arena.FIELD_MAX_X;
                    MobControl.Level.Level2Arena.ResetRun();
                    MobControl.Level.Level3Bridge.ResetRun();
                    MobControl.Level.Level4Graveyard.ResetRun();
                    MobControl.Level.Level5Desert.ResetRun();
                    MobControl.Level.Level6Frost.ResetRun();
                    MobControl.Level.Level7Lake.ResetRun();
                    MobControl.Level.Level8Citadel.ResetRun();
                    MobControl.Level.Level9Jungle.ResetRun();
                    MobControl.Level.Level10Ruins.ResetRun();
                    MobControl.Level.Level11Castle.ResetRun();
                    PreloadLevelArt(currentLevel);
                    MobControl.Combat.PlayerMobVisualController.HoldStill = false;   // walks up the road until the stop line
                    // like Level 1: the whole course (gates, zombies, barrels, bosses) is laid out the moment the level
                    // opens; the routine then waits in WaitForFirstSwipe and the swipe just lets it run
                    isSpawningActive = true;
                    routinePrebuilt = true;
                    waveCoroutine = StartCoroutine(StructuredWaveRoutine());
                }
                else PrefillArmyLane();   // Level 1: the enemy lane is already full of marching red army when the level opens
            }

            // last: the level resets above clear the overlay. Level 8's intro opens from black itself.
            if (levelFadeRoutine != null) StopCoroutine(levelFadeRoutine);
            levelFadeRoutine = currentLevel == 9 ? null : StartCoroutine(LevelOpenFade());
        }

        // ── Level 1 instanced "red carpet" (HordeCrowd): packed blocks of the HQ red zombies, like the ad ──
        private const float L1_CROWD_X_MIN = MobControl.Level.Level1Lanes.PLAYER_LANE_MIN + 0.3f;   // hostile blocks: the squad's lane
        private const float L1_CROWD_X_MAX = MobControl.Level.Level1Lanes.PLAYER_LANE_MAX - 0.3f;
        private const int   L1_CROWD_COLS = 7;        // shoulder to shoulder across the lane
        private const float L1_CROWD_ROW_GAP = 0.5f;  // rows packed tight: a solid red carpet
        private const float L1_CROWD_WALK = 3.2f;     // walk speed (the level 1 world stands still)
        private const float L1_FIRST_BLOCK_Z = 40f;   // first block appears up the road right after the swipe

        /// <summary>
        /// One packed block of the red carpet (full lane width, rows shoulder to shoulder) walking in from far up
        /// the road. Its length is sized to what the squad can kill in <paramref name="blockSeconds"/>
        /// (bigger squad → longer carpet; after losses it shrinks for a while). Falls back to GameObject packs.
        /// </summary>
        private void L1Block(int minRows, int maxRows, int maxAlive, float blockSeconds, float? atZ = null,
                             float xMin = L1_CROWD_X_MIN, float xMax = L1_CROWD_X_MAX, int cols = L1_CROWD_COLS)
        {
            if (!HordeCrowd.Ready) { L1DirectedPack(5, 12, 24); return; }
            var crowd = HordeCrowd.Instance;
            L1UpdateMercy();
            int alive = crowd.AliveCount;
            if (alive >= maxAlive) return;

            float killable = L1Dps() * blockSeconds;                          // HP 1: kills ≈ connecting bullets
            int rows = Mathf.RoundToInt(killable * Mathf.Lerp(1f, 0.55f, l1Mercy) / cols);
            rows = Mathf.Clamp(rows, minRows, maxRows);
            rows = Mathf.Min(rows, (maxAlive - alive) / cols);
            if (rows <= 0) return;

            float z = atZ ?? (L1_FAR_SPAWN_Z + Random.Range(0f, 2f));
            float speed = L1_CROWD_WALK * Random.Range(0.95f, 1.05f);        // one speed per block: stays packed
            crowd.SpawnBlock(z, rows, cols, xMin, xMax, L1_CROWD_ROW_GAP, speed, 1);
        }

        /// <summary>Pulls a level's monster and prop art into memory while the level opens, so nothing is read from
        /// storage in the middle of a fight (each first appearance used to freeze the game for a moment).</summary>
        private static void PreloadLevelArt(int content)
        {
            if (content == 5)
            {
                // Level 4 Grave Lord: own model if present, else the Level 3 brute in a ghostly skin
                Resources.LoadAll("Level3/Brute");
                MobControl.Level.L8Rig.Prewarm("Level4/GraveLord", 4.1f);
            }
            if (content == 5) Resources.LoadAll("Level4");   // ghoul rig, castle front + door: no hitch when they appear
            if (content == 6) Resources.LoadAll("Level5");   // desert props: camp, tower, cart, sandbags, rocks, palms, gate
            if (content == 7 || content == 8 || content == 9) Resources.LoadAll("Level6");
            if (content == 8) Resources.LoadAll("Level7");
            // Level 6 borrows the Level 7 yeti for its 3-yeti act; Level 7 has 3 of its own: measure it once, now
            if (content == 7 || content == 8) { Resources.LoadAll("Level7/Yeti"); MobControl.Level.L7Yeti.Prewarm(); }
            if (content == 9)
            {
                Resources.LoadAll("Level8");
                Resources.LoadAll("Level3/Brute");
                Resources.LoadAll("Level7/Behemoth");
                MobControl.Level.L8Rig.Prewarm("Level8/Overlord", 4.2f);
                MobControl.Level.L8Rig.Prewarm("Level8/Demon", 5.4f);
                // the intro's shades (the old bosses + the giant Overlord) — sizes must match L8CourtIntro exactly
                MobControl.Level.L8Rig.Prewarm("Level8/Overlord", 18f);
                MobControl.Level.L8Rig.Prewarm("Level4/GraveLord", 4.6f);
                MobControl.Level.L8Rig.Prewarm("Level3/Brute", 4.8f);
                MobControl.Level.L8Rig.Prewarm("Level6/Giant", 5.6f);
                MobControl.Level.L8Rig.Prewarm("Level7/Behemoth", 5.6f);
            }
            if (content == 11 || content == 12)
            {
                Resources.LoadAll("Level9/RedEnemy");
                Resources.LoadAll("Level9/BossBrute");        // both bosses spawn mid-level: load them now, no hitch
                Resources.LoadAll("Level9/BossMutantRed");
                if (content == 12) Resources.LoadAll("Level9/BossMutantGreen");   // Level 11's second boss
            }
            if (content == 10)
            {
                Resources.LoadAll("Level9/Heroes");
                Resources.LoadAll("Level9/BossMutantGreen");   // the boss (spawns mid-level: load it now, no hitch)
                Resources.LoadAll("Level9/RedEnemy");
                MobControl.Level.J9Altar.Prewarm(3.0f);   // the three podium monsters (stand-ins until the Meshy ones are rigged)
            }
            if (content == 8)
            {
                MobControl.Level.L8Rig.Prewarm("Level7/Behemoth", MobControl.Level.L7Behemoth.HEIGHT);   // the boss (was a stale 4.4)
                MobControl.Level.L8Rig.Prewarm("Level7/Behemoth", 9f);                                    // the intro's silhouette
            }
        }

        public void ResetAndStartSpawning()
        {
            PrepareForLevelStart();
            if (ZombieRunnerUIManager.Instance != null && ZombieRunnerUIManager.Instance.IsWaitingForFirstSwipe)
                return;
            StartSpawning();
        }

        public void ClearStrayZombies()
        {
            MobUnit[] mobs = Object.FindObjectsByType<MobUnit>(FindObjectsInactive.Include);
            foreach (var mob in mobs)
            {
                if (mob != null && mob.Team == MobTeam.Enemy)
                {
                    if (ObjectPooler.Instance != null && ObjectPooler.Instance.HasPool(mob.PoolTag))
                        ObjectPooler.Instance.ReturnToPool(mob.PoolTag, mob.gameObject);
                    else
                        Destroy(mob.gameObject);
                }
            }

            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include))
            {
                if (go != null && (go.name.StartsWith("Preview_Zombie_") ||
                                   go.name.StartsWith("Zombie_Small")    ||
                                   go.name.StartsWith("Zombie_Moderate") ||
                                   go.name.StartsWith("Zombie_Boss")     ||
                                   go.name.StartsWith("Zombie_Plant")     ||
                                   go.name.StartsWith("Level2_FlyingWyvernDragon")))
                    Destroy(go);
            }
        }

        public void StartSpawning()
        {
            // arena level already built at level open and waiting for the swipe: let it run, don't rebuild it
            if (routinePrebuilt && isSpawningActive && waveCoroutine != null) { routinePrebuilt = false; return; }
            routinePrebuilt = false;
            if (waveCoroutine != null) StopCoroutine(waveCoroutine);
            isSpawningActive = true;
            waveCoroutine = StartCoroutine(StructuredWaveRoutine());
        }

        /// <summary>Holds a level routine (after it has laid out its course) until the player's first swipe.</summary>
        private IEnumerator WaitForFirstSwipe()
        {
            if (!routinePrebuilt) yield break;   // started by the swipe itself: nothing to wait for
            // StartMission raises "waiting for swipe" only after the course is built: let it finish first
            yield return null;
            while (isSpawningActive)
            {
                var ui = ZombieRunnerUIManager.Instance;
                if (ui == null || !ui.IsWaitingForFirstSwipe) yield break;
                yield return null;
            }
        }

        public void StopSpawning()
        {
            isSpawningActive = false;
            routinePrebuilt = false;
            if (l1ArmyRoutine != null) { StopCoroutine(l1ArmyRoutine); l1ArmyRoutine = null; }
            if (l1GreenRoutine != null) { StopCoroutine(l1GreenRoutine); l1GreenRoutine = null; }
            if (waveCoroutine != null)
            {
                StopCoroutine(waveCoroutine);
                waveCoroutine = null;
            }
        }

        // ════════════════════════════════════════════════
        //  MAIN WAVE ROUTINE  (3 phases → Boss)
        // ════════════════════════════════════════════════

        private IEnumerator StructuredWaveRoutine()
        {
            float totalDuration = phase1Duration + phase2Duration + phase3Duration;

            if (currentLevel == 2)
            {
                yield return Level2WaveRoutine(totalDuration);
                yield break;
            }
            if (currentLevel == 3 && MobControl.Level.Level2Arena.IsActive)
            {
                yield return Level2ArenaRoutine();   // Level 2 "Explosive Highway"
                yield break;
            }
            if (currentLevel == 4 && MobControl.Level.Level3Bridge.IsActive)
            {
                yield return Level3BridgeRoutine();   // Level 3 "Bridge Collapse"
                yield break;
            }
            if (currentLevel == 5 && MobControl.Level.Level4Graveyard.IsActive)
            {
                yield return Level4GraveyardRoutine();   // Level 4 "Haunted Graveyard"
                yield break;
            }
            if (currentLevel == 6 && MobControl.Level.Level5Desert.IsActive)
            {
                yield return Level5DesertRoutine();   // Level 5 "Sandstorm / Dune Titan"
                yield break;
            }
            if (currentLevel == 7 && MobControl.Level.Level6Frost.IsActive)
            {
                yield return Level6FrostRoutine();   // Level 6 "Frozen Avalanche Pass"
                yield break;
            }
            if (currentLevel == 8 && MobControl.Level.Level7Lake.IsActive)
            {
                yield return Level7LakeRoutine();   // Level 7 "Frozen Lake"
                yield break;
            }
            if (currentLevel == 9 && MobControl.Level.Level8Citadel.IsActive)
            {
                yield return Level8FinalRoutine();   // Level 8 final boss "The Overlord"
                yield break;
            }
            if ((currentLevel == 11 || currentLevel == 12) && MobControl.Level.Level10Ruins.IsActive)
            {
                yield return Level10RuinsRoutine(currentLevel == 12);   // World 2, Level 10 "Ruined Highway" / Level 11 "Castle Gate"
                yield break;
            }
            if (currentLevel == 10 && MobControl.Level.Level9Jungle.IsActive)
            {
                yield return Level9JungleRoutine();   // World 2, Level 9 "Temple Bridge"
                yield break;
            }

            // 1-second breathing space before first wave
            yield return new WaitForSeconds(1.0f);

            // Spawn 3 initial scouts right ahead so player immediately sees enemies
            SpawnSingleZombie("Zombie_Small", smallZombieSpeed, smallZombieHealth,  0.0f, 18.0f);
            SpawnSingleZombie("Zombie_Small", smallZombieSpeed, smallZombieHealth, -1.2f, 22.0f);
            SpawnSingleZombie("Zombie_Small", smallZombieSpeed, smallZombieHealth,  1.2f, 26.0f);

            // ── PHASE 1: Scout Rush (only small red zombies) ──────────────────────
            yield return RunPhase(
                phaseName:        "Phase1_ScoutRush",
                phaseDuration:    phase1Duration,
                totalDuration:    totalDuration,
                phaseStartOffset: 0f,
                spawnInterval:    new Vector2(2.2f, 3.2f),
                spawnAction:      SpawnPhase1Wave
            );

            // ── PHASE 2: Mixed Assault (scouts + moderate alternating) ────────────
            yield return RunPhase(
                phaseName:        "Phase2_MixedAssault",
                phaseDuration:    phase2Duration,
                totalDuration:    totalDuration,
                phaseStartOffset: phase1Duration,
                spawnInterval:    new Vector2(1.8f, 2.6f),
                spawnAction:      SpawnPhase2Wave
            );

            // ── PHASE 3: Heavy Push (large moderate packs) ───────────────────────
            yield return RunPhase(
                phaseName:        "Phase3_HeavyPush",
                phaseDuration:    phase3Duration,
                totalDuration:    totalDuration,
                phaseStartOffset: phase1Duration + phase2Duration,
                spawnInterval:    new Vector2(1.4f, 2.0f),
                spawnAction:      SpawnPhase3Wave
            );

            // ── ALL PHASES DONE: Release the Boss Monster ─────────────────────────
            Debug.Log("[ZombieRoadWaveSpawner] All 3 phases complete! Releasing Boss Monster!");

            if (ZombieRunnerUIManager.Instance != null)
            {
                ZombieRunnerUIManager.Instance.UpdateWaveProgress(1.0f);
                ZombieRunnerUIManager.Instance.TriggerBossAlert();
            }

            yield return new WaitForSeconds(1.2f);

            // Boss spawns 75m ahead, slow stomp down the road
            GameObject bossObj = SpawnSingleZombie("Zombie_Boss", bossZombieSpeed, bossZombieHealth, 0f, 75.0f);
            if (bossObj != null)
            {
                MobUnit bossUnit = bossObj.GetComponent<MobUnit>();
                if (bossUnit != null && ZombieRunnerUIManager.Instance != null)
                    ZombieRunnerUIManager.Instance.OnBossSpawned(bossUnit, bossZombieHealth);
            }
        }

        // ════════════════════════════════════════════════
        //  LEVEL 2 — "Overgrown Highway"
        //  NOT harder than level 1 — just NEW things to see:
        //   • Plant Zombies (Meshy vine walkers) are the main enemy — slow, few hits
        //   • zombies arrive in shapes (side-by-side rows, flank pairs, single-file lines)
        //   • a Wyvern dragon flies over in phase 2, and a pair of them in phase 3 (shoot for bonus coins)
        //  Spawn gaps are longer and groups smaller than level 1.
        // ════════════════════════════════════════════════
        public const string PLANT_ZOMBIE_TAG = "Zombie_Plant";
        private float L2PlantSpeed    => moderateZombieSpeed * 0.85f;
        private const int L2PlantHealth = 4;
        private float L2SmallSpeed    => smallZombieSpeed * 0.9f;
        private int   L2SmallHealth   => Mathf.Max(4, smallZombieHealth - 2);

        private string PlantTag => (plantZombiePrefab != null) ? PLANT_ZOMBIE_TAG : "Zombie_Moderate";

        private IEnumerator Level2WaveRoutine(float totalDuration)
        {
            if (MobControl.Level.PowerStripManager.IsActive)
            {
                yield return Level1LaneRoutine();
                yield break;
            }

            yield return new WaitForSeconds(1.0f);

            // Opening: a row of 3 plant zombies shuffling out of the overgrowth
            SpawnLevel2Row(3, 22.0f);

            // Phase 1: plant zombies in rows and loose pairs
            yield return RunPhase(
                phaseName: "L2_Phase1_Sprouting",
                phaseDuration: phase1Duration,
                totalDuration: totalDuration,
                phaseStartOffset: 0f,
                spawnInterval: new Vector2(2.6f, 3.4f),
                spawnAction: SpawnLevel2Phase1Wave
            );

            // Phase 2: mixed plant / scout groups

            yield return RunPhase(
                phaseName: "L2_Phase2_WyvernSkies",
                phaseDuration: phase2Duration,
                totalDuration: totalDuration,
                phaseStartOffset: phase1Duration,
                spawnInterval: new Vector2(2.4f, 3.2f),
                spawnAction: SpawnLevel2Phase2Wave
            );

            // Phase 3: plant rows advance

            yield return RunPhase(
                phaseName: "L2_Phase3_Overgrowth",
                phaseDuration: phase3Duration,
                totalDuration: totalDuration,
                phaseStartOffset: phase1Duration + phase2Duration,
                spawnInterval: new Vector2(2.2f, 3.0f),
                spawnAction: SpawnLevel2Phase3Wave
            );

            // Boss arrives flanked by two plant zombies (same boss HP as level 1)
            if (ZombieRunnerUIManager.Instance != null)
            {
                ZombieRunnerUIManager.Instance.UpdateWaveProgress(1.0f);
                ZombieRunnerUIManager.Instance.TriggerBossAlert();
            }

            yield return new WaitForSeconds(1.2f);

            GameObject bossObj = SpawnSingleZombie("Zombie_Boss", bossZombieSpeed, bossZombieHealth, 0f, 75.0f);
            SpawnSingleZombie(PlantTag, L2PlantSpeed * 0.6f, L2PlantHealth, -2.0f, 72.0f);
            SpawnSingleZombie(PlantTag, L2PlantSpeed * 0.6f, L2PlantHealth,  2.0f, 72.0f);
            if (bossObj != null)
            {
                MobUnit bossUnit = bossObj.GetComponent<MobUnit>();
                if (bossUnit != null && ZombieRunnerUIManager.Instance != null)
                    ZombieRunnerUIManager.Instance.OnBossSpawned(bossUnit, bossZombieHealth);
            }
        }

        // ════════════════════════════════════════════════════════════════
        //  LEVEL 1 — "+1 lane" (Mob Control ad style), ~60 s of waves + boss ≈ 75-90 s total
        //   0-16 s   Wave 1: packs of the red HQ zombies
        //  16-31 s   Wave 2: bigger red packs + plant-zombie rows
        //  ~31 s     Mini boss: Green Monster brute (big HP number, HP sized to the squad)
        //  33-58 s   Wave 3: huge red swarms
        //  ~59 s     Final boss: Red Devil (HP sized to the squad) + a trickle of packs until it dies
        //  Pack sizes come from an adaptive director (L1DirectedPack): hard but fair, never a flood.
        //  The horde stays left of the +1 lane (X ≤ 1.05) — farming the lane means not shooting the horde.
        // ════════════════════════════════════════════════════════════════
        public const string HORDE_TAG = "Zombie_Small";   // the original HQ Meshy red zombie
        public const string L1_MONSTER_TAG = "Zombie_L1Monster";

        private const float L1_PRE_BOSS = 58f;            // progress-bar length (seconds of waves before the boss)
        private const int   L1_HORDE_HP = 2;            // ad-style: lots of enemies that drop fast
        // brute / boss HP are sized at spawn from the squad's firepower (see L1Dps)
        private const int   L1_BRUTE_DAMAGE = 3;          // soldiers lost per brute punch
        private const int   L2LaneBossHitDamage = 6;      // soldiers lost per boss smash
        private const float L2LaneHordeMaxX = 1.05f;      // horde stays left of the +1 lane
        private const float L1_BIG_SPAWN_Z = 58f;         // big monsters walk in from the distance (bullet range is 30 m)
        private const float L1_FAR_SPAWN_Z = 58f;         // packs appear far up the road and walk in — no pop-in near the squad
        // MobUnit speed is scaled ×0.32 on level 1 and the road adds 1.8 m/s: 8 → ~4.4 m/s, 5.5 → ~3.6 m/s on screen
        private const float L1_BRUTE_SPEED = 8.0f;        // green brute strides in quickly instead of lagging behind
        private const float L1_BOSS_SPEED = 5.5f;

        // Opening formation (Mob Control style): blocks of zombies in straight lines, standing still until the
        // first swipe, then the whole wall marches at the squad. One-hit kills so the first volley mows the front row.
        private const int   L1_FORMATION_COLS = 5;
        private const int   L1_FORMATION_FRONT_ROWS = 8;
        private const int   L1_FORMATION_BACK_ROWS = 4;
        private const float L1_FORMATION_FRONT_Z = 24f;
        private const float L1_FORMATION_BACK_Z = 44f;
        private const float L1_FORMATION_ROW_GAP = 1.15f;

        private void SpawnOpeningFormation()
        {
            SpawnFormationBlock(L1_FORMATION_FRONT_Z, L1_FORMATION_FRONT_ROWS);
            SpawnFormationBlock(L1_FORMATION_BACK_Z, L1_FORMATION_BACK_ROWS);
        }

        private void SpawnFormationBlock(float z0, int rows)
        {
            float minX = laneMinX - 0.3f, maxX = L2LaneHordeMaxX;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < L1_FORMATION_COLS; c++)
                {
                    float t = c / (float)(L1_FORMATION_COLS - 1);
                    float x = Mathf.Lerp(minX, maxX, t) + ((r % 2 == 1) ? 0.12f : -0.12f);
                    float z = z0 + r * L1_FORMATION_ROW_GAP;
                    GameObject go = SpawnSingleZombie(HORDE_TAG, L1HordeSpeed, 1, Mathf.Clamp(x, minX, maxX), z);
                    MobUnit mu = go != null ? go.GetComponent<MobUnit>() : null;
                    if (mu != null) l1Horde.Add(mu);
                }
            }
        }

        private float L2LaneMaxX => MobControl.Level.PowerStripManager.IsActive ? L2LaneHordeMaxX : laneMaxX;
        private float L1HordeSpeed => smallZombieSpeed * 0.78f;   // a beat slower: time to aim

        private float l1HeroHeight = -1f;

        private void EnsureLevel1Pools()
        {
            if (ObjectPooler.Instance == null) return;
            if (bossZombiePrefab != null && !ObjectPooler.Instance.HasPool(L1_MONSTER_TAG))
                ObjectPooler.Instance.RegisterPool(L1_MONSTER_TAG, bossZombiePrefab, 5);   // groups of 2-3 green giants + the red boss
            // load the Mixamo models/clips/textures now, not on the first spawn mid-fight (that was a visible hitch)
            MobControl.Level.Level1Monsters.LoadMixamo("GreenMonster");
            MobControl.Level.Level1Monsters.LoadMixamo("RedDevil");
        }

        /// <summary>Monster sizes are relative to the hero so they read right whatever the model scale is.</summary>
        private float HeroHeight()
        {
            if (l1HeroHeight > 0f) return l1HeroHeight;
            float h = 1.6f;
            var p = PlayerRunnerController.Instance;
            if (p != null)
            {
                // body mesh only (skip gun, health bars, badges)
                bool any = false; Bounds b = default;
                foreach (var smr in p.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (smr == null || !smr.enabled) continue;
                    if (!any) { b = smr.bounds; any = true; } else b.Encapsulate(smr.bounds);
                }
                if (any && b.size.y > 0.3f) h = b.size.y;
            }
            l1HeroHeight = Mathf.Clamp(h, 0.8f, 3f);
            return l1HeroHeight;
        }

        // ════════════════════════════════════════════════════════════════
        //  LEVEL 1 FLOW (user design, reference ads):
        //  The team holds its spot in its own lane behind the concrete barricade. Everything comes TO it:
        //  the road rolls in steadily, so the "+N" gates, crates and hero jars arrive on their own, and the
        //  waves of red army (some led by a giant) walk straight at the team down its lane. Whatever reaches
        //  the team kills soldiers. The left lane is the rest of the red army marching past behind the barricade.
        //  Clear the 5th wave = win.
        // ════════════════════════════════════════════════════════════════
        // ~45 s level (user): 3 short waves (~12 s each, the endless army means a wave rarely "empties", so the cap
        // is what really times it) + quick breaks, then the Red giant finale sized to die in ~15 s of fire.
        private const int   L1_WAVES = 3;
        private const float L1_ROAD_SPEED = 0f;            // the world stands still: the team holds its spot, things walk / roll to it
        private const float L1_WAVE_BREAK = 1.2f;          // breather between waves
        private const float L1_WAVE_MAX_TIME = 12f;        // a wave never stalls the level (keeps Level 1 ~45 s)
        private const float L1_WAVE_SPAWN_Z = 85f;          // far up the road, in the haze: blocks walk IN, no pop-in
        private const float L1_FIRST_WAVE_Z = 72f;
        private const float L1_GIANT_SPEED = 9f;           // x0.32 (level 1 scale) = about 2.9 m/s: walks in with its army
        private const float L1_GIANT_START_Z = 34f;   // giants enter up the road and walk the whole way in slowly (no running)
        private const float L1_BRUTE_CHARGE_SPEED = 1.5f;   // green giant: slow heavy walk the whole way
        private const float L1_BOSS_CHARGE_SPEED = 1.4f;
        private Coroutine l1ArmyRoutine;

        private IEnumerator Level1LaneRoutine()
        {
            EnsureLevel1Pools();
            l1HeroHeight = -1f;
            l1Mercy = 0f;
            l1LastSquad = L1Squad;
            L1SetRoadSpeed(L1_ROAD_SPEED);

            bool crowd = HordeCrowd.Ready;
            if (crowd)
            {
                // left lane: the endless red army (it was never started before, so the lane went empty between waves)
                if (l1ArmyRoutine != null) StopCoroutine(l1ArmyRoutine);
                l1ArmyRoutine = StartCoroutine(Level1ArmyLaneRoutine());
                // after the opening seconds: smaller green giants in groups of 2-3, every now and then
                l1FinalWave = false;
                l1Greens.Clear();
                if (l1GreenRoutine != null) StopCoroutine(l1GreenRoutine);
                l1GreenRoutine = StartCoroutine(Level1GreenGroupRoutine());
                // enemies leave the divider at its open end and go for the team wherever it stands
                HordeCrowd.Instance.ClampMinX = MobControl.Level.Level1Lanes.ROAM_MIN_X;
                HordeCrowd.Instance.ClampMaxX = MobControl.Level.Level1Lanes.ROAM_MAX_X;
            }

            for (int w = 1; w <= L1_WAVES && isSpawningActive; w++)
            {
                if (w == L1_WAVES) l1FinalWave = true;   // the red giant is the finale: no more green groups
                ZombieRunnerUIManager.Instance?.ShowMultiplierPop(w == L1_WAVES ? "FINAL WAVE" : "WAVE " + w);
                yield return L1RunWave(w, crowd);
                if (!isSpawningActive) yield break;
                ZombieRunnerUIManager.Instance?.UpdateWaveProgress(w / (float)L1_WAVES);
                if (w < L1_WAVES) yield return L1WaitActive(L1_WAVE_BREAK);
            }

            if (!isSpawningActive) yield break;
            yield return L1WaitActive(0.8f);
            var leader = PlayerRunnerController.Instance;
            if (isSpawningActive && leader != null && !leader.IsDead)
                ZombieRunnerUIManager.Instance?.TriggerVictory();
        }

        /// <summary>
        /// One wave down the team's lane: (wave+1) packed red blocks one every ~3 s, sized to the team's firepower;
        /// waves 2 and 4 are led by the Green giant, the final wave by the Red giant (big HP numbers).
        /// Ends when every wave enemy is dead (or reached the team), or after a cap.
        /// </summary>
        private IEnumerator L1RunWave(int wave, bool crowd)
        {
            int blocks = 1 + wave;                              // 2, 3, 4 blocks — all land inside the 12 s wave
            int minRows = 2 + wave, maxRows = 4 + 2 * wave;     // smaller blocks so each wave clears quickly
            float t = 0f, nextBlock = 0f;
            int spawned = 0;
            GameObject giant = null;

            bool hasGiant = wave == L1_WAVES;   // only the RED giant here, as the final (green ones come in groups: Level1GreenGroupRoutine)
            if (hasGiant)
            {
                bool final = wave == L1_WAVES;
                // tough enough to reach the team and fight there: every bullet in the lane hits a giant, so it needs
                // ~14 s (green) / ~28 s (red) of the squad's estimated fire
                int hp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * (final ? 12f : 11f)), final ? 600 : 300, final ? 6000 : 4000);
                giant = SpawnBigMonster(final ? MobControl.Level.MonsterKind.Tyrant : MobControl.Level.MonsterKind.Brute,
                                        hp, final ? L2LaneBossHitDamage : L1_BRUTE_DAMAGE, L1_GIANT_SPEED,
                                        (MobControl.Level.Level1Lanes.ARMY_MIN_X + MobControl.Level.Level1Lanes.ARMY_MAX_X) * 0.5f);   // the enemy lane
                if (giant != null)
                {
                    // starts close enough to be in the fight soon, then charges the team and keeps smashing it
                    Vector3 gp = giant.transform.position;
                    gp.z = (PlayerRunnerController.Instance != null ? PlayerRunnerController.Instance.transform.position.z : 0f) + L1_GIANT_START_Z;
                    giant.transform.position = gp;
                    var skin = giant.GetComponent<MobControl.Level.MonsterSkin>();
                    if (skin != null) skin.EnableCharge(final ? L1_BOSS_CHARGE_SPEED : L1_BRUTE_CHARGE_SPEED,
                                                        final ? L2LaneBossHitDamage : L1_BRUTE_DAMAGE);
                    var gu = giant.GetComponent<MobUnit>();
                    if (gu != null) BossHpCounter.Attach(gu, hp);
                }
            }

            // the giant walks in slowly from far away: its wave lasts until it is dead (never "won" with it standing there)
            while (isSpawningActive && (t < L1_WAVE_MAX_TIME || (giant != null && giant.activeInHierarchy &&
                                                                 giant.GetComponent<MobUnit>() != null && !giant.GetComponent<MobUnit>().IsDead)))
            {
                if (L1Paused()) { yield return null; continue; }
                t += Time.deltaTime;

                if (spawned < blocks && t >= nextBlock)
                {
                    spawned++;
                    nextBlock = t + Random.Range(2.2f, 2.8f);
                    // the very first block of the level starts close so the fight begins straight away
                    float bz = (wave == 1 && spawned == 1) ? L1_FIRST_WAVE_Z : L1_WAVE_SPAWN_Z;
                    if (crowd) L1Block(minRows, maxRows, 900, 3.2f, bz,
                                        MobControl.Level.Level1Lanes.ARMY_MIN_X, MobControl.Level.Level1Lanes.ARMY_MAX_X, 5);   // enemy lane
                    else L1DirectedPack(4 + wave, 8 + 2 * wave, 40);
                }

                MobUnit gm = giant != null ? giant.GetComponent<MobUnit>() : null;
                bool giantAlive = giant != null && giant.activeInHierarchy && gm != null && !gm.IsDead;
                int alive = crowd ? HordeCrowd.Instance.AliveCount : L1HordeAlive();
                if (spawned >= blocks && alive == 0 && !giantAlive && t > 2f &&
                    (wave < L1_WAVES || L1GreensAlive() == 0)) yield break;   // wave wiped out (final: green stragglers too)
                yield return null;
            }
        }

        // ── LEFT lane: the red army marching non-stop at the team's base (instanced, cheap) ──
        // HOSTILE (user): every zombie that reaches the base line takes a soldier; with no soldiers left it hurts the
        // leader → game over. The flow never runs dry; its density follows the squad's firepower (bigger squad =
        // thicker army). Rows are skipped while a wave block is passing the spawn point, so the two never overlap.
        private const float L1_ARMY_SPAWN_Z = 85f;
        private const int   L1_ARMY_COLS = 5;               // same full force as before (user)
        private const int   L1_BRUTE_HP = 6;               // big GREEN zombie in the army (red ones have 1)
        private const float L1_ARMY_MIN_GAP = 0.6f, L1_ARMY_MAX_GAP = 4f;
        private const float L1_ARMY_SHARE = 0.35f;        // share of the squad's kill rate the army demands
        private const float L1_ARMY_PREFILL_FROM_Z = 30f; // at the start the army stands well up the road, past the first barrel

        /// <summary>Row spacing of the army for the squad's current firepower.</summary>
        private float L1ArmyGap()
        {
            return L1_ARMY_MIN_GAP;   // fixed dense rows, exactly the earlier force (user: do not thin it)
        }

        /// <summary>Lays the marching army down the enemy lane at once (shown at full size, standing until the swipe).</summary>
        private void PrefillArmyLane()
        {
            var crowd = HordeCrowd.Instance;
            if (crowd == null || !HordeCrowd.Ready) return;
            float lz = PlayerRunnerController.Instance != null ? PlayerRunnerController.Instance.transform.position.z : 0f;
            float gap = L1ArmyGap();
            float z = L1_ARMY_PREFILL_FROM_Z;
            int row = 0;
            while (z < L1_ARMY_SPAWN_Z)
            {
                float jitterRow = (row % 2 == 1) ? 0.5f : 0f;
                for (int c = 0; c < L1_ARMY_COLS; c++)
                {
                    float t = (c + jitterRow * 0.5f) / (L1_ARMY_COLS - 1 + jitterRow * 0.5f);
                    float x = Mathf.Lerp(MobControl.Level.Level1Lanes.ARMY_MIN_X, MobControl.Level.Level1Lanes.ARMY_MAX_X, Mathf.Clamp01(t))
                              + Random.Range(-0.05f, 0.05f);
                    crowd.Spawn(new Vector3(x, 0f, lz + z + Random.Range(-0.06f, 0.06f)), L1_CROWD_WALK, 1, false, true);
                }
                row++;
                // same spacing the moving army has: wider where it still jogs in from the distance
                z += z > crowd.EntryRushZ ? gap * crowd.EntryRushMul : gap;
            }
        }

        private IEnumerator Level1ArmyLaneRoutine()
        {
            var crowd = HordeCrowd.Instance;
            float acc = 0f;
            int rows = 0;
            float played = 0f;
            while (isSpawningActive && crowd != null)
            {
                var ui = ZombieRunnerUIManager.Instance;
                if (L1Paused() || (ui != null && (!ui.IsGameActive || ui.IsWaitingForFirstSwipe))) { yield return null; continue; }
                float road = 0f;
                var rm = MobControl.Level.EndlessRoadManager.Instance;
                if (rm != null && rm.IsMoving) road = rm.RoadSpeed;

                // a new row each time the army has advanced one row gap: an endless red stream
                acc += (L1_CROWD_WALK + road) * Time.deltaTime;
                played += Time.deltaTime;
                float gap = L1ArmyGap();
                if (acc >= gap)
                {
                    acc = 0f;
                    L1UpdateMercy();
                    // a hostile wave block is still at the far end: leave its space free (no overlapping zombies)
                    if (crowd.FarthestHostileZ <= L1_ARMY_SPAWN_Z - 1.5f || crowd.FarthestHostileZ > L1_ARMY_SPAWN_Z + 6f)
                    {
                        crowd.SpawnBlock(L1_ARMY_SPAWN_Z, 1, L1_ARMY_COLS,
                            MobControl.Level.Level1Lanes.ARMY_MIN_X, MobControl.Level.Level1Lanes.ARMY_MAX_X,
                            gap, L1_CROWD_WALK, 1, false);
                        // variety + toughness (user): after the opening, every 10th row a pair of bigger GREEN zombies walks
                        // in with the red ones — 6 HP each, and one that reaches the base takes 3 soldiers
                        if (++rows % 10 == 0 && played > 10f)
                        {
                            float lz = PlayerRunnerController.Instance != null ? PlayerRunnerController.Instance.transform.position.z : 0f;
                            float x0 = MobControl.Level.Level1Lanes.ARMY_MIN_X + 0.45f, x1 = MobControl.Level.Level1Lanes.ARMY_MAX_X - 0.45f;
                            int n = played > 40f ? 3 : 2;
                            for (int g = 0; g < n; g++)
                                crowd.SpawnBrute(new Vector3(Mathf.Lerp(x0, x1, n == 1 ? 0.5f : g / (float)(n - 1)), 0f, lz + L1_ARMY_SPAWN_Z + 0.5f),
                                                 L1_CROWD_WALK, L1_BRUTE_HP);
                        }
                    }
                }
                yield return null;
            }
            l1ArmyRoutine = null;
        }

        // ── Green giants (user): normal enemies for the opening ~7 s, then smaller green monsters walk in 2-3 at a
        // time every ~12 s so there is always a big one to deal with. The Red giant stays the single final boss.
        private const float L1_GREEN_FIRST = 6f;
        private const float L1_GREEN_GAP_MIN = 11f, L1_GREEN_GAP_MAX = 13f;   // ~2 groups in the short level
        private const float L1_GREEN_HEIGHT = 1.55f;     // × hero height (the old single green giant was 2.3)
        private const float L1_GREEN_SPEED = 2.1f;       // steady heavy walk
        private const float L1_GREEN_START_Z = 44f;
        private const int   L1_GREEN_DAMAGE = 2;         // soldiers per smash (smaller than the old giant's 3)
        private const int   L1_GREEN_MAX_ALIVE = 4;
        private readonly List<GameObject> l1Greens = new List<GameObject>();
        private Coroutine l1GreenRoutine;
        private bool l1FinalWave;

        private int L1GreensAlive()
        {
            for (int i = l1Greens.Count - 1; i >= 0; i--)
            {
                var g = l1Greens[i];
                MobUnit mu = g != null ? g.GetComponent<MobUnit>() : null;
                if (g == null || !g.activeInHierarchy || mu == null || mu.IsDead) l1Greens.RemoveAt(i);
            }
            return l1Greens.Count;
        }

        private IEnumerator Level1GreenGroupRoutine()
        {
            float played = 0f, next = L1_GREEN_FIRST;
            int group = 0;
            while (isSpawningActive)
            {
                var ui = ZombieRunnerUIManager.Instance;
                if (L1Paused() || (ui != null && (!ui.IsGameActive || ui.IsWaitingForFirstSwipe))) { yield return null; continue; }
                played += Time.deltaTime;
                if (!l1FinalWave && played >= next)
                {
                    int room = L1_GREEN_MAX_ALIVE - L1GreensAlive();
                    if (room >= 2)
                    {
                        int n = Mathf.Min(room, group == 0 ? 2 : Random.Range(2, 4));
                        SpawnGreenGroup(n);
                        group++;
                        next = played + Random.Range(L1_GREEN_GAP_MIN, L1_GREEN_GAP_MAX);
                    }
                    else next = played + 1.5f;   // previous group still fighting: try again shortly
                }
                yield return null;
            }
            l1GreenRoutine = null;
        }

        private void SpawnGreenGroup(int n)
        {
            float lz = PlayerRunnerController.Instance != null ? PlayerRunnerController.Instance.transform.position.z : 0f;
            float cx = (MobControl.Level.Level1Lanes.ARMY_MIN_X + MobControl.Level.Level1Lanes.ARMY_MAX_X) * 0.5f;
            // each one is a short fight on its own (~3.5 s of the squad's fire), a group adds up
            int hp = Mathf.Clamp(Mathf.RoundToInt(L1Dps() * 3.5f), 80, 1500);
            for (int g = 0; g < n; g++)
            {
                float side = g - (n - 1) * 0.5f;                       // -1, 0, +1 / -0.5, +0.5
                GameObject go = SpawnBigMonster(MobControl.Level.MonsterKind.Brute, hp, L1_GREEN_DAMAGE, L1_GIANT_SPEED,
                                                cx + side * 0.7f, L1_GREEN_HEIGHT);
                if (go == null) continue;
                Vector3 p = go.transform.position;
                p.x = cx + side * 0.7f;
                p.z = lz + L1_GREEN_START_Z + Mathf.Abs(side) * 1.4f;   // a small V: middle one leads
                go.transform.position = p;
                go.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
                var skin = go.GetComponent<MobControl.Level.MonsterSkin>();
                if (skin != null) skin.EnableCharge(L1_GREEN_SPEED * Random.Range(0.95f, 1.05f), L1_GREEN_DAMAGE, side * 1.1f);
                var gu = go.GetComponent<MobUnit>();
                if (gu != null) BossHpCounter.Attach(gu, hp);
                l1Greens.Add(go);
            }
        }

        private static bool L1Paused()
        {
            var ui = ZombieRunnerUIManager.Instance;
            var leader = PlayerRunnerController.Instance;
            return (ui != null && (ui.CurrentState != ZombieRunnerUIManager.ScreenState.Gameplay || ui.IsModalOpen))
                   || leader == null || leader.IsDead;
        }

        private IEnumerator L1WaitActive(float seconds)
        {
            float t = 0f;
            while (t < seconds && isSpawningActive)
            {
                if (!L1Paused()) t += Time.deltaTime;
                yield return null;
            }
        }

        private static void L1SetRoadSpeed(float speed)
        {
            var rm = MobControl.Level.EndlessRoadManager.Instance;
            if (rm != null) rm.SetSpeed(speed);
        }

        // ── Adaptive "flow" director ──
        // Packs are sized to what the squad can actually kill (~2.6 s of its fire), never pile up past a cap,
        // and ease off for a while after the player loses soldiers. The aim: always under pressure, rarely
        // overrun — you neither breeze through nor get flattened, so you have to play it out.
        private readonly List<MobUnit> l1Horde = new List<MobUnit>();
        private float l1Mercy;          // 0 = full pressure … 1 = easing off after losses
        private int l1LastSquad;
        private const int L1_BOSS_MAX_HP = 4500;

        private static int L1Squad
        {
            get
            {
                if (MobControl.Level.PowerStripManager.Instance != null) return MobControl.Level.PowerStripManager.Instance.TotalSquad;
                return PlayerRunnerController.Instance != null ? PlayerRunnerController.Instance.TotalSquadSize : 1;
            }
        }

        /// <summary>Estimated squad damage per second (about half the bullets connect).</summary>
        private static float L1Dps()
        {
            var p = PlayerRunnerController.Instance;
            float delay = p != null ? Mathf.Max(0.06f, p.FireRate * PlayerRunnerController.FireRateScale) : 0.1f;
            float dmg = 1f + 0.15f * PlayerRunnerController.UpgradeBonusLevels("Damage");
            return L1Squad * dmg / delay * 0.5f;
        }

        private int L1HordeAlive()
        {
            for (int i = l1Horde.Count - 1; i >= 0; i--)
            {
                var m = l1Horde[i];
                if (m == null || !m.gameObject.activeInHierarchy || m.IsDead || m.Team != MobTeam.Enemy) l1Horde.RemoveAt(i);
            }
            return l1Horde.Count;
        }

        private void L1UpdateMercy()
        {
            int squad = L1Squad;
            if (squad < l1LastSquad) l1Mercy = Mathf.Min(1f, l1Mercy + 0.12f * (l1LastSquad - squad));   // took losses
            else l1Mercy = Mathf.Max(0f, l1Mercy - 0.15f);
            var p = PlayerRunnerController.Instance;
            if (p != null && p.Health < p.MaxHealth) l1Mercy = Mathf.Max(l1Mercy, 0.7f);              // leader got hit
            l1LastSquad = squad;
        }

        private void L1DirectedPack(int minCount, int maxCount, int maxAlive)
        {
            L1UpdateMercy();
            int alive = L1HordeAlive();
            if (alive >= maxAlive) return;                                   // road still busy: give the player room
            float killable = L1Dps() * 3.2f / L1_HORDE_HP;
            int n = Mathf.RoundToInt(killable * Mathf.Lerp(1f, 0.55f, l1Mercy));
            n = Mathf.Clamp(n, minCount, maxCount);
            n = Mathf.Min(n, maxAlive - alive);
            if (n > 0) SpawnHordePack(n);
        }

        /// <summary>
        /// A tight block of red HQ zombies in the main lane (rows of up to 5), like the red carpet of the ad.
        /// </summary>
        private void SpawnHordePack(int count, float? atZ = null)
        {
            float z0 = atZ ?? (L1_FAR_SPAWN_Z + Random.Range(0f, 5f));
            float minX = laneMinX - 0.2f, maxX = L2LaneHordeMaxX;
            int perRow = Mathf.Min(5, count);
            float rowW = Mathf.Min(maxX - minX, perRow * 0.62f);
            float cx = Random.Range(minX + rowW * 0.5f, maxX - rowW * 0.5f);
            for (int i = 0; i < count; i++)
            {
                int row = i / perRow, col = i % perRow;
                float t = perRow == 1 ? 0.5f : col / (float)(perRow - 1);
                float x = Mathf.Clamp(cx - rowW * 0.5f + t * rowW + Random.Range(-0.12f, 0.12f) + (row % 2) * 0.25f, minX, maxX);
                float z = z0 + row * 0.85f + Random.Range(-0.15f, 0.15f);
                GameObject go = SpawnSingleZombie(HORDE_TAG, L1HordeSpeed * Random.Range(0.92f, 1.08f), L1_HORDE_HP, x, z);
                MobUnit mu = go != null ? go.GetComponent<MobUnit>() : null;
                if (mu != null) l1Horde.Add(mu);
            }
        }

        private GameObject SpawnBigMonster(MobControl.Level.MonsterKind kind, int hp, int damage, float speed, float x, float heightMul = -1f)
        {
            GameObject go = SpawnSingleZombie(L1_MONSTER_TAG, speed, hp, x, L1_BIG_SPAWN_Z);
            if (go == null) return null;
            var mu = go.GetComponent<MobUnit>();
            if (mu != null) mu.SetStats(speed, hp, damage);
            if (heightMul <= 0f) heightMul = kind == MobControl.Level.MonsterKind.Tyrant ? 3.0f : 2.3f;
            float h = HeroHeight() * heightMul;
            MobControl.Level.MonsterSkin.Apply(go, kind, h);
            go.name = kind == MobControl.Level.MonsterKind.Tyrant ? "Zombie_Boss_RedDevil" : "Zombie_Brute_GreenMonster";
            return go;
        }

        private void SpawnLevel2Phase1Wave()
        {
            if (Random.value < 0.5f) SpawnLevel2Row(Random.Range(2, 4));
            else SpawnLevel2FlankPair(PlantTag);
        }

        private void SpawnLevel2Phase2Wave()
        {
            float r = Random.value;
            if (r < 0.4f)       SpawnLevel2Row(3);
            else if (r < 0.7f)  SpawnLevel2FlankPair(PlantTag);
            else                SpawnLevel2SingleFile(3, Random.Range(laneMinX, L2LaneMaxX));
        }

        private void SpawnLevel2Phase3Wave()
        {
            if (Random.value < 0.6f) SpawnLevel2Row(Random.Range(3, 5));
            else
            {
                SpawnLevel2FlankPair(PlantTag);
                SpawnSingleZombie("Zombie_Small", L2SmallSpeed, L2SmallHealth, 0f, spawnAheadDistanceZ + 4.0f);
            }
        }

        /// <summary>Plant zombies side by side across the road (same Z).</summary>
        private void SpawnLevel2Row(int count, float? atZ = null)
        {
            float z = atZ ?? (spawnAheadDistanceZ + Random.Range(0f, 4.0f));
            for (int i = 0; i < count; i++)
            {
                float t = (count == 1) ? 0.5f : i / (float)(count - 1);
                float x = Mathf.Lerp(laneMinX, L2LaneMaxX, t);
                SpawnSingleZombie(PlantTag, L2PlantSpeed, L2PlantHealth, x, z + Random.Range(-0.4f, 0.4f));
            }
        }

        /// <summary>One zombie on each road edge at once.</summary>
        private void SpawnLevel2FlankPair(string tag)
        {
            float z = spawnAheadDistanceZ;
            SpawnSingleZombie(tag, L2PlantSpeed, L2PlantHealth, laneMinX - 0.4f, z);
            float rightX = MobControl.Level.PowerStripManager.IsActive ? L2LaneMaxX : laneMaxX + 0.4f;
            SpawnSingleZombie(tag, L2PlantSpeed, L2PlantHealth, rightX, z);
        }

        /// <summary>Small zombies in single file down one lane.</summary>
        private void SpawnLevel2SingleFile(int count, float x)
        {
            float z = spawnAheadDistanceZ;
            for (int i = 0; i < count; i++)
                SpawnSingleZombie("Zombie_Small", L2SmallSpeed, L2SmallHealth, x, z + i * 2.4f);
        }

        public GameObject SpawnFlyingDragonThreat() =>
            SpawnFlyingDragonThreat(new Vector3(0f, 6.5f, 65.0f), "Level2_FlyingWyvernDragon");

        public GameObject SpawnFlyingDragonThreat(Vector3 position, string objName)
        {
            GameObject prefab = Resources.Load<GameObject>("Prefabs/WyvernDragon_Prefab");
            if (prefab == null)
            {
#if UNITY_EDITOR
                prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefabs/WyvernDragon_Prefab.prefab");
#endif
            }
            if (prefab == null) return null;

            GameObject dragon = Instantiate(prefab, position, Quaternion.identity);
            dragon.name = objName;
            Debug.Log("<color=#FF9900><b>[Level 2] Flying Wyvern Dragon Air Threat Unleashed!</b></color>");
            return dragon;
        }

        // ────────────────────────────────────────────────────────────
        //  Generic phase runner — handles timing, progress bar, pausing
        // ────────────────────────────────────────────────────────────
        private IEnumerator RunPhase(string phaseName, float phaseDuration, float totalDuration,
                                     float phaseStartOffset, Vector2 spawnInterval,
                                     System.Action spawnAction)
        {
            Debug.Log($"[ZombieRoadWaveSpawner] Starting {phaseName}");
            float elapsed   = 0f;
            float nextSpawn = 0f;

            while (elapsed < phaseDuration && isSpawningActive)
            {
                // Pause on menu / modal
                if (ZombieRunnerUIManager.Instance != null &&
                    (ZombieRunnerUIManager.Instance.CurrentState != ZombieRunnerUIManager.ScreenState.Gameplay ||
                     ZombieRunnerUIManager.Instance.IsModalOpen))
                {
                    yield return new WaitForSeconds(0.25f);
                    continue;
                }

                elapsed += Time.deltaTime;

                // Global 0→1 progress across all 3 phases
                float globalProgress = Mathf.Clamp01((phaseStartOffset + elapsed) / totalDuration);
                if (ZombieRunnerUIManager.Instance != null)
                    ZombieRunnerUIManager.Instance.UpdateWaveProgress(globalProgress);

                if (elapsed >= nextSpawn)
                {
                    spawnAction();
                    nextSpawn = elapsed + Random.Range(spawnInterval.x, spawnInterval.y);
                }

                yield return null;
            }
        }

        // ────────────────────────────────────────────────────────────
        //  Phase 1: Scout Rush — ONLY small fast red zombies, 2–3 at a time
        // ────────────────────────────────────────────────────────────
        private void SpawnPhase1Wave()
        {
            int count = Random.Range(2, 4);  // 2 or 3
            for (int i = 0; i < count; i++)
                SpawnSingleZombie("Zombie_Small", smallZombieSpeed, smallZombieHealth);
        }

        // ────────────────────────────────────────────────────────────
        //  Phase 2: Mixed Assault — scouts OR moderate packs, alternating
        // ────────────────────────────────────────────────────────────
        private void SpawnPhase2Wave()
        {
            bool sendScouts = (Random.value < 0.50f);
            if (sendScouts)
            {
                int count = Random.Range(1, 3);  // 1–2 scouts
                for (int i = 0; i < count; i++)
                    SpawnSingleZombie("Zombie_Small", smallZombieSpeed, smallZombieHealth);
            }
            else
            {
                int count = Random.Range(2, 4);  // 2–3 moderates
                for (int i = 0; i < count; i++)
                    SpawnSingleZombie("Zombie_Moderate", moderateZombieSpeed, moderateZombieHealth);
            }
        }

        // ────────────────────────────────────────────────────────────
        //  Phase 3: Heavy Push — mostly large moderate packs
        // ────────────────────────────────────────────────────────────
        private void SpawnPhase3Wave()
        {
            bool mixedAssault = (Random.value < 0.30f);  // 30% chance: 1 scout + 2 moderates together
            if (mixedAssault)
            {
                SpawnSingleZombie("Zombie_Small",    smallZombieSpeed,    smallZombieHealth);
                SpawnSingleZombie("Zombie_Moderate", moderateZombieSpeed, moderateZombieHealth);
                SpawnSingleZombie("Zombie_Moderate", moderateZombieSpeed, moderateZombieHealth);
            }
            else
            {
                int count = Random.Range(3, 5);  // 3–4 moderate zombies charging
                for (int i = 0; i < count; i++)
                    SpawnSingleZombie("Zombie_Moderate", moderateZombieSpeed, moderateZombieHealth);
            }
        }

        // ════════════════════════════════════════════════
        //  Core Spawn Helper
        // ════════════════════════════════════════════════

        private GameObject SpawnSingleZombie(string poolTag, float speed, int hp,
                                              float? forcedX = null, float? forcedZ = null)
        {
            float playerZ = 0f;
            if (PlayerRunnerController.Instance != null)
                playerZ = PlayerRunnerController.Instance.transform.position.z;

            float spawnZ = playerZ + (forcedZ.HasValue
                ? Mathf.Max(15.0f, forcedZ.Value)
                : (Mathf.Max(spawnAheadDistanceZ, 38.0f) + Random.Range(0f, 6.0f)));

            float spawnX = forcedX.HasValue ? forcedX.Value : Random.Range(laneMinX, laneMaxX);
            Vector3 spawnPos = new Vector3(spawnX, 0f, spawnZ);

            // Spawn facing toward the player (-Z direction)
            Quaternion rot = Quaternion.LookRotation(Vector3.back, Vector3.up);

            GameObject zombie = null;
            if (ObjectPooler.Instance != null && ObjectPooler.Instance.HasPool(poolTag))
                zombie = ObjectPooler.Instance.SpawnFromPool(poolTag, spawnPos, rot);

            if (zombie == null)
            {
                GameObject prefab = GetPrefabForTag(poolTag);
                if (prefab != null)
                    zombie = Instantiate(prefab, spawnPos, rot);
            }

            if (zombie != null)
            {
                LowPolyPrimitives.ApplyOnce(zombie);   // chibi zombie parts: low-poly primitives (same look, ~1/4 tris)
                zombie.transform.position = spawnPos;
                zombie.transform.rotation = rot;

                GameObject prefabRef = GetPrefabForTag(poolTag);
                if (prefabRef != null)
                {
                    zombie.transform.localScale = prefabRef.transform.localScale;
                }

                MobUnit unit = zombie.GetComponent<MobUnit>();
                if (unit != null)
                {
                    unit.Team    = MobTeam.Enemy;
                    unit.PoolTag = poolTag;
                    unit.SetStats(speed, hp, 1);
                }
            }

            return zombie;
        }

        private GameObject GetPrefabForTag(string tag)
        {
            switch (tag)
            {
                case "Zombie_Small":    return smallZombiePrefab;
                case "Zombie_Moderate": return moderateZombiePrefab;
                case "Zombie_Boss":     return bossZombiePrefab;
                case L1_MONSTER_TAG:    return bossZombiePrefab;
                case PLANT_ZOMBIE_TAG:  return plantZombiePrefab != null ? plantZombiePrefab : moderateZombiePrefab;
                default:                return moderateZombiePrefab;
            }
        }
    }
}
