using UnityEngine;

namespace MobControl.Combat
{
    /// <summary>
    /// Single source of truth for what the WEAPONS and SQUAD UPGRADE menus change in gameplay.
    /// Values are read from PlayerPrefs once (Refresh) and cached: bullets read them dozens of times a second and
    /// PlayerPrefs is a slow JNI call on Android.
    ///
    /// Menu levels start at 1 (= not upgraded); every purchased level counts as 1 bonus level.
    ///   Weapon DAMAGE    +10% bullet damage per level
    ///   Weapon FIRE RATE +0.4 shots/s per level
    ///   Weapon RANGE     +4 m bullet reach per level
    ///   Weapon MAGAZINE  +6% fire rate per level (longer bursts → more bullets per second)
    ///   Squad DAMAGE     +15% bullet damage per level (all soldiers)
    /// The squad carries the assault rifle only (Shotgun / Sniper / Minigun removed 1 Dec 2026 at the user's request).
    /// </summary>
    public static class WeaponLoadout
    {
        public static readonly string[] Keys = { "AssaultRifle" };
        public const string SelectedPref = "ZombieSquad_SelectedWeapon";

        public static string Selected { get; private set; } = "AssaultRifle";
        /// <summary>Shots per second multiplier of the gun type (before upgrades).</summary>
        public static float TypeFireMul { get; private set; } = 1f;
        /// <summary>Shots per second added by the FIRE RATE upgrade.</summary>
        public static float FireRateBonus { get; private set; }
        /// <summary>Final multiplier on shots per second from the MAGAZINE upgrade.</summary>
        public static float MagazineFireMul { get; private set; } = 1f;
        /// <summary>Bullet damage multiplier: gun type × weapon DAMAGE × SOLDIER DAMAGE.</summary>
        public static float DamageMul { get; private set; } = 1f;
        /// <summary>Extra metres of bullet reach (gun type + RANGE upgrade).</summary>
        public static float RangeBonus { get; private set; }

        private static bool s_loaded;

        public static int WeaponLevel(string weapon, string stat)
        {
            return Mathf.Clamp(PlayerPrefs.GetInt("ZombieSquad_Wep_" + weapon + "_" + stat, 1), 1, 10);
        }

        public static void EnsureLoaded()
        {
            if (!s_loaded) Refresh();
        }

        /// <summary>Re-read the menu choices. Call after selecting a gun or buying an upgrade, and at run start.</summary>
        public static void Refresh()
        {
            s_loaded = true;
            string w = PlayerPrefs.GetString(SelectedPref, "AssaultRifle");
            if (System.Array.IndexOf(Keys, w) < 0) w = "AssaultRifle";   // old saves stored "M41D"
            Selected = w;

            const float typeDmg = 1f, typeRange = 0f, typeFire = 1f;   // per-gun character hook (one gun for now)

            int dmgLv = WeaponLevel(w, "Damage") - 1;
            int fireLv = WeaponLevel(w, "FireRate") - 1;
            int rangeLv = WeaponLevel(w, "Range") - 1;
            int magLv = WeaponLevel(w, "Magazine") - 1;
            int squadDmgLv = Mathf.Max(0, PlayerPrefs.GetInt("ZombieSquad_Upgrade_Damage", 1) - 1);

            TypeFireMul = typeFire;
            FireRateBonus = fireLv * 0.4f;
            MagazineFireMul = 1f + 0.06f * magLv;
            DamageMul = typeDmg * (1f + 0.10f * dmgLv) * (1f + 0.15f * squadDmgLv);
            RangeBonus = typeRange + rangeLv * 4f;
        }

        // ---------------- 3D model of the held gun ----------------
        // Models follow the Assault Rifle convention: +Z = barrel forward, +Y up, grip at the origin, metres.
        // Resources/Models/Weapon_<Key>.obj + Resources/Materials/M_Weapon_<Key>.mat; the rifle keeps its own files.
        // A gun without a model falls back to the rifle, so a missing asset never leaves the soldier empty-handed.
        private static readonly System.Collections.Generic.Dictionary<string, Mesh> s_meshes = new System.Collections.Generic.Dictionary<string, Mesh>();
        private static readonly System.Collections.Generic.Dictionary<string, bool> s_ownModel = new System.Collections.Generic.Dictionary<string, bool>();
        private static readonly System.Collections.Generic.Dictionary<string, Material> s_mats = new System.Collections.Generic.Dictionary<string, Material>();

        /// <summary>Muzzle position (local to the gun object) per gun, measured on each model's barrel tip.</summary>
        public static Vector3 MuzzleLocal(string key)
        {
            return new Vector3(0f, 0.08f, 0.52f);
        }

        public static bool TryGetModel(string key, out Mesh mesh, out Material mat)
        {
            if (!s_meshes.TryGetValue(key, out mesh))
            {
                mesh = null;
                // new Meshy model (matches the menu card) first, then the original rifle
                GameObject go = Resources.Load<GameObject>("Models/Weapon_" + key);
                bool own = go != null;
                if (!own && key == "AssaultRifle")
                    go = Resources.Load<GameObject>("Models/AssaultRifle_GameReady") ?? Resources.Load<GameObject>("Prefabs/Gun_M41D");
                s_ownModel[key] = own;
                if (go != null)
                {
                    MeshFilter mf = go.GetComponentInChildren<MeshFilter>();
                    if (mf != null) mesh = mf.sharedMesh;
                }
                s_meshes[key] = mesh;
            }
            if (!s_mats.TryGetValue(key, out mat))
            {
                bool own = s_ownModel.TryGetValue(key, out bool o) && o;
                mat = Resources.Load<Material>(own ? "Materials/M_Weapon_" + key : "Materials/M_MeshyAssaultRifle");
                s_mats[key] = mat;
            }
            return mesh != null;
        }

        /// <summary>Puts the selected gun's mesh on a soldier's "AssaultRifle_Meshy" object (leader or ally clone).</summary>
        public static void ApplyModel(Transform gun)
        {
            if (gun == null) return;
            EnsureLoaded();
            string key = Selected;
            if (!TryGetModel(key, out Mesh mesh, out Material mat))
            {
                key = "AssaultRifle";
                if (!TryGetModel(key, out mesh, out mat)) return;   // editor fallback paths in EnsureEquippedWeapon handle this
            }
            MeshFilter f = gun.GetComponent<MeshFilter>();
            if (f == null) f = gun.gameObject.AddComponent<MeshFilter>();
            if (f.sharedMesh != mesh) f.sharedMesh = mesh;
            MeshRenderer r = gun.GetComponent<MeshRenderer>();
            if (r == null) r = gun.gameObject.AddComponent<MeshRenderer>();
            if (mat != null && r.sharedMaterial != mat) r.sharedMaterial = mat;
            Transform mp = gun.Find("MuzzleFirePoint");
            // the Meshy squad-sheet rifle's barrel sits higher than the original rifle's (measured: y 0.197 at the tip)
            bool own = s_ownModel.TryGetValue(key, out bool o) && o;
            if (mp != null) mp.localPosition = own ? new Vector3(0f, 0.197f, 0.50f) : MuzzleLocal(key);
        }
    }
}
