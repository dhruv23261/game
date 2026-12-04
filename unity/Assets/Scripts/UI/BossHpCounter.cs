using UnityEngine;
using TMPro;
using MobControl.Crowd;

namespace MobControl.UI
{
    /// <summary>
    /// Big floating HP number + red bar over the boss's head (Mob Control ad style "728").
    /// Lives as its own object (not a child) so the boss's scale can't distort it; removes itself
    /// when the boss dies or goes back to the pool.
    /// </summary>
    public class BossHpCounter : MonoBehaviour
    {
        private MobUnit boss;
        private TextMeshPro hpText;
        private Transform barFill;
        private float headHeight = 3f;
        private int maxHp = 1;
        private int shownHp = -1;
        private int targetHp = -1;
        private float shownHpF = -1f;   // displayed HP counts down smoothly toward targetHp
        private float punch;
        private float deathTimer = -1f;

        private const float BAR_WIDTH = 2.4f;

        public static BossHpCounter Attach(MobUnit bossUnit, int maxHp)
        {
            if (bossUnit == null) return null;
            var go = new GameObject("BossHpCounter");
            var c = go.AddComponent<BossHpCounter>();
            c.Init(bossUnit, maxHp);
            return c;
        }

        private void Init(MobUnit bossUnit, int max)
        {
            boss = bossUnit;
            maxHp = Mathf.Max(1, max);

            // Head height: the Level 1 monster skin knows its own height; otherwise use the visible renderers
            var skin = boss.GetComponent<MobControl.Level.MonsterSkin>();
            var rends = boss.GetComponentsInChildren<Renderer>();
            if (skin != null && skin.VisualHeight > 0.1f)
            {
                headHeight = Mathf.Clamp(skin.VisualHeight, 1.8f, 12f);
            }
            else if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                headHeight = Mathf.Clamp(b.max.y - boss.transform.position.y, 1.8f, 9f);
            }

            TMP_FontAsset font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Fredoka-Bold SDF");

            var textGo = new GameObject("HP");
            textGo.transform.SetParent(transform, false);
            textGo.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            hpText = textGo.AddComponent<TextMeshPro>();
            if (font != null) hpText.font = font;
            hpText.fontSize = 12f;
            hpText.fontStyle = FontStyles.Bold;
            hpText.alignment = TextAlignmentOptions.Center;
            hpText.color = Color.white;
            hpText.outlineWidth = 0.3f;
            hpText.outlineColor = Color.black;
            hpText.textWrappingMode = TextWrappingModes.NoWrap;
            hpText.rectTransform.sizeDelta = new Vector2(12f, 4f);
            textGo.transform.localScale = Vector3.one * 0.16f;

            // Bar: dark back + red fill (left anchored)
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Material baseMat = probe.GetComponent<MeshRenderer>().sharedMaterial;
            Destroy(probe);

            Transform back = MakeQuad("BarBack", baseMat, new Color(0.08f, 0.08f, 0.1f, 1f));
            back.localPosition = new Vector3(0f, 0f, 0.02f);
            back.localScale = new Vector3(BAR_WIDTH + 0.12f, 0.30f, 0.02f);

            var fillPivot = new GameObject("FillPivot").transform;
            fillPivot.SetParent(transform, false);
            fillPivot.localPosition = new Vector3(-BAR_WIDTH * 0.5f, 0f, 0f);
            Transform fill = MakeQuad("BarFill", baseMat, new Color(0.95f, 0.15f, 0.12f, 1f));
            fill.SetParent(fillPivot, false);
            fill.localPosition = new Vector3(BAR_WIDTH * 0.5f, 0f, 0f);
            fill.localScale = new Vector3(BAR_WIDTH, 0.20f, 0.02f);
            barFill = fillPivot;

            // only this counter over the monster: hide the unit's own small health bars (two bars looked broken)
            foreach (var hb in boss.GetComponentsInChildren<Simple3DHealthBar>(true)) hb.gameObject.SetActive(false);
            foreach (var hb in boss.GetComponentsInChildren<ThomasDev.HealthSystem.HealthBarUI>(true)) hb.gameObject.SetActive(false);

            boss.OnMobHealthChanged += HandleHealthChanged;
            boss.OnMobDied += HandleDied;
            HandleHealthChanged(boss.Health, maxHp);
            LateUpdate();
        }

        private Transform MakeQuad(string name, Material baseMat, Color c)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Cube);
            q.name = name;
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(transform, false);
            var r = q.GetComponent<MeshRenderer>();
            var m = new Material(baseMat);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return q.transform;
        }

        private void HandleHealthChanged(int current, int max)
        {
            int hp = Mathf.Max(0, current);
            if (hp == targetHp) return;
            if (shownHpF < 0f || hp > shownHpF) shownHpF = hp;   // first value / healed: jump
            targetHp = hp;
            punch = 1f;
            RefreshDisplay();
        }

        private void RefreshDisplay()
        {
            int show = Mathf.CeilToInt(shownHpF - 0.001f);
            if (show == shownHp) return;
            shownHp = show;
            if (hpText != null) hpText.text = show.ToString();
            if (barFill != null) barFill.localScale = new Vector3(Mathf.Clamp01(shownHpF / maxHp), 1f, 1f);
        }

        private void HandleDied(MobUnit unit)
        {
            HandleHealthChanged(0, maxHp);
            deathTimer = 0.9f;   // counts down to 0, shows it a moment, then goes
        }

        private void LateUpdate()
        {
            if (deathTimer >= 0f)
            {
                deathTimer -= Time.deltaTime;
                if (deathTimer <= 0f) { Destroy(gameObject); return; }
            }
            else if (boss == null || !boss.gameObject.activeInHierarchy)
            {
                Destroy(gameObject);
                return;
            }

            if (boss != null)
                transform.position = boss.transform.position + new Vector3(0f, headHeight + 0.5f, 0f);

            Camera cam = Camera.main;
            transform.rotation = cam != null ? cam.transform.rotation : Quaternion.Euler(29f, 0f, 0f);

            // smooth countdown (user: the number jumped unevenly); never more than ~0.25 s behind the real HP
            if (targetHp >= 0 && shownHpF > targetHp)
            {
                float gap = shownHpF - targetHp;
                shownHpF = Mathf.Max(targetHp, shownHpF - Mathf.Max(gap * 8f, maxHp * 0.25f) * Time.deltaTime);
                RefreshDisplay();
            }

            punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 6f);
            transform.localScale = Vector3.one * (1f + 0.12f * punch);
        }

        private void OnDestroy()
        {
            if (boss != null)
            {
                boss.OnMobHealthChanged -= HandleHealthChanged;
                boss.OnMobDied -= HandleDied;
            }
        }
    }
}
