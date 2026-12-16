#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UdonSharpEditor;
using VRC.SDK3.Components;

public class ModularAchievementShopGenerator : EditorWindow
{
    [MenuItem("Tools/KershVRC/Generate Achievement Board + Powerup Shop")]
	
	
    public static void GeneratePrefab()
    {
        string folderPath = "Assets/GeneratedPrefabs";
        if (!AssetDatabase.IsValidFolder(folderPath))
        {
            AssetDatabase.CreateFolder("Assets", "GeneratedPrefabs");
        }

        GameObject root = new GameObject("ModularAchievementShopAddon");
        AudioSource audio = root.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 0f;

        AchievementManager manager = root.AddUdonSharpComponent<AchievementManager>();
        AchievementPowerupShop shop = root.AddUdonSharpComponent<AchievementPowerupShop>();
        manager.powerupShop = shop;
        manager.toastAudioSource = audio;
        shop.shopAudioSource = audio;

        // --- 1. Achievements Container ---
        GameObject defsRoot = new GameObject("Achievements");
        defsRoot.transform.SetParent(root.transform, false);
        manager.definitionsRoot = defsRoot.transform;

        CreateDef(defsRoot.transform, "jumps", "Skywalker", "Jump across the world. Tier 5 unlocks Double Jump!", false,
            new float[] { 10f, 50f, 250f, 1000f, 5000f }, new int[] { 10, 20, 35, 50, 100 }, 5, "double_jump");
        CreateDef(defsRoot.transform, "distance", "Marathoner", "Travel across the map.", false,
            new float[] { 100f, 500f, 2000f, 10000f, 50000f }, new int[] { 10, 20, 35, 50, 100 }, 0, "");
        CreateDef(defsRoot.transform, "playtime", "Timekeeper", "Spend cumulative time in the world.", false,
            new float[] { 300f, 1800f, 7200f, 36000f, 180000f }, new int[] { 15, 25, 50, 75, 150 }, 0, "");
        CreateDef(defsRoot.transform, "lonewolf", "Lone Wolf", "Spend time in an instance with 2 or fewer players.", false,
            new float[] { 300f, 1200f, 3600f, 18000f, 72000f }, new int[] { 15, 25, 45, 75, 120 }, 0, "");
        CreateDef(defsRoot.transform, "socialite", "Socialite", "Spend time in a lively instance (6+ players).", false,
            new float[] { 300f, 1200f, 3600f, 18000f, 72000f }, new int[] { 15, 25, 45, 75, 120 }, 0, "");
        CreateDef(defsRoot.transform, "interactions", "Tinkerer", "Interact with world objects and switches.", false,
            new float[] { 10f, 50f, 200f, 1000f, 5000f }, new int[] { 10, 20, 35, 50, 100 }, 0, "");
        CreateDef(defsRoot.transform, "airborne", "Frequent Flyer", "Spend cumulative seconds airborne.", false,
            new float[] { 10f, 60f, 300f, 1200f, 3600f }, new int[] { 10, 20, 35, 50, 100 }, 0, "");
        CreateDef(defsRoot.transform, "sideeye", "Side-Eye", "Angle your eye bone relative to your head.", true,
            new float[] { 10f }, new int[] { 50 }, 0, "");
        CreateDef(defsRoot.transform, "nightowl", "Night Owl", "Visit between midnight and 4 AM.", true,
            new float[] { 1f }, new int[] { 50 }, 0, "");
        CreateDef(defsRoot.transform, "completionist", "Completionist", "Unlock every non-hidden achievement.", false,
            new float[] { 1f }, new int[] { 250 }, 0, "");

        // --- 2. Powerups Container ---
        GameObject pwrsRoot = new GameObject("Powerups");
        pwrsRoot.transform.SetParent(root.transform, false);
        shop.powerupsRoot = pwrsRoot.transform;

        CreatePowerup(pwrsRoot.transform, "double_jump", "Double Jump", "Jump a second time in mid-air.", 100, true, 1f, 1f, 1f, 1f, false);
        CreatePowerup(pwrsRoot.transform, "speed_boost", "Sprint Boost", "Increases walk and run speed by 35%.", 75, false, 1.35f, 1.35f, 1f, 1f, false);
        CreatePowerup(pwrsRoot.transform, "low_grav", "Moon Boots", "Reduces gravity by 30% for floaty jumps.", 90, false, 1f, 1f, 1f, 0.7f, false);
        CreatePowerup(pwrsRoot.transform, "player_aura", "Champion Aura", "Equips a glowing aura around you (assign particle/mesh to Active Objects).", 120, false, 1f, 1f, 1f, 1f, true);
        CreatePowerup(pwrsRoot.transform, "vip_door", "Secret Lounge Key", "Unlocks the hidden VIP door (assign door to Inactive Objects).", 150, false, 1f, 1f, 1f, 1f, false);

        // --- 3. World-Space Achievements Board (Left) ---
        GameObject achBoard = CreateBoardCanvas(root.transform, "WorldAchievementBoard", new Vector3(-0.75f, 1.4f, 0f),
            "ACHIEVEMENTS", "PROGRESS: 0 / 0 TIERS UNLOCKED", out TextMeshProUGUI achSummary, out Transform achContent);
        manager.boardSummaryText = achSummary;
        manager.boardContentRoot = achContent;
        manager.achievementRowTemplate = CreateAchievementRowTemplate(achContent);

        // --- 4. World-Space Powerup Shop Board (Right) ---
        GameObject shopBoard = CreateBoardCanvas(root.transform, "WorldPowerupShopBoard", new Vector3(0.75f, 1.4f, 0f),
            "POWERUP SHOP", "POINTS: 0", out TextMeshProUGUI shopPointsText, out Transform shopContent);
        shop.pointsBalanceText = shopPointsText;
        shop.shopContentRoot = shopContent;
        shop.shopRowTemplate = CreateShopRowTemplate(shopContent);

        // --- 5. VR + Desktop Head-Locked World-Space Toast HUD ---
        GameObject hudAnchor = new GameObject("VRToastHeadAnchor");
        hudAnchor.transform.SetParent(root.transform, false);
        manager.toastHudAnchor = hudAnchor.transform;

        GameObject hudCanvasObj = new GameObject("ToastWorldCanvas");
        hudCanvasObj.transform.SetParent(hudAnchor.transform, false);
        Canvas hudCanvas = hudCanvasObj.AddComponent<Canvas>();
        hudCanvas.renderMode = RenderMode.WorldSpace;
        hudCanvasObj.AddComponent<CanvasScaler>();

        RectTransform hudCanvasRect = hudCanvasObj.GetComponent<RectTransform>();
        hudCanvasRect.sizeDelta = new Vector2(600f, 180f);
        hudCanvasRect.localScale = new Vector3(0.001f, 0.001f, 0.001f);

        GameObject toastObj = new GameObject("ToastPanel");
        toastObj.transform.SetParent(hudCanvasObj.transform, false);
        RectTransform toastRect = toastObj.AddComponent<RectTransform>();
        toastRect.anchorMin = new Vector2(0.5f, 0.5f);
        toastRect.anchorMax = new Vector2(0.5f, 0.5f);
        toastRect.pivot = new Vector2(0.5f, 0.5f);
        toastRect.anchoredPosition = Vector2.zero;
        toastRect.sizeDelta = new Vector2(540f, 120f);
        toastObj.AddComponent<Image>().color = new Color(0.09f, 0.11f, 0.16f, 0.96f);
        CanvasGroup cg = toastObj.AddComponent<CanvasGroup>();

		manager.toastPanel = toastObj;
		manager.toastPanelRect = toastRect;
		manager.toastCanvasGroup = cg;

        GameObject tIcon = new GameObject("ToastIcon");
        tIcon.transform.SetParent(toastObj.transform, false);
        RectTransform tIconRect = tIcon.AddComponent<RectTransform>();
        tIconRect.anchorMin = new Vector2(0f, 0.5f);
        tIconRect.anchorMax = new Vector2(0f, 0.5f);
        tIconRect.anchoredPosition = new Vector2(58f, 0f);
        tIconRect.sizeDelta = new Vector2(80f, 80f);
        manager.toastIconImage = tIcon.AddComponent<Image>();

        GameObject tTier = new GameObject("ToastTier");
        tTier.transform.SetParent(toastObj.transform, false);
        RectTransform tTierRect = tTier.AddComponent<RectTransform>();
        tTierRect.anchorMin = new Vector2(0f, 1f);
        tTierRect.anchorMax = new Vector2(1f, 1f);
        tTierRect.offsetMin = new Vector2(115f, -34f);
        tTierRect.offsetMax = new Vector2(-15f, -6f);
        TextMeshProUGUI tTierTmp = tTier.AddComponent<TextMeshProUGUI>();
        tTierTmp.fontSize = 19f;
        tTierTmp.fontStyle = FontStyles.Bold;
        tTierTmp.color = new Color(1f, 0.82f, 0.25f);
        manager.toastTierText = tTierTmp;

        GameObject tTitle = new GameObject("ToastTitle");
        tTitle.transform.SetParent(toastObj.transform, false);
        RectTransform tTitleRect = tTitle.AddComponent<RectTransform>();
        tTitleRect.anchorMin = new Vector2(0f, 0.45f);
        tTitleRect.anchorMax = new Vector2(1f, 0.78f);
        tTitleRect.offsetMin = new Vector2(115f, 0f);
        tTitleRect.offsetMax = new Vector2(-15f, 0f);
        TextMeshProUGUI tTitleTmp = tTitle.AddComponent<TextMeshProUGUI>();
        tTitleTmp.fontSize = 26f;
        tTitleTmp.fontStyle = FontStyles.Bold;
        tTitleTmp.color = Color.white;
        manager.toastTitleText = tTitleTmp;

        GameObject tDesc = new GameObject("ToastDesc");
        tDesc.transform.SetParent(toastObj.transform, false);
        RectTransform tDescRect = tDesc.AddComponent<RectTransform>();
        tDescRect.anchorMin = new Vector2(0f, 0.08f);
        tDescRect.anchorMax = new Vector2(1f, 0.45f);
        tDescRect.offsetMin = new Vector2(115f, 0f);
        tDescRect.offsetMax = new Vector2(-15f, 0f);
        TextMeshProUGUI tDescTmp = tDesc.AddComponent<TextMeshProUGUI>();
        tDescTmp.fontSize = 19f;
        tDescTmp.color = new Color(0.8f, 0.84f, 0.9f);
        manager.toastDescText = tDescTmp;

        UdonSharpEditorUtility.CopyProxyToUdon(manager);
        UdonSharpEditorUtility.CopyProxyToUdon(shop);

        string prefabPath = folderPath + "/ModularAchievementShopAddon.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        DestroyImmediate(root);

        AssetDatabase.Refresh();
        Debug.Log("Generated ModularAchievementShopAddon prefab at: " + prefabPath);
    }

    private static void CreateDef(Transform parent, string id, string title, string desc, bool hidden,
        float[] tiers, int[] points, int directTier, string freePowerup)
    {
        GameObject obj = new GameObject("Ach_" + id);
        obj.transform.SetParent(parent, false);
        AchievementDefinition def = obj.AddUdonSharpComponent<AchievementDefinition>();
        def.achievementId = id;
        def.title = title;
        def.description = desc;
        def.isHidden = hidden;
        def.tierThresholds = tiers;
        def.pointsPerTier = points;
        def.directUnlockAtTier = directTier;
        def.autoGrantPowerupId = freePowerup;
        UdonSharpEditorUtility.CopyProxyToUdon(def);
    }

    private static void CreatePowerup(Transform parent, string id, string title, string desc, int cost,
        bool doubleJump, float walkMult, float runMult, float jumpMult, float gravMult, bool followPlayer)
    {
        GameObject obj = new GameObject("Pwr_" + id);
        obj.transform.SetParent(parent, false);
        PowerupDefinition p = obj.AddUdonSharpComponent<PowerupDefinition>();
        p.powerupId = id;
        p.displayName = title;
        p.description = desc;
        p.pointCost = cost;
        p.grantsDoubleJump = doubleJump;
        p.walkSpeedMultiplier = walkMult;
        p.runSpeedMultiplier = runMult;
        p.jumpImpulseMultiplier = jumpMult;
        p.gravityMultiplier = gravMult;
        p.followLocalPlayerPosition = followPlayer;
        UdonSharpEditorUtility.CopyProxyToUdon(p);
    }

    private static GameObject CreateBoardCanvas(Transform parent, string name, Vector3 localPos,
        string headerTitle, string subTitle, out TextMeshProUGUI subTmpOut, out Transform contentOut)
    {
        GameObject boardObj = new GameObject(name);
        boardObj.transform.SetParent(parent, false);
        boardObj.transform.localPosition = localPos;
        Canvas canvas = boardObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        boardObj.AddComponent<CanvasScaler>();
        boardObj.AddComponent<GraphicRaycaster>();
        boardObj.AddComponent<VRCUiShape>();

        RectTransform rect = boardObj.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(900f, 1100f);
        rect.localScale = new Vector3(0.0014f, 0.0014f, 0.0014f);
        boardObj.AddComponent<Image>().color = new Color(0.08f, 0.09f, 0.12f, 0.96f);

        GameObject header = new GameObject("Header");
        header.transform.SetParent(boardObj.transform, false);
        RectTransform headerRect = header.AddComponent<RectTransform>();
        headerRect.anchorMin = new Vector2(0f, 1f);
        headerRect.anchorMax = new Vector2(1f, 1f);
        headerRect.pivot = new Vector2(0.5f, 1f);
        headerRect.sizeDelta = new Vector2(0f, 110f);
        TextMeshProUGUI headerTmp = header.AddComponent<TextMeshProUGUI>();
        headerTmp.text = headerTitle;
        headerTmp.fontSize = 44f;
        headerTmp.fontStyle = FontStyles.Bold;
        headerTmp.alignment = TextAlignmentOptions.Center;
        headerTmp.color = Color.white;

        GameObject sub = new GameObject("SubText");
        sub.transform.SetParent(boardObj.transform, false);
        RectTransform subRect = sub.AddComponent<RectTransform>();
        subRect.anchorMin = new Vector2(0f, 1f);
        subRect.anchorMax = new Vector2(1f, 1f);
        subRect.pivot = new Vector2(0.5f, 1f);
        subRect.anchoredPosition = new Vector2(0f, -85f);
        subRect.sizeDelta = new Vector2(0f, 45f);
        subTmpOut = sub.AddComponent<TextMeshProUGUI>();
        subTmpOut.text = subTitle;
        subTmpOut.fontSize = 25f;
        subTmpOut.fontStyle = FontStyles.Bold;
        subTmpOut.alignment = TextAlignmentOptions.Center;
        subTmpOut.color = new Color(0.55f, 0.85f, 1f);

        GameObject scrollObj = new GameObject("ScrollView");
        scrollObj.transform.SetParent(boardObj.transform, false);
        RectTransform scrollRectTr = scrollObj.AddComponent<RectTransform>();
        scrollRectTr.anchorMin = Vector2.zero;
        scrollRectTr.anchorMax = Vector2.one;
        scrollRectTr.offsetMin = new Vector2(25f, 25f);
        scrollRectTr.offsetMax = new Vector2(-25f, -140f);
        ScrollRect scroll = scrollObj.AddComponent<ScrollRect>();
        scroll.horizontal = false;

        GameObject viewport = new GameObject("Viewport");
        viewport.transform.SetParent(scrollObj.transform, false);
        RectTransform vpRect = viewport.AddComponent<RectTransform>();
        vpRect.anchorMin = Vector2.zero;
        vpRect.anchorMax = Vector2.one;
        vpRect.sizeDelta = Vector2.zero;
        viewport.AddComponent<Image>().color = new Color(0, 0, 0, 0.01f);
        viewport.AddComponent<Mask>().showMaskGraphic = false;
        scroll.viewport = vpRect;

        GameObject content = new GameObject("Content");
        content.transform.SetParent(viewport.transform, false);
        RectTransform contentRect = content.AddComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.sizeDelta = Vector2.zero;
        VerticalLayoutGroup vlg = content.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 12f;
        vlg.childControlHeight = false;
        vlg.childControlWidth = true;
        ContentSizeFitter csf = content.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = contentRect;

        contentOut = content.transform;
        return boardObj;
    }

private static GameObject CreateAchievementRowTemplate(Transform parent)
    {
        GameObject rowTpl = new GameObject("AchRowTemplate");
        rowTpl.transform.SetParent(parent, false);
        rowTpl.AddComponent<RectTransform>().sizeDelta = new Vector2(0f, 104f);
        rowTpl.AddComponent<Image>().color = new Color(0.14f, 0.16f, 0.21f, 1f);

        GameObject iconObj = new GameObject("Icon");
        iconObj.transform.SetParent(rowTpl.transform, false);
        RectTransform iconRect = iconObj.AddComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0f, 0.5f);
        iconRect.anchorMax = new Vector2(0f, 0.5f);
        iconRect.anchoredPosition = new Vector2(48f, 0f);
        iconRect.sizeDelta = new Vector2(68f, 68f);
        iconObj.AddComponent<Image>().color = Color.white;

        GameObject titleObj = new GameObject("TitleText");
        titleObj.transform.SetParent(rowTpl.transform, false);
        RectTransform titleRect = titleObj.AddComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0f, 0.5f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.offsetMin = new Vector2(98f, 0f);
        titleRect.offsetMax = new Vector2(-335f, -8f);
        TextMeshProUGUI titleTmp = titleObj.AddComponent<TextMeshProUGUI>();
        titleTmp.fontSize = 26f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.alignment = TextAlignmentOptions.MidlineLeft;
        titleTmp.color = Color.white;

        GameObject descObj = new GameObject("DescText");
        descObj.transform.SetParent(rowTpl.transform, false);
        RectTransform descRect = descObj.AddComponent<RectTransform>();
        descRect.anchorMin = new Vector2(0f, 0f);
        descRect.anchorMax = new Vector2(1f, 0.5f);
        descRect.offsetMin = new Vector2(98f, 8f);
        descRect.offsetMax = new Vector2(-335f, 0f);
        TextMeshProUGUI descTmp = descObj.AddComponent<TextMeshProUGUI>();
        descTmp.fontSize = 19f;
        descTmp.alignment = TextAlignmentOptions.MidlineLeft;
        descTmp.color = new Color(0.75f, 0.78f, 0.85f);

        // Right-side stack: Tier line -> Single-line count -> EXP progress bar
        GameObject tierObj = new GameObject("TierText");
        tierObj.transform.SetParent(rowTpl.transform, false);
        RectTransform tierRect = tierObj.AddComponent<RectTransform>();
        tierRect.anchorMin = new Vector2(1f, 1f);
        tierRect.anchorMax = new Vector2(1f, 1f);
        tierRect.pivot = new Vector2(1f, 1f);
        tierRect.anchoredPosition = new Vector2(-18f, -12f);
        tierRect.sizeDelta = new Vector2(300f, 28f);
        TextMeshProUGUI tierTmp = tierObj.AddComponent<TextMeshProUGUI>();
        tierTmp.fontSize = 22f;
        tierTmp.fontStyle = FontStyles.Bold;
        tierTmp.alignment = TextAlignmentOptions.MidlineRight;
        tierTmp.enableWordWrapping = false;

        GameObject progObj = new GameObject("ProgressText");
        progObj.transform.SetParent(rowTpl.transform, false);
        RectTransform progRect = progObj.AddComponent<RectTransform>();
        progRect.anchorMin = new Vector2(1f, 1f);
        progRect.anchorMax = new Vector2(1f, 1f);
        progRect.pivot = new Vector2(1f, 1f);
        progRect.anchoredPosition = new Vector2(-18f, -42f);
        progRect.sizeDelta = new Vector2(300f, 24f);
        TextMeshProUGUI progTmp = progObj.AddComponent<TextMeshProUGUI>();
        progTmp.fontSize = 19f;
        progTmp.alignment = TextAlignmentOptions.MidlineRight;
        progTmp.enableWordWrapping = false;

        GameObject barBgObj = new GameObject("ProgressBarBg");
        barBgObj.transform.SetParent(rowTpl.transform, false);
        RectTransform barBgRect = barBgObj.AddComponent<RectTransform>();
        barBgRect.anchorMin = new Vector2(1f, 1f);
        barBgRect.anchorMax = new Vector2(1f, 1f);
        barBgRect.pivot = new Vector2(1f, 1f);
        barBgRect.anchoredPosition = new Vector2(-18f, -74f);
        barBgRect.sizeDelta = new Vector2(300f, 14f);
        barBgObj.AddComponent<Image>().color = new Color(0.06f, 0.07f, 0.1f, 1f);

        GameObject fillObj = new GameObject("Fill");
        fillObj.transform.SetParent(barBgObj.transform, false);
        RectTransform fillRect = fillObj.AddComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        Image fillImg = fillObj.AddComponent<Image>();
        fillImg.color = new Color(0.25f, 0.75f, 1f);
        fillImg.type = Image.Type.Filled;
        fillImg.fillMethod = Image.FillMethod.Horizontal;
        fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
        fillImg.fillAmount = 0f;
		fillImg.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        return rowTpl;
    }

    private static GameObject CreateShopRowTemplate(Transform parent)
    {
        GameObject rowTpl = new GameObject("ShopRowTemplate");
        rowTpl.transform.SetParent(parent, false);
        rowTpl.AddComponent<RectTransform>().sizeDelta = new Vector2(0f, 100f);
        rowTpl.AddComponent<Image>().color = new Color(0.14f, 0.16f, 0.21f, 1f);

        GameObject iconObj = new GameObject("Icon");
        iconObj.transform.SetParent(rowTpl.transform, false);
        RectTransform iconRect = iconObj.AddComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0f, 0.5f);
        iconRect.anchorMax = new Vector2(0f, 0.5f);
        iconRect.anchoredPosition = new Vector2(46f, 0f);
        iconRect.sizeDelta = new Vector2(64f, 64f);
        iconObj.AddComponent<Image>().color = Color.white;

        GameObject titleObj = new GameObject("TitleText");
        titleObj.transform.SetParent(rowTpl.transform, false);
        RectTransform titleRect = titleObj.AddComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0f, 0.5f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.offsetMin = new Vector2(95f, 0f);
        titleRect.offsetMax = new Vector2(-235f, -8f);
        TextMeshProUGUI titleTmp = titleObj.AddComponent<TextMeshProUGUI>();
        titleTmp.fontSize = 26f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.alignment = TextAlignmentOptions.MidlineLeft;
        titleTmp.color = Color.white;

        GameObject descObj = new GameObject("DescText");
        descObj.transform.SetParent(rowTpl.transform, false);
        RectTransform descRect = descObj.AddComponent<RectTransform>();
        descRect.anchorMin = new Vector2(0f, 0f);
        descRect.anchorMax = new Vector2(1f, 0.5f);
        descRect.offsetMin = new Vector2(95f, 8f);
        descRect.offsetMax = new Vector2(-235f, 0f);
        TextMeshProUGUI descTmp = descObj.AddComponent<TextMeshProUGUI>();
        descTmp.fontSize = 19f;
        descTmp.alignment = TextAlignmentOptions.MidlineLeft;
        descTmp.color = new Color(0.75f, 0.78f, 0.85f);

        GameObject btnObj = new GameObject("ActionButton");
        btnObj.transform.SetParent(rowTpl.transform, false);
        RectTransform btnRect = btnObj.AddComponent<RectTransform>();
        btnRect.anchorMin = new Vector2(1f, 0.5f);
        btnRect.anchorMax = new Vector2(1f, 0.5f);
        btnRect.pivot = new Vector2(1f, 0.5f);
        btnRect.anchoredPosition = new Vector2(-16f, 0f);
        btnRect.sizeDelta = new Vector2(205f, 64f);
        btnObj.AddComponent<Image>().color = new Color(0.2f, 0.65f, 0.95f);
        Button btn = btnObj.AddComponent<Button>();

        ShopRowProxy proxy = btnObj.AddUdonSharpComponent<ShopRowProxy>();
        UdonSharpEditorUtility.CopyProxyToUdon(proxy);

        // Wire Unity Button OnClick -> UdonBehaviour.SendCustomEvent("OnClickButton")

VRC.Udon.UdonBehaviour backingUdon = UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy);
UnityEditor.Events.UnityEventTools.AddStringPersistentListener(
    btn.onClick,
    backingUdon.SendCustomEvent,
    "OnClickButton"
);

        GameObject btnTextObj = new GameObject("ButtonText");
        btnTextObj.transform.SetParent(btnObj.transform, false);
        RectTransform btRect = btnTextObj.AddComponent<RectTransform>();
        btRect.anchorMin = Vector2.zero;
        btRect.anchorMax = Vector2.one;
        btRect.sizeDelta = Vector2.zero;
        TextMeshProUGUI btTmp = btnTextObj.AddComponent<TextMeshProUGUI>();
        btTmp.fontSize = 21f;
        btTmp.fontStyle = FontStyles.Bold;
        btTmp.alignment = TextAlignmentOptions.Center;
        btTmp.color = Color.white;

        return rowTpl;
    }
}
#endif