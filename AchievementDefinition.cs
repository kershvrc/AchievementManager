using UdonSharp;
using UnityEngine;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AchievementDefinition : UdonSharpBehaviour
{
    [Header("Identity")]
		[Tooltip("Optional label shown on progress readouts, e.g. 'jumps', 'm', 's', 'mins', 'pts'.")]
public string progressUnitLabel = "";
    public string achievementId = "custom_ach";
    public string title = "New Achievement";
    [TextArea(1, 2)]
    public string description = "Describe how to unlock this achievement.";
    public bool isHidden = false;
	


    [Header("Presentation (Optional Overrides)")]
    public Sprite icon;
    public AudioClip unlockSound;

    [Header("Tier Thresholds & Point Rewards")]
    [Tooltip("Thresholds for Tier 1..N (ascending).")]
    public float[] tierThresholds = new float[] { 1f };

    [Tooltip("Points awarded when reaching each tier. If shorter than tierThresholds, last value is reused.")]
    public int[] pointsPerTier = new int[] { 10, 20, 35, 50, 100 };

    [Header("Optional Direct Reward (Aura / Door / Powerup)")]
    [Tooltip("Tier required to trigger direct unlock (e.g. 5 for max tier, 1 for single-tier). 0 = none.")]
    public int directUnlockAtTier = 0;
    public GameObject[] objectsToEnableOnUnlock;   // e.g., Aura VFX or VIP Door
    public GameObject[] objectsToDisableOnUnlock;  // e.g., Locked Barrier
    public string autoGrantPowerupId = "";         // Optional powerup ID granted for free

    public int GetTierCount()
    {
        if (tierThresholds == null || tierThresholds.Length == 0) return 1;
        return tierThresholds.Length;
    }

    public int EvaluateTier(float value)
    {
        if (tierThresholds == null || tierThresholds.Length == 0)
        {
            return value >= 1f ? 1 : 0;
        }

        int unlocked = 0;
        for (int i = 0; i < tierThresholds.Length; i++)
        {
            float threshold = tierThresholds[i];
            if (threshold > 0f && value >= threshold)
            {
                unlocked = i + 1;
            }
        }
        return unlocked;
    }

    public int GetPointsForTier(int tier)
    {
        if (pointsPerTier == null || pointsPerTier.Length == 0 || tier <= 0) return 0;
        int idx = Mathf.Clamp(tier - 1, 0, pointsPerTier.Length - 1);
        return Mathf.Max(0, pointsPerTier[idx]);
    }

    public void ApplyDirectUnlocks(int currentTier)
    {
        if (directUnlockAtTier <= 0 || currentTier < directUnlockAtTier) return;

        if (objectsToEnableOnUnlock != null)
        {
            for (int i = 0; i < objectsToEnableOnUnlock.Length; i++)
            {
                if (objectsToEnableOnUnlock[i] != null)
                    objectsToEnableOnUnlock[i].SetActive(true);
            }
        }

        if (objectsToDisableOnUnlock != null)
        {
            for (int i = 0; i < objectsToDisableOnUnlock.Length; i++)
            {
                if (objectsToDisableOnUnlock[i] != null)
                    objectsToDisableOnUnlock[i].SetActive(false);
            }
        }
    }
}