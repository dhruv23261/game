using System.Collections.Generic;
using UnityEngine;

namespace MobControl.Combat
{
    /// <summary>
    /// Puts the hero picked on the CHARACTERS screen on the squad: Resources/Heroes/&lt;Hero&gt;.fbx (Meshy, Mixamo skeleton,
    /// made from the menu art in one sheet, 1 Dec 2026). The rigged body replaces the leader's "Visual_Mob"; allies are
    /// clones of the leader, so they follow when the squad is rebuilt.
    /// The game's MobAnimator stays in charge (same parameters/states); an override controller swaps its two clips:
    ///   RunAndShoot → Walk_Forward_While_Shooting_inplace,   FistFight (pre-swipe boxing idle) → Boxing_Practice_inplace.
    /// Anything missing → the old soldier stays, so a bad asset never leaves the player invisible.
    /// </summary>
    public static class HeroVisuals
    {
        public const string ShootClip = "Walk_Forward_While_Shooting_inplace";
        public const string IdleClip = "Boxing_Practice_inplace";
        private const float FallbackHeight = 1.35f;

        private static readonly Dictionary<string, GameObject> s_prefabs = new Dictionary<string, GameObject>();
        private static Material s_mat;
        private static AnimationClip s_baseShoot, s_baseIdle;

        /// <summary>Hero currently worn by the leader ("" = the original soldier visual).</summary>
        public static string Worn { get; private set; } = "";

        private static GameObject Prefab(string hero)
        {
            if (!s_prefabs.TryGetValue(hero, out GameObject go))
            {
                go = Resources.Load<GameObject>("Heroes/" + hero);
                s_prefabs[hero] = go;
            }
            return go;
        }

        /// <summary>Swap the leader's body to <paramref name="hero"/>. Returns true when the visual was replaced.</summary>
        public static bool Apply(PlayerRunnerController runner, string hero)
        {
            if (runner == null) return false;
            Transform old = runner.transform.Find("Visual_Mob");
            if (old == null) return false;                       // not built yet (NewRoadBuilder adds it)
            HeroTag worn = old.GetComponent<HeroTag>();
            if (worn != null && worn.hero == hero) return false;

            GameObject prefab = Prefab(hero) ?? Prefab("Soldier");
            if (prefab == null) return false;

            Animator oldAnim = old.GetComponentInChildren<Animator>();
            RuntimeAnimatorController baseCtrl = oldAnim != null ? oldAnim.runtimeAnimatorController : null;
            if (baseCtrl is AnimatorOverrideController aoc) baseCtrl = aoc.runtimeAnimatorController;
            if (baseCtrl == null) baseCtrl = Resources.Load<RuntimeAnimatorController>("Animations/MobAnimator");
            if (baseCtrl == null) return false;
            CaptureBaseClips(oldAnim, baseCtrl);

            float targetH = Height(old.gameObject);
            if (targetH < 0.5f || targetH > 4f) targetH = FallbackHeight;

            GameObject vis = Object.Instantiate(prefab, runner.transform);
            vis.name = "Visual_Mob";
            vis.transform.localPosition = old.localPosition;
            vis.transform.localRotation = Quaternion.identity;
            vis.transform.localScale = Vector3.one;
            float h = Height(vis);
            float scale = h > 0.001f ? targetH / h : 1f;
            vis.transform.localScale = Vector3.one * scale;
            vis.AddComponent<HeroTag>().hero = hero;

            if (s_mat == null) s_mat = Resources.Load<Material>("Heroes/M_SquadHeroes");
            foreach (var r in vis.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (s_mat != null) r.sharedMaterial = s_mat;
                r.updateWhenOffscreen = false;
                if (MobControl.Core.MobilePerformance.Active) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            Animator anim = vis.GetComponent<Animator>();
            if (anim == null) anim = vis.AddComponent<Animator>();
            anim.runtimeAnimatorController = BuildOverride(baseCtrl, vis);
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // the old body goes away now (renamed + hidden first, so Find / GetComponentInChildren never see it again)
            old.name = "Visual_Mob_Old";
            old.gameObject.SetActive(false);
            old.SetParent(null, false);   // ally clones are made from the leader this frame: they must not copy it
            Object.Destroy(old.gameObject);

            runner.OnVisualReplaced(scale);
            Worn = hero;
            return true;
        }

        private static float Height(GameObject go)
        {
            bool any = false;
            Bounds b = default;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any ? b.size.y : 0f;
        }

        /// <summary>The base controller's two clips share the name "mixamo.com", so find them by playing each state once.</summary>
        private static void CaptureBaseClips(Animator oldAnim, RuntimeAnimatorController baseCtrl)
        {
            if (s_baseShoot != null && s_baseIdle != null) return;
            if (oldAnim == null || !oldAnim.isActiveAndEnabled) return;
            RuntimeAnimatorController keep = oldAnim.runtimeAnimatorController;
            oldAnim.runtimeAnimatorController = baseCtrl;
            s_baseShoot = ClipOfState(oldAnim, "RunAndShoot");
            s_baseIdle = ClipOfState(oldAnim, "FistFight");
            oldAnim.runtimeAnimatorController = keep;
        }

        private static AnimationClip ClipOfState(Animator a, string state)
        {
            int hash = Animator.StringToHash(state);
            if (!a.HasState(0, hash)) return null;
            a.Play(hash, 0, 0f);
            a.Update(0f);
            var info = a.GetCurrentAnimatorClipInfo(0);
            return info.Length > 0 ? info[0].clip : null;
        }

        private static RuntimeAnimatorController BuildOverride(RuntimeAnimatorController baseCtrl, GameObject vis)
        {
            AnimationClip shoot = null, idle = null, charge = null;
            foreach (var c in Resources.LoadAll<AnimationClip>("Heroes/" + vis.GetComponent<HeroTag>().hero))
            {
                if (c.name == ShootClip) shoot = c;
                else if (c.name == IdleClip) idle = c;
                else if (c.name == "Rifle_Charge_inplace") charge = c;
            }
            if (shoot == null) shoot = charge;
            var ov = new AnimatorOverrideController(baseCtrl) { name = "HeroOverride" };
            var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            ov.GetOverrides(pairs);
            for (int i = 0; i < pairs.Count; i++)
            {
                AnimationClip orig = pairs[i].Key;
                AnimationClip use;
                if (orig == s_baseIdle) use = idle;
                else if (orig == s_baseShoot) use = shoot;
                else use = (s_baseShoot == null && s_baseIdle == null) ? (i == 0 ? shoot : idle) : shoot;   // unknown: shooting
                pairs[i] = new KeyValuePair<AnimationClip, AnimationClip>(orig, use ?? shoot ?? idle);
            }
            ov.ApplyOverrides(pairs);
            return ov;
        }
    }

    /// <summary>Marks a Visual_Mob as a swapped-in hero body.</summary>
    public class HeroTag : MonoBehaviour
    {
        public string hero;
    }
}
