using System.Collections.Generic;
using UnityEngine;
using TMPro;
using MobControl.Combat;
using MobControl.UI;

namespace MobControl.Level
{
    /// <summary>
    /// Level 1 "+1 lane" (Mob Control ad style).
    /// A column of glowing "+1 / +2 / +5 / +10" tiles runs down the RIGHT lane of the road.
    /// Steering the squad leader onto a tile adds that many soldiers to the squad.
    /// The trade-off: while you farm the lane, your bullets fly up the empty lane instead of into the horde / boss.
    ///
    /// Soldiers beyond <see cref="MAX_VISIBLE_ALLIES"/> are kept as "reserve" units: they are not drawn
    /// (phone performance) but they multiply bullet damage, absorb hits and refill fallen allies.
    /// Tiles live under each road segment's ObstaclesRoot, so they scroll and recycle with the road.
    /// </summary>
    public class PowerStripManager : MonoBehaviour
    {
        public static PowerStripManager Instance { get; private set; }
        public static bool IsActive => Instance != null && Instance.isActiveForLevel;

        // Gate positions come from the Level 1 lane layout (EndlessRoadManager.PopulateLevel1LaneSegment).
        private const float TILE_PITCH = 1.6f;            // column gates stand close together, like the ad
        /// <summary>Optional per-level gate spacing override (0 = default 1.6 m; Level 9 packs +1 gates tight at 1.06 m).</summary>
        public static float TilePitchOverride = 0f;
        /// <summary>When true, +1 gate hits spawn crisp golden coin-pop bursts matching the Mob Control reference.</summary>
        public static bool DenseLevel9Style = false;
        private const float COLLECT_HALF_DEPTH = 0.7f;
        private const float ALLY_SPAWN_INTERVAL = 0.05f;
        private MaterialPropertyBlock fadeBlock;

        private class Tile
        {
            public Transform root;
            public Transform pivot;
            public Renderer panel;
            public Transform label;
            public TextMeshPro text;
            public int value;
            public float halfWidth;
            public bool consumed;
            public float animT;
            public Vector3 labelStartLocal;
        }

        private readonly List<Tile> tiles = new List<Tile>(160);
        private bool isActiveForLevel;
        private int reserveUnits;
        private float nextAllySpawnTime;

        private TMP_FontAsset font;

        private GameObject countBadge;
        private TextMeshPro countText;
        private int shownCount = -1;
        private float badgePunch;

        /// <summary>Leader + drawn allies + reserve.</summary>
        public int TotalSquad
        {
            get
            {
                var p = PlayerRunnerController.Instance;
                return (p != null ? p.TotalSquadSize : 1) + reserveUnits;
            }
        }

        public static PowerStripManager Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("Level1_PowerStripManager");
            return go.AddComponent<PowerStripManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                PlayerRunnerController.SquadPowerMultiplier = 1f;
                PlayerRunnerController.FireRateScale = 1f;
            }
        }

        /// <summary>Volley delay on this level: ~0.55 × normal → a dense yellow bullet stream like the ad.</summary>
        public const float LEVEL1_FIRE_RATE_SCALE = 0.55f;

        /// <summary>Called by StartMission before the road is (re)built.</summary>
        public void SetActiveForLevel(bool on)
        {
            isActiveForLevel = on;
            PlayerRunnerController.FireRateScale = on ? LEVEL1_FIRE_RATE_SCALE : 1f;
            ResetRun();
            if (!on) SetBadgeVisible(false);
        }

        /// <summary>Fresh run: no reserve, no tiles tracked (the track rebuild destroys the old tile objects).</summary>
        public void ResetRun()
        {
            reserveUnits = 0;
            GainsCollected = 0;
            tiles.Clear();
            shownCount = -1;
            PlayerRunnerController.SquadPowerMultiplier = 1f;
        }

        // ─────────────────────────────────────────────────────────────
        //  Building the lane
        // ─────────────────────────────────────────────────────────────

        /// <summary>
        /// A column of small "+N" gates along <paramref name="x"/> from z0 to z1 (segment-local), like the ad's
        /// column of troop gates down one side of the lane. <paramref name="step"/> = segment pattern step.
        /// </summary>
        public void AddColumn(Transform parent, float x, float z0, float z1, int step, bool mixMinus = false)
        {
            if (!isActiveForLevel || parent == null) return;
            EnsureAssets();
            float pitch = TilePitchOverride > 0.1f ? TilePitchOverride : TILE_PITCH;
            int idx = 0;
            for (float z = z0; z <= z1; z += pitch, idx++)
            {
                // mixMinus: the same small gates in the same line, but every 3rd one (never the first two) is a red
                // "-5" (later sometimes "-10") — big enough that you watch for it and side-step
                int v = ValueFor(step, idx);
                if (mixMinus && idx >= 2 && idx % 3 == 2) v = (step >= 3 && idx % 2 == 1) ? -10 : -5;
                CreateTile(parent, new Vector3(x, 0f, z), v, PlusGateVisuals.PANEL_W);
            }
        }

        /// <summary>One big banner gate across the whole lane ("+4" in the ad): the squad can't miss it.</summary>
        public void AddWideGate(Transform parent, Vector3 localPos, float width, int value)
        {
            if (!isActiveForLevel || parent == null) return;
            EnsureAssets();
            CreateTile(parent, localPos, value, width);
        }

        /// <summary>One lane tile with a fixed value (Level 3: the golden "+99" tiles behind the HP gate).</summary>
        public void AddTile(Transform parent, Vector3 localPos, int value)
        {
            if (!isActiveForLevel || parent == null) return;
            EnsureAssets();
            CreateTile(parent, localPos, value, PlusGateVisuals.PANEL_W);
        }

        /// <summary>Soldiers from outside the gates (hero jar etc.).</summary>
        public void AddReserve(int n)
        {
            if (n <= 0) return;
            reserveUnits += n;
            badgePunch = 1f;
        }

        /// <summary>Column values get richer as the level goes on: +1 early, orange +5/+10 by the boss.</summary>
        private static int ValueFor(int step, int idx)
        {
            if (step < 2) return 1;
            if (step < 4) return (idx % 4 == 3) ? 2 : 1;
            if (step < 6) return (idx % 5 == 4) ? 5 : 2;
            return (idx % 4 == 3) ? 10 : 5;
        }

        private void CreateTile(Transform parent, Vector3 localPos, int value, float width)
        {
            var parts = PlusGateVisuals.Build(parent, localPos, value, width);
            tiles.Add(new Tile
            {
                root = parts.root,
                pivot = parts.pivot,
                panel = parts.panel,
                label = parts.label.transform,
                text = parts.label,
                value = value,
                halfWidth = width * 0.5f,
                labelStartLocal = parts.label.transform.localPosition
            });
        }

        private void EnsureAssets()
        {
            if (font == null)
            {
                font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Fredoka-Bold SDF");
                if (font == null) font = TMP_Settings.defaultFontAsset;
            }
        }

        // ─────────────────────────────────────────────────────────────
        //  Runtime: collecting, squad growth, damage power
        // ─────────────────────────────────────────────────────────────

        private void Update()
        {
            if (!isActiveForLevel) return;

            var leader = PlayerRunnerController.Instance;
            var ui = ZombieRunnerUIManager.Instance;
            bool inGameplay = ui == null || ui.CurrentState == ZombieRunnerUIManager.ScreenState.Gameplay;
            if (leader == null || !inGameplay)
            {
                SetBadgeVisible(false);
                return;
            }

            bool canCollect = !leader.IsDead && !leader.IsWaitingToStart && (ui == null || (ui.IsGameActive && !ui.IsModalOpen));

            Vector3 lp = leader.transform.position;
            // Level 2+ (arena): a tile counts when ANY soldier of the squad walks over it, not only the leader's
            // exact spot (user: soldiers stepped on "+1" tiles and nothing happened). Level 1 keeps the leader rule.
            float squadMinX = lp.x, squadMaxX = lp.x;
            if (Level2Arena.IsActive)
            {
                var allies = leader.SquadAllies;
                for (int a = 0; a < allies.Count; a++)
                {
                    if (allies[a] == null) continue;
                    float ax = allies[a].transform.position.x;
                    if (ax < squadMinX) squadMinX = ax;
                    if (ax > squadMaxX) squadMaxX = ax;
                }
            }

            for (int i = tiles.Count - 1; i >= 0; i--)
            {
                Tile t = tiles[i];
                if (t.root == null) { tiles.RemoveAt(i); continue; } // segment recycled / track rebuilt

                if (t.consumed)
                {
                    AnimateConsumed(t);
                    continue;
                }

                if (!canCollect) continue;
                float tx = t.root.position.x;
                if (tx + t.halfWidth + 0.05f < squadMinX || tx - t.halfWidth - 0.05f > squadMaxX) continue;   // the squad must pass through it
                float dz = t.root.position.z - lp.z;
                if (dz < -COLLECT_HALF_DEPTH) continue;
                if (dz <= COLLECT_HALF_DEPTH) Collect(t);
            }

            if (canCollect) MaterializeReserve(leader);
            UpdatePowerMultiplier(leader);
            UpdateBadge(leader);
        }

        /// <summary>"+N" gates passed this run (Level 1 tutorial watches it).</summary>
        public int GainsCollected { get; private set; }

        /// <summary>Nearest "+N" gate not yet taken that is still ahead of the leader (Level 1 tutorial arrow).</summary>
        public bool TryGetNextGainTile(Vector3 leaderPos, out Vector3 pos, out float halfWidth)
        {
            pos = Vector3.zero;
            halfWidth = 0f;
            float best = float.MaxValue;
            for (int i = 0; i < tiles.Count; i++)
            {
                Tile t = tiles[i];
                if (t.root == null || t.consumed || t.value <= 0) continue;
                float dz = t.root.position.z - leaderPos.z;
                if (dz < -COLLECT_HALF_DEPTH || dz >= best) continue;
                best = dz;
                pos = t.root.position;
                halfWidth = t.halfWidth;
            }
            return best < float.MaxValue;
        }

        private void Collect(Tile t)
        {
            t.consumed = true;
            t.animT = 0f;
            badgePunch = 1f;
            if (t.value < 0)
            {
                // red minus gate: soldiers are lost (never the leader's own HP — it only thins the squad)
                AbsorbHits(-t.value);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(t.root.position);
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.1f);
                if (t.text != null) t.text.color = new Color(1f, 0.35f, 0.3f);
                return;
            }
            reserveUnits += t.value;
            GainsCollected++;
            MobControl.Audio.ZombieSoundManager.Instance?.PlayGatePass();
            if (DenseLevel9Style)
            {
                if (t.text != null) t.text.color = new Color(1f, 0.9f, 0.25f);
                L5Fx.Grains(t.root.position + Vector3.up * 0.6f, 6, 2.4f, new Color(1f, 0.85f, 0.22f, 1f), 0.11f);
            }
            else if (t.text != null)
            {
                t.text.color = t.value >= 5 ? new Color(1f, 0.85f, 0.2f) : new Color(0.55f, 1f, 1f);
            }
        }

        private void AnimateConsumed(Tile t)
        {
            t.animT += Time.deltaTime / 0.35f;
            if (t.label != null)
            {
                t.label.localPosition = t.labelStartLocal + new Vector3(0f, t.animT * 1.4f, 0f);
                t.label.localScale = Vector3.one * (1f + t.animT * 0.7f);
                if (t.text != null) { var c = t.text.color; c.a = 1f - t.animT; t.text.color = c; }
            }
            // Panel is knocked flat backwards through its hinge and fades out (posts stay)
            float k = Mathf.Clamp01(t.animT);
            if (t.pivot != null)
                t.pivot.localRotation = Quaternion.Euler(Mathf.Lerp(PlusGateVisuals.LEAN_DEG, 88f, 1f - (1f - k) * (1f - k)), 0f, 0f);
            if (t.panel != null)
            {
                if (fadeBlock == null) fadeBlock = new MaterialPropertyBlock();
                PlusGateVisuals.SetPanelAlpha(t.panel, fadeBlock, 1f - k);
            }
            if (t.animT >= 1f)
            {
                t.root.gameObject.SetActive(false);
                tiles.Remove(t);
            }
        }

        /// <summary>Turns reserve units into real soldiers one by one (cloning a soldier every frame would hitch).</summary>
        private void MaterializeReserve(PlayerRunnerController leader)
        {
            int maxDrawn = PlayerRunnerController.MaxDrawnAllies;
            if (reserveUnits <= 0 || leader.SquadAllyCount >= maxDrawn) return;
            if (Time.time < nextAllySpawnTime) return;
            nextAllySpawnTime = Time.time + ALLY_SPAWN_INTERVAL;
            int before = leader.SquadAllyCount;
            leader.SpawnSquadAlly();
            if (leader.SquadAllyCount > before) reserveUnits--;
        }

        /// <summary>Every soldier fires; undrawn reserve soldiers fire through the drawn ones as extra damage.</summary>
        private void UpdatePowerMultiplier(PlayerRunnerController leader)
        {
            float drawn = Mathf.Max(1, leader.TotalSquadSize);
            PlayerRunnerController.SquadPowerMultiplier = (drawn + reserveUnits) / drawn;
        }

        /// <summary>
        /// A zombie / boss hit or a crash on this level kills soldiers before it touches the leader:
        /// reserve first, then drawn allies. Returns the damage left over for the leader's own HP.
        /// </summary>
        public int AbsorbHits(int damage)
        {
            var leader = PlayerRunnerController.Instance;
            int remaining = damage;
            int lost = 0;
            while (remaining > 0 && reserveUnits > 0) { reserveUnits--; remaining--; lost++; }
            while (remaining > 0 && leader != null && leader.DeductSquadMember()) { remaining--; lost++; }
            if (lost > 0)
            {
                badgePunch = 1f;
                if (leader != null && lost > 0 && remaining <= 0) leader.SpawnMemberLostEffect(leader.transform.position + Vector3.up * 0.5f);
            }
            return remaining;
        }

        // ─────────────────────────────────────────────────────────────
        //  Squad count badge (floats over the leader)
        // ─────────────────────────────────────────────────────────────

        private void UpdateBadge(PlayerRunnerController leader)
        {
            if (countBadge == null)
            {
                EnsureAssets();
                countBadge = new GameObject("Level1_SquadCountBadge");
                countText = countBadge.AddComponent<TextMeshPro>();
                if (font != null) countText.font = font;
                countText.fontSize = 7f;
                countText.fontStyle = FontStyles.Bold;
                countText.alignment = TextAlignmentOptions.Center;
                countText.color = Color.white;
                countText.outlineWidth = 0.28f;
                countText.outlineColor = new Color32(15, 60, 160, 255);
                countText.textWrappingMode = TextWrappingModes.NoWrap;
                countText.rectTransform.sizeDelta = new Vector2(10f, 4f);
            }

            SetBadgeVisible(!leader.IsDead);
            int total = TotalSquad;
            if (total != shownCount)
            {
                shownCount = total;
                countText.text = total.ToString();
            }

            badgePunch = Mathf.MoveTowards(badgePunch, 0f, Time.deltaTime * 5f);
            countBadge.transform.position = leader.transform.position + new Vector3(0f, 2.35f, 0.2f);
            Camera cam = Camera.main;
            countBadge.transform.rotation = cam != null ? cam.transform.rotation : Quaternion.Euler(29f, 0f, 0f);
            countBadge.transform.localScale = Vector3.one * (0.16f * (1f + 0.35f * badgePunch));
        }

        private void SetBadgeVisible(bool visible)
        {
            if (countBadge != null && countBadge.activeSelf != visible) countBadge.SetActive(visible);
        }
    }
}
