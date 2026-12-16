using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.Persistence;
using VRC.Udon.Common;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AchievementManager : UdonSharpBehaviour
{
    [Header("Catalog")]
    public AchievementDefinition[] achievements;

    [Header("Board UI")]
    public Transform boardContentRoot;
    public GameObject achievementRowTemplate;
    public TextMeshProUGUI pointsText;
    public TextMeshProUGUI summaryText;

    [Header("Head-Locked Toast HUD")]
    public Transform toastHudAnchor;
    public GameObject toastPanel;
    public Image toastIcon;
    public TextMeshProUGUI toastTitleText;
    public TextMeshProUGUI toastDescText;
    public TextMeshProUGUI toastPointsText;
    public AudioSource toastAudioSource;
    public AudioClip unlockSound;
    public float toastDuration = 4.0f;
    public Vector3 headToastOffset = new Vector3(0f, -0.18f, 0.95f);

    [Header("World Bounds & Tracking")]
    public float pollInterval = 0.5f;
    public float ceilingY = 120f;
    public float deathPlaneY = -50f;
    public float highAltitudeY = 60f;
    public float sprintSpeedThreshold = 3.5f;

    [Header("External Stat Event Payload")]
    [HideInInspector] public string reportStatId;
    [HideInInspector] public float reportValue;
    [HideInInspector] public bool reportIsDelta = true;

    private VRCPlayerApi _localPlayer;
    private bool _playerDataReady;
    private Vector3 _lastPos;
    private bool _hasLastPos;
    private bool _wasGrounded = true;
    private float _lastHeadPitch;
    private bool _hasHeadPitch;
    private float _nodCooldown;
    private float _sessionStartTime;

    // Core tracked stats
    private float _statJumps;
    private float _statDistance;
    private float _statClimb;
    private float _statFallDistance;
    private float _statSprintTime;
    private float _statAirborneTime;
    private float _statPlaytime;
    private float _statSessionTime;
    private float _statRespawns;
    private float _statHighAltitude;
    private float _statCeilingHit;
    private float _statDeathPlaneHit;
    private float _statStillTime;
    private float _statHeadNods;
    private float _statInteractions;
    private float _statVrJoin;
    private float _statDesktopJoin;

    // Locked-in 11 new achievement stats
    private float _statStreakAny;
    private float _statStreakVr;
    private float _statStreakDesktop;
    private float _statBothPlatformsDays;
    private float _statWeekendVisits;
    private float _statInstancePeakPlayers;
    private float _statPointsSpent;
    private float _statPowerupsOwned;
    private float _statPlatformSwitch;
    private float _statLowGravAirtime;
    private float _statComebackKid;
    private float _currentLowGravAirStreak;

    // Points & UI row cache
    private int _availablePoints;
    private GameObject[] _spawnedRows;
    private TextMeshProUGUI[] _rowTitleTexts;
    private TextMeshProUGUI[] _rowDescTexts;
    private TextMeshProUGUI[] _rowTierTexts;
    private TextMeshProUGUI[] _rowProgressTexts;
    private Image[] _rowFillImages;
    private Image[] _rowIconImages;

    // Toast queue (fixed circular buffer for UdonSharp)
    private const int MAX_TOAST_QUEUE = 32;
    private int[] _toastAchIndices = new int[MAX_TOAST_QUEUE];
    private int[] _toastTiers = new int[MAX_TOAST_QUEUE];
    private int[] _toastPoints = new int[MAX_TOAST_QUEUE];
    private int _toastHead;
    private int _toastTail;
    private int _toastCount;
    private float _toastTimer;
    private bool _toastShowing;

    private void Start()
    {
        _localPlayer = Networking.LocalPlayer;
        _sessionStartTime = Time.time;

        if (achievementRowTemplate != null)
        {
            achievementRowTemplate.SetActive(false);
        }

        if (toastPanel != null)
        {
            toastPanel.SetActive(false);
        }

        BuildBoardRows();
        SendCustomEventDelayedSeconds(nameof(PollTrackingLoop), pollInterval);
    }

    private void LateUpdate()
    {
        if (!_toastShowing || toastHudAnchor == null || !Utilities.IsValid(_localPlayer)) return;

        VRCPlayerApi.TrackingData head = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        toastHudAnchor.position = head.position + (head.rotation * headToastOffset);
        toastHudAnchor.rotation = head.rotation;
    }

    public override void OnPlayerRestored(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal) return;

        _localPlayer = player;
        LoadAllStats();
        ProcessDailyAndSessionMilestones();
        EvaluateAllAchievements(false);
        RefreshBoardUI();
        _playerDataReady = true;
    }

    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (!_playerDataReady || player == null || !player.isLocal) return;

        _statRespawns += 1f;
        PlayerData.SetFloat("ach_stat_respawns", _statRespawns);
        EvaluateAllMatching("respawns", _statRespawns);
        _hasLastPos = false;
        RefreshBoardUI();
    }

    public override void InputJump(bool value, UdonInputEventArgs args)
    {
        if (!value || !_playerDataReady || !Utilities.IsValid(_localPlayer)) return;

        _statJumps += 1f;
        PlayerData.SetFloat("ach_stat_jumps", _statJumps);
        EvaluateAllMatching("jumps", _statJumps);
        RefreshBoardUI();
    }

    public override void InputGrab(bool value, UdonInputEventArgs args)
    {
        if (!value || !_playerDataReady || !Utilities.IsValid(_localPlayer)) return;

        _statInteractions += 1f;
        PlayerData.SetFloat("ach_stat_interact", _statInteractions);
        EvaluateAllMatching("interactions", _statInteractions);
        RefreshBoardUI();
    }

    public void PollTrackingLoop()
    {
        SendCustomEventDelayedSeconds(nameof(PollTrackingLoop), pollInterval);

        if (_toastShowing)
        {
            _toastTimer -= pollInterval;
            if (_toastTimer <= 0f)
            {
                _toastShowing = false;
                if (toastPanel != null) toastPanel.SetActive(false);
                TryShowNextToast();
            }
        }
        else if (_toastCount > 0)
        {
            TryShowNextToast();
        }

        if (!_playerDataReady || !Utilities.IsValid(_localPlayer)) return;

        float dt = pollInterval;
        Vector3 pos = _localPlayer.GetPosition();
        bool grounded = _localPlayer.IsPlayerGrounded();

        // Time stats
        _statPlaytime += dt;
        _statSessionTime = Time.time - _sessionStartTime;
        PlayerData.SetFloat("ach_stat_playtime", _statPlaytime);
        EvaluateAllMatching("playtime", _statPlaytime);
        EvaluateAllMatching("session_time", _statSessionTime);

        // Keep Switcheroo last-seen timestamp fresh while active
        int nowUnix = (int)(System.DateTime.UtcNow.Ticks / System.TimeSpan.TicksPerSecond);
        PlayerData.SetInt("ach_prev_seen_sec", nowUnix);

        // Movement & vertical tracking
        if (_hasLastPos)
        {
            Vector3 delta = pos - _lastPos;
            float horizDist = new Vector2(delta.x, delta.z).magnitude;
            float speed = horizDist / Mathf.Max(0.01f, dt);

            if (horizDist > 0.01f && horizDist < 50f)
            {
                _statDistance += horizDist;
                PlayerData.SetFloat("ach_stat_distance", _statDistance);
                EvaluateAllMatching("distance", _statDistance);

                if (speed >= sprintSpeedThreshold)
                {
                    _statSprintTime += dt;
                    PlayerData.SetFloat("ach_stat_sprint", _statSprintTime);
                    EvaluateAllMatching("sprint_time", _statSprintTime);
                }

                _statStillTime = 0f;
            }
            else
            {
                _statStillTime += dt;
                EvaluateAllMatching("still_time", _statStillTime);
            }

            if (delta.y > 0.01f && delta.y < 50f)
            {
                _statClimb += delta.y;
                PlayerData.SetFloat("ach_stat_climb", _statClimb);
                EvaluateAllMatching("climb", _statClimb);
            }
            else if (delta.y < -0.01f && delta.y > -80f)
            {
                _statFallDistance += -delta.y;
                PlayerData.SetFloat("ach_stat_fall", _statFallDistance);
                EvaluateAllMatching("fall_distance", _statFallDistance);
            }
        }
        _lastPos = pos;
        _hasLastPos = true;

        // Airborne & Zero-G Aficionado (15s continuous low-grav airtime)
        if (!grounded)
        {
            _statAirborneTime += dt;
            PlayerData.SetFloat("ach_stat_airborne", _statAirborneTime);
            EvaluateAllMatching("airborne", _statAirborneTime);

            if (_localPlayer.GetGravityStrength() < 0.95f)
            {
                _currentLowGravAirStreak += dt;
                if (_currentLowGravAirStreak >= 15f && _statLowGravAirtime < 1f)
                {
                    _statLowGravAirtime = 1f;
                    PlayerData.SetFloat("ach_stat_zerog", _statLowGravAirtime);
                    EvaluateAllMatching("low_grav_airtime", _statLowGravAirtime);
                }
            }
            else
            {
                _currentLowGravAirStreak = 0f;
            }
        }
        else
        {
            _currentLowGravAirStreak = 0f;
        }
        _wasGrounded = grounded;

        // Altitude & world coordinate triggers
        if (pos.y > _statHighAltitude)
        {
            _statHighAltitude = pos.y;
            PlayerData.SetFloat("ach_stat_high_alt", _statHighAltitude);
            EvaluateAllMatching("y_high_altitude", _statHighAltitude);
        }

        if (pos.y >= ceilingY && _statCeilingHit < 1f)
        {
            _statCeilingHit = 1f;
            PlayerData.SetFloat("ach_stat_ceiling", _statCeilingHit);
            EvaluateAllMatching("y_ceiling", _statCeilingHit);
        }

        if (pos.y <= deathPlaneY && _statDeathPlaneHit < 1f)
        {
            _statDeathPlaneHit = 1f;
            PlayerData.SetFloat("ach_stat_death_plane", _statDeathPlaneHit);
            EvaluateAllMatching("y_death_plane", _statDeathPlaneHit);
        }

        // Full House (instance player count peak)
        int playerCount = VRCPlayerApi.GetPlayerCount();
        if (playerCount > _statInstancePeakPlayers)
        {
            _statInstancePeakPlayers = playerCount;
            PlayerData.SetFloat("ach_stat_peak_players", _statInstancePeakPlayers);
            EvaluateAllMatching("instance_peak_players", _statInstancePeakPlayers);
        }

        // Head nod detection
        VRCPlayerApi.TrackingData headData = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        float pitch = headData.rotation.eulerAngles.x;
        if (pitch > 180f) pitch -= 360f;
        if (_nodCooldown > 0f) _nodCooldown -= dt;
        if (_hasHeadPitch && _nodCooldown <= 0f && Mathf.Abs(pitch - _lastHeadPitch) >= 22f)
        {
            _nodCooldown = 0.75f;
            _statHeadNods += 1f;
            PlayerData.SetFloat("ach_stat_nods", _statHeadNods);
            EvaluateAllMatching("head_nods", _statHeadNods);
        }
        _lastHeadPitch = pitch;
        _hasHeadPitch = true;

        RefreshBoardUI();
    }

    public void ReportStatEvent()
    {
        if (!_playerDataReady || string.IsNullOrEmpty(reportStatId)) return;

        float current = GetStatValue(reportStatId);
        float next = reportIsDelta ? (current + reportValue) : reportValue;
        SetStatValue(reportStatId, next);
        EvaluateAllMatching(reportStatId, next);
        RefreshBoardUI();
    }

    private void LoadAllStats()
    {
        if (!Utilities.IsValid(_localPlayer)) return;

        _availablePoints = PlayerData.TryGetInt(_localPlayer, "ach_points", out int pts) ? pts : 0;

        _statJumps = GetSavedFloat("ach_stat_jumps");
        _statDistance = GetSavedFloat("ach_stat_distance");
        _statClimb = GetSavedFloat("ach_stat_climb");
        _statFallDistance = GetSavedFloat("ach_stat_fall");
        _statSprintTime = GetSavedFloat("ach_stat_sprint");
        _statAirborneTime = GetSavedFloat("ach_stat_airborne");
        _statPlaytime = GetSavedFloat("ach_stat_playtime");
        _statRespawns = GetSavedFloat("ach_stat_respawns");
        _statHighAltitude = GetSavedFloat("ach_stat_high_alt");
        _statCeilingHit = GetSavedFloat("ach_stat_ceiling");
        _statDeathPlaneHit = GetSavedFloat("ach_stat_death_plane");
        _statHeadNods = GetSavedFloat("ach_stat_nods");
        _statInteractions = GetSavedFloat("ach_stat_interact");

        bool isVr = _localPlayer.IsUserInVR();
        _statVrJoin = isVr ? 1f : GetSavedFloat("ach_stat_vr");
        _statDesktopJoin = !isVr ? 1f : GetSavedFloat("ach_stat_desktop");
        PlayerData.SetFloat("ach_stat_vr", _statVrJoin);
        PlayerData.SetFloat("ach_stat_desktop", _statDesktopJoin);

        // New 11 achievements
        _statStreakAny = GetSavedFloat("ach_stat_streak_any");
        _statStreakVr = GetSavedFloat("ach_stat_streak_vr");
        _statStreakDesktop = GetSavedFloat("ach_stat_streak_desk");
        _statBothPlatformsDays = GetSavedFloat("ach_stat_hybrid");
        _statWeekendVisits = GetSavedFloat("ach_stat_weekend");
        _statInstancePeakPlayers = GetSavedFloat("ach_stat_peak_players");
        _statPointsSpent = GetSavedFloat("ach_stat_points_spent");
        _statPowerupsOwned = GetSavedFloat("ach_stat_powerups_owned");
        _statPlatformSwitch = GetSavedFloat("ach_stat_switcheroo");
        _statLowGravAirtime = GetSavedFloat("ach_stat_zerog");
        _statComebackKid = GetSavedFloat("ach_stat_comeback");
    }

    private float GetSavedFloat(string key)
    {
        return PlayerData.TryGetFloat(_localPlayer, key, out float val) ? val : 0f;
    }

    private int GetSavedInt(string key)
    {
        return PlayerData.TryGetInt(_localPlayer, key, out int val) ? val : 0;
    }

    private void ProcessDailyAndSessionMilestones()
    {
        if (!Utilities.IsValid(_localPlayer)) return;

        System.DateTime nowUtc = System.DateTime.UtcNow;
        int todayDay = (int)(nowUtc.Ticks / System.TimeSpan.TicksPerDay);
        int nowUnix = (int)(nowUtc.Ticks / System.TimeSpan.TicksPerSecond);
        bool isVr = _localPlayer.IsUserInVR();
        int currentPlatform = isVr ? 1 : 2;

        int lastVisitDay = GetSavedInt("ach_last_visit_day");
        int lastVrDay = GetSavedInt("ach_last_vr_day");
        int lastDeskDay = GetSavedInt("ach_last_desk_day");
        int lastHybridDay = GetSavedInt("ach_last_hybrid_day");
        int lastWeekendDay = GetSavedInt("ach_last_wknd_day");

        // Comeback Kid (7+ UTC days away)
        if (lastVisitDay > 0 && (todayDay - lastVisitDay) >= 7 && _statComebackKid < 1f)
        {
            _statComebackKid = 1f;
            PlayerData.SetFloat("ach_stat_comeback", _statComebackKid);
        }

        // Daily Regular (consecutive UTC days on any platform)
        if (todayDay != lastVisitDay)
        {
            _statStreakAny = (lastVisitDay > 0 && todayDay == lastVisitDay + 1) ? (_statStreakAny + 1f) : 1f;
            lastVisitDay = todayDay;
            PlayerData.SetInt("ach_last_visit_day", lastVisitDay);
            PlayerData.SetFloat("ach_stat_streak_any", _statStreakAny);
        }

        // Headset Habit & Desktop Devotee
        if (isVr)
        {
            if (todayDay != lastVrDay)
            {
                _statStreakVr = (lastVrDay > 0 && todayDay == lastVrDay + 1) ? (_statStreakVr + 1f) : 1f;
                lastVrDay = todayDay;
                PlayerData.SetInt("ach_last_vr_day", lastVrDay);
                PlayerData.SetFloat("ach_stat_streak_vr", _statStreakVr);
            }
        }
        else
        {
            if (todayDay != lastDeskDay)
            {
                _statStreakDesktop = (lastDeskDay > 0 && todayDay == lastDeskDay + 1) ? (_statStreakDesktop + 1f) : 1f;
                lastDeskDay = todayDay;
                PlayerData.SetInt("ach_last_desk_day", lastDeskDay);
                PlayerData.SetFloat("ach_stat_streak_desk", _statStreakDesktop);
            }
        }

        // Hybrid Traveler (both VR & Desktop on same UTC day)
        if (lastVrDay == todayDay && lastDeskDay == todayDay && lastHybridDay != todayDay)
        {
            _statBothPlatformsDays += 1f;
            PlayerData.SetInt("ach_last_hybrid_day", todayDay);
            PlayerData.SetFloat("ach_stat_hybrid", _statBothPlatformsDays);
        }

        // Weekend Regular (Saturday or Sunday UTC)
        if ((nowUtc.DayOfWeek == System.DayOfWeek.Saturday || nowUtc.DayOfWeek == System.DayOfWeek.Sunday) && lastWeekendDay != todayDay)
        {
            _statWeekendVisits += 1f;
            PlayerData.SetInt("ach_last_wknd_day", todayDay);
            PlayerData.SetFloat("ach_stat_weekend", _statWeekendVisits);
        }

        // Switcheroo (VR <-> Desktop within 15 minutes)
        int prevPlatform = GetSavedInt("ach_prev_plat");
        int prevSeenSec = GetSavedInt("ach_prev_seen_sec");
        if (prevPlatform != 0 && prevPlatform != currentPlatform && (nowUnix - prevSeenSec) <= 900 && _statPlatformSwitch < 1f)
        {
            _statPlatformSwitch = 1f;
            PlayerData.SetFloat("ach_stat_switcheroo", _statPlatformSwitch);
        }

        PlayerData.SetInt("ach_prev_plat", currentPlatform);
        PlayerData.SetInt("ach_prev_seen_sec", nowUnix);
    }

    public float GetStatValue(string statId)
    {
        switch (statId)
        {
            case "jumps": return _statJumps;
            case "distance": return _statDistance;
            case "climb": return _statClimb;
            case "fall_distance": return _statFallDistance;
            case "sprint_time": return _statSprintTime;
            case "airborne": return _statAirborneTime;
            case "playtime": return _statPlaytime;
            case "session_time": return _statSessionTime;
            case "respawns": return _statRespawns;
            case "y_high_altitude": return _statHighAltitude;
            case "y_ceiling": return _statCeilingHit;
            case "y_death_plane": return _statDeathPlaneHit;
            case "still_time": return _statStillTime;
            case "head_nods": return _statHeadNods;
            case "interactions": return _statInteractions;
            case "vr_join": return _statVrJoin;
            case "desktop_join": return _statDesktopJoin;
            case "streak_any": return _statStreakAny;
            case "streak_vr": return _statStreakVr;
            case "streak_desktop": return _statStreakDesktop;
            case "both_platforms_days": return _statBothPlatformsDays;
            case "weekend_visits": return _statWeekendVisits;
            case "instance_peak_players": return _statInstancePeakPlayers;
            case "points_spent": return _statPointsSpent;
            case "powerups_owned": return _statPowerupsOwned;
            case "platform_switch_session": return _statPlatformSwitch;
            case "low_grav_airtime": return _statLowGravAirtime;
            case "return_after_absence": return _statComebackKid;
            default:
                return Utilities.IsValid(_localPlayer) ? GetSavedFloat("ach_custom_" + statId) : 0f;
        }
    }

    private void SetStatValue(string statId, float value)
    {
        switch (statId)
        {
            case "interactions":
                _statInteractions = value;
                PlayerData.SetFloat("ach_stat_interact", value);
                break;
            case "points_spent":
                _statPointsSpent = value;
                PlayerData.SetFloat("ach_stat_points_spent", value);
                break;
            case "powerups_owned":
                _statPowerupsOwned = value;
                PlayerData.SetFloat("ach_stat_powerups_owned", value);
                break;
            default:
                PlayerData.SetFloat("ach_custom_" + statId, value);
                break;
        }
    }

    private void EvaluateAllAchievements(bool showToasts)
    {
        if (achievements == null) return;
        for (int i = 0; i < achievements.Length; i++)
        {
            AchievementDefinition def = achievements[i];
            if (def == null) continue;
            EvaluateSingleAchievement(i, GetStatValue(def.statId), showToasts);
        }
    }

    private void EvaluateAllMatching(string statId, float currentVal)
    {
        if (achievements == null) return;
        for (int i = 0; i < achievements.Length; i++)
        {
            AchievementDefinition def = achievements[i];
            if (def != null && def.statId == statId)
            {
                EvaluateSingleAchievement(i, currentVal, true);
            }
        }
    }

    private void EvaluateSingleAchievement(int achIndex, float currentVal, bool showToasts)
    {
        AchievementDefinition def = achievements[achIndex];
        if (def == null || def.tierTargets == null || def.tierTargets.Length == 0) return;

        string tierKey = "ach_tier_" + def.id;
        int unlockedTier = Utilities.IsValid(_localPlayer) ? GetSavedInt(tierKey) : 0;
        int maxTiers = def.tierTargets.Length;

        bool changed = false;
        while (unlockedTier < maxTiers && currentVal >= def.tierTargets[unlockedTier])
        {
            int reward = (def.tierPoints != null && unlockedTier < def.tierPoints.Length)
                ? def.tierPoints[unlockedTier]
                : 10;

            unlockedTier++;
            _availablePoints += reward;
            changed = true;

            if (showToasts)
            {
                EnqueueToast(achIndex, unlockedTier, reward);
            }
        }

        if (changed)
        {
            PlayerData.SetInt(tierKey, unlockedTier);
            PlayerData.SetInt("ach_points", _availablePoints);
            ApplyAchievementWorldToggles(def, unlockedTier > 0);
        }
    }

    private void ApplyAchievementWorldToggles(AchievementDefinition def, bool unlocked)
    {
        if (!unlocked) return;
        if (def.activeObjects != null)
        {
            for (int i = 0; i < def.activeObjects.Length; i++)
            {
                if (def.activeObjects[i] != null) def.activeObjects[i].SetActive(true);
            }
        }
        if (def.inactiveObjects != null)
        {
            for (int i = 0; i < def.inactiveObjects.Length; i++)
            {
                if (def.inactiveObjects[i] != null) def.inactiveObjects[i].SetActive(false);
            }
        }
    }

    public int GetAvailablePoints()
    {
        return _availablePoints;
    }

    public bool TrySpendPoints(int cost)
    {
        if (cost < 0 || _availablePoints < cost) return false;
        _availablePoints -= cost;
        PlayerData.SetInt("ach_points", _availablePoints);
        RefreshBoardUI();
        return true;
    }

    private void BuildBoardRows()
    {
        if (achievements == null || boardContentRoot == null || achievementRowTemplate == null) return;

        int count = achievements.Length;
        _spawnedRows = new GameObject[count];
        _rowTitleTexts = new TextMeshProUGUI[count];
        _rowDescTexts = new TextMeshProUGUI[count];
        _rowTierTexts = new TextMeshProUGUI[count];
        _rowProgressTexts = new TextMeshProUGUI[count];
        _rowFillImages = new Image[count];
        _rowIconImages = new Image[count];

        for (int i = 0; i < count; i++)
        {
            GameObject row = Object.Instantiate(achievementRowTemplate, boardContentRoot);
            row.name = "AchRow_" + i;
            row.SetActive(true);
            _spawnedRows[i] = row;

            Transform tTitle = row.transform.Find("TitleText");
            Transform tDesc = row.transform.Find("DescText");
            Transform tTier = row.transform.Find("TierText");
            Transform tProg = row.transform.Find("ProgressText");
            Transform tFill = row.transform.Find("ProgressBarBg/Fill");
            Transform tIcon = row.transform.Find("Icon");

            if (tTitle != null) _rowTitleTexts[i] = tTitle.GetComponent<TextMeshProUGUI>();
            if (tDesc != null) _rowDescTexts[i] = tDesc.GetComponent<TextMeshProUGUI>();
            if (tTier != null) _rowTierTexts[i] = tTier.GetComponent<TextMeshProUGUI>();
            if (tProg != null) _rowProgressTexts[i] = tProg.GetComponent<TextMeshProUGUI>();
            if (tFill != null) _rowFillImages[i] = tFill.GetComponent<Image>();
            if (tIcon != null) _rowIconImages[i] = tIcon.GetComponent<Image>();
        }
    }

    public void RefreshBoardUI()
    {
        if (pointsText != null)
        {
            pointsText.text = "Points: " + _availablePoints;
        }

        if (achievements == null || _spawnedRows == null) return;

        int totalTiersUnlocked = 0;
        int totalTiersPossible = 0;

        for (int i = 0; i < achievements.Length; i++)
        {
            AchievementDefinition def = achievements[i];
            if (def == null) continue;

            int maxTiers = (def.tierTargets != null) ? def.tierTargets.Length : 1;
            int unlockedTier = Utilities.IsValid(_localPlayer) ? GetSavedInt("ach_tier_" + def.id) : 0;
            if (unlockedTier > maxTiers) unlockedTier = maxTiers;

            totalTiersUnlocked += unlockedTier;
            totalTiersPossible += maxTiers;

            bool isHiddenLocked = def.isHidden && unlockedTier == 0;
            if (_spawnedRows[i] != null)
            {
                _spawnedRows[i].SetActive(!isHiddenLocked);
            }
            if (isHiddenLocked) continue;

            float currentVal = GetStatValue(def.statId);
            int targetIdx = Mathf.Min(unlockedTier, maxTiers - 1);
            float targetVal = (def.tierTargets != null && def.tierTargets.Length > 0) ? def.tierTargets[targetIdx] : 1f;
            float prevTarget = (unlockedTier > 0 && def.tierTargets != null) ? def.tierTargets[unlockedTier - 1] : 0f;

            float fillRatio = (unlockedTier >= maxTiers)
                ? 1f
                : Mathf.Clamp01((currentVal - prevTarget) / Mathf.Max(0.0001f, targetVal - prevTarget));

            if (_rowTitleTexts[i] != null) _rowTitleTexts[i].text = def.title;
            if (_rowDescTexts[i] != null) _rowDescTexts[i].text = def.description;
            if (_rowTierTexts[i] != null) _rowTierTexts[i].text = "Tier : " + unlockedTier + " / " + maxTiers;
            if (_rowProgressTexts[i] != null)
            {
                string unitStr = string.IsNullOrEmpty(def.unitLabel) ? "" : (" " + def.unitLabel);
                _rowProgressTexts[i].text = Mathf.FloorToInt(currentVal) + " / " + Mathf.FloorToInt(targetVal) + unitStr;
            }
            if (_rowFillImages[i] != null) _rowFillImages[i].fillAmount = fillRatio;
            if (_rowIconImages[i] != null && def.icon != null) _rowIconImages[i].sprite = def.icon;
        }

        if (summaryText != null)
        {
            summaryText.text = "Tiers Unlocked: " + totalTiersUnlocked + " / " + totalTiersPossible;
        }
    }

    private void EnqueueToast(int achIndex, int tier, int points)
    {
        if (_toastCount >= MAX_TOAST_QUEUE) return;
        _toastAchIndices[_toastTail] = achIndex;
        _toastTiers[_toastTail] = tier;
        _toastPoints[_toastTail] = points;
        _toastTail = (_toastTail + 1) % MAX_TOAST_QUEUE;
        _toastCount++;

        if (!_toastShowing)
        {
            TryShowNextToast();
        }
    }

    private void TryShowNextToast()
    {
        if (_toastCount <= 0 || toastPanel == null) return;

        int achIndex = _toastAchIndices[_toastHead];
        int tier = _toastTiers[_toastHead];
        int points = _toastPoints[_toastHead];
        _toastHead = (_toastHead + 1) % MAX_TOAST_QUEUE;
        _toastCount--;

        AchievementDefinition def = achievements[achIndex];
        if (def == null) return;

        if (toastTitleText != null) toastTitleText.text = def.title + " (Tier " + tier + ")";
        if (toastDescText != null) toastDescText.text = def.description;
        if (toastPointsText != null) toastPointsText.text = "+" + points + " pts";
        if (toastIcon != null && def.icon != null) toastIcon.sprite = def.icon;

        toastPanel.SetActive(true);
        _toastShowing = true;
        _toastTimer = toastDuration;

        if (toastAudioSource != null && unlockSound != null)
        {
            toastAudioSource.PlayOneShot(unlockSound);
        }
    }
}