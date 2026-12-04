using UnityEngine;

namespace MobControl.Core
{
    /// <summary>
    /// One-time level-progress wipe when a new game series ships (Level 1 changed, so every tester starts from
    /// Level 1 again — also after an update over an old install, or a reinstall that Android restores from backup).
    /// Runs before the first scene loads. Only LEVEL progress is cleared: coins, diamonds, upgrades, heroes,
    /// weapons, daily reward and settings are kept.
    /// To force another reset in a future APK, bump PROGRESS_VERSION.
    /// </summary>
    public static class ProgressResetOnUpdate
    {
        private const int PROGRESS_VERSION = 1;
        private const string PREF_PROGRESS_VERSION = "ZS_ProgressVersion";
        private const int MAX_LEVELS = 100;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ResetIfOld()
        {
            if (PlayerPrefs.GetInt(PREF_PROGRESS_VERSION, 0) >= PROGRESS_VERSION) return;

            // unlocked level + stars (both the current UI keys and the older progression-manager keys)
            PlayerPrefs.DeleteKey("ZombieRunner_UnlockedLevel");
            PlayerPrefs.DeleteKey("mc_unlocked_level");
            for (int i = 0; i <= MAX_LEVELS; i++)
            {
                PlayerPrefs.DeleteKey("ZombieRunner_Stars_Lvl_" + i);
                PlayerPrefs.DeleteKey("mc_stars_lvl_" + i);
            }

            // map / story state tied to level progress
            PlayerPrefs.DeleteKey("ZS_MapWorld");              // back on the forest map
            PlayerPrefs.DeleteKey("ZS_World2IntroPlayed");     // jungle chopper story plays again when earned
            PlayerPrefs.DeleteKey("ActivePlayingLevel");
            PlayerPrefs.DeleteKey("L1_TUTORIAL_DONE");         // new Level 1: show its hints once more

            PlayerPrefs.SetInt(PREF_PROGRESS_VERSION, PROGRESS_VERSION);
            PlayerPrefs.Save();
            Debug.Log($"[ProgressReset] Level progress reset for save version {PROGRESS_VERSION}.");
        }
    }
}
