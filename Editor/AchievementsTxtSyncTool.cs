#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using UdonSharpEditor;

public class AchievementsTxtSyncTool : EditorWindow
{
    private const string TxtAssetPath = "Assets/!!!Admin System/AchievementManager/AchievementsAndPowerups.txt";

    [MenuItem("Tools/Sync Achievements & Powerups From TXT")]
    public static void SyncFromTxt()
    {
        if (!File.Exists(TxtAssetPath))
        {
            Debug.LogError("Could not find TXT catalog at: " + TxtAssetPath);
            return;
        }

        AchievementManager manager = FindObjectOfType<AchievementManager>();
        AchievementPowerupShop shop = FindObjectOfType<AchievementPowerupShop>();

        if (manager == null || shop == null)
        {
            Debug.LogError("Place ModularAchievementShopAddon (with AchievementManager & AchievementPowerupShop) in the active scene first.");
            return;
        }

        if (manager.definitionsRoot == null)
        {
            GameObject defsGo = new GameObject("Achievements");
            defsGo.transform.SetParent(manager.transform, false);
            manager.definitionsRoot = defsGo.transform;
        }

        if (shop.powerupsRoot == null)
        {
            GameObject pwrsGo = new GameObject("Powerups");
            pwrsGo.transform.SetParent(shop.transform, false);
            shop.powerupsRoot = pwrsGo.transform;
        }

        Dictionary<string, AchievementDefinition> existingDefs = new Dictionary<string, AchievementDefinition>();
        for (int i = 0; i < manager.definitionsRoot.childCount; i++)
        {
            AchievementDefinition d = manager.definitionsRoot.GetChild(i).GetComponent<AchievementDefinition>();
            if (d != null && !string.IsNullOrEmpty(d.achievementId) && !existingDefs.ContainsKey(d.achievementId))
                existingDefs.Add(d.achievementId, d);
        }

        Dictionary<string, PowerupDefinition> existingPwrs = new Dictionary<string, PowerupDefinition>();
        for (int i = 0; i < shop.powerupsRoot.childCount; i++)
        {
            PowerupDefinition p = shop.powerupsRoot.GetChild(i).GetComponent<PowerupDefinition>();
            if (p != null && !string.IsNullOrEmpty(p.powerupId) && !existingPwrs.ContainsKey(p.powerupId))
                existingPwrs.Add(p.powerupId, p);
        }

        string[] lines = File.ReadAllLines(TxtAssetPath);
        int achSynced = 0;
        int pwrSynced = 0;

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;

            string[] parts = line.Split('|');
            for (int p = 0; p < parts.Length; p++) parts[p] = parts[p].Trim();

            if (parts[0].Equals("ACH", StringComparison.OrdinalIgnoreCase) && parts.Length >= 10)
            {
                string id = parts[1];
                AchievementDefinition def;
                if (!existingDefs.TryGetValue(id, out def))
                {
                    GameObject go = new GameObject("Ach_" + id);
                    go.transform.SetParent(manager.definitionsRoot, false);
                    def = go.AddUdonSharpComponent<AchievementDefinition>();
                    existingDefs[id] = def;
                }

                def.achievementId = id;
                def.title = parts[2];
                def.isHidden = ParseBool01(parts[3]);
                def.progressUnitLabel = parts[4];
                def.tierThresholds = ParseFloatCsv(parts[5], new float[] { 1f });
                def.pointsPerTier = ParseIntCsv(parts[6], new int[] { 25 });
                def.directUnlockAtTier = ParseIntSafe(parts[7], 0);
                def.autoGrantPowerupId = parts[8];
                def.description = parts[9];

                EditorUtility.SetDirty(def);
                CopyProxySafe(def);
                achSynced++;
            }
            else if (parts[0].Equals("PWR", StringComparison.OrdinalIgnoreCase) && parts.Length >= 19)
            {
                string id = parts[1];
                PowerupDefinition pwr;
                if (!existingPwrs.TryGetValue(id, out pwr))
                {
                    GameObject go = new GameObject("Pwr_" + id);
                    go.transform.SetParent(shop.powerupsRoot, false);
                    pwr = go.AddUdonSharpComponent<PowerupDefinition>();
                    existingPwrs[id] = pwr;
                }

                pwr.powerupId = id;
                pwr.pointCost = ParseIntSafe(parts[2], 50);
                pwr.grantsDoubleJump = ParseBool01(parts[3]);
                pwr.extraAirJumps = ParseIntSafe(parts[4], 1);
                pwr.doubleJumpVelocity = ParseFloatSafe(parts[5], 6.2f);
                pwr.grantsAirDash = ParseBool01(parts[6]);
                pwr.airDashSpeed = ParseFloatSafe(parts[7], 10.5f);
                pwr.airDashUpwardLift = ParseFloatSafe(parts[8], 1.5f);
                pwr.capFallSpeed = ParseBool01(parts[9]);
                pwr.maxFallSpeed = ParseFloatSafe(parts[10], -2.2f);
                pwr.walkSpeedMultiplier = ParseFloatSafe(parts[11], 1f);
                pwr.runSpeedMultiplier = ParseFloatSafe(parts[12], 1f);
                pwr.jumpImpulseMultiplier = ParseFloatSafe(parts[13], 1f);
                pwr.gravityMultiplier = ParseFloatSafe(parts[14], 1f);
                pwr.followLocalPlayerPosition = ParseBool01(parts[15]);
                pwr.bobAura = ParseBool01(parts[16]);
                pwr.displayName = parts[17];
                pwr.description = parts[18];

                EditorUtility.SetDirty(pwr);
                CopyProxySafe(pwr);
                pwrSynced++;
            }
        }

        EditorUtility.SetDirty(manager);
        EditorUtility.SetDirty(shop);
        CopyProxySafe(manager);
        CopyProxySafe(shop);

        Debug.Log("Synced from TXT: " + achSynced + " achievements, " + pwrSynced + " powerups.");
    }

    private static void CopyProxySafe(UdonSharp.UdonSharpBehaviour b)
    {
        if (b == null) return;
        if (UdonSharpEditorUtility.GetUdonSharpProgramAsset(b) != null)
        {
            UdonSharpEditorUtility.CopyProxyToUdon(b);
        }
    }

    private static bool ParseBool01(string s)
    {
        return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    private static int ParseIntSafe(string s, int fallback)
    {
        int v;
        return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
    }

    private static float ParseFloatSafe(string s, float fallback)
    {
        float v;
        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
    }

    private static float[] ParseFloatCsv(string csv, float[] fallback)
    {
        if (string.IsNullOrEmpty(csv)) return fallback;
        string[] split = csv.Split(',');
        List<float> list = new List<float>();
        for (int i = 0; i < split.Length; i++)
        {
            float v;
            if (float.TryParse(split[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                list.Add(v);
        }
        return list.Count > 0 ? list.ToArray() : fallback;
    }

    private static int[] ParseIntCsv(string csv, int[] fallback)
    {
        if (string.IsNullOrEmpty(csv)) return fallback;
        string[] split = csv.Split(',');
        List<int> list = new List<int>();
        for (int i = 0; i < split.Length; i++)
        {
            int v;
            if (int.TryParse(split[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                list.Add(v);
        }
        return list.Count > 0 ? list.ToArray() : fallback;
    }
}
#endif