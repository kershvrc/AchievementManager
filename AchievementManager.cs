using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.Persistence;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AchievementManager : UdonSharpBehaviour
{
    [Header("Modular Achievement Sources & Shop")]
    public Transform definitionsRoot;
    public AchievementDefinition[] extraDefinitions;
    public AchievementPowerupShop powerupShop;

    [Header("VR & Desktop Toast HUD (World Space Head-Locked)")]
    public Transform toastHudAnchor;
    public float hudDistance = 1.15f;
    public Vector3 hudLocalOffset = new Vector3(0f, -0.26f, 0f);
    public float hudFollowSharpness = 12f;

    [Header("Toast Animation Settings")]
    [Tooltip("0 = Pop In (Scale), 1 = Slide Up, 2 = Slide Down, 3 = Slide Left, 4 = Slide Right")]
    [Range(0, 4)]
    public int toastAnimationMode = 1;
    public float toastAnimDuration = 0.35f;
    public float toastDisplayDuration = 3.5f;
    public float slideOffsetPixels = 220f;

    [Header("Audio Settings")]
    public AudioSource toastAudioSource;
    public AudioClip defaultUnlockSound;
    [Range(0f, 1f)]
    public float soundVolume = 0.8f;

    [Header("Toast UI References")]
    public RectTransform toastPanel;
    public CanvasGroup toastCanvasGroup;
    public Image toastIconImage;
    public Sprite fallbackIcon;
    public TextMeshProUGUI toastTitleText;
    public TextMeshProUGUI toastDescText;
    public TextMeshProUGUI toastTierText;

    [Header("World Board UI References")]
    public Transform boardContentRoot;
    public GameObject achievementRowTemplate;
    public TextMeshProUGUI boardSummaryText;

    [Header("Built-In Tracking & Coordinate Thresholds")]
    public float pollInterval = 0.5f;
    public float maxStepDistance = 12f;
    public float sprintSpeedThreshold = 4.5f;
    public float ceilingY = 250f;
    public float deathPlaneY = -100f;
    public int loneWolfMaxPlayers = 2;
    public int socialiteMinPlayers = 6;
    public float sideEyeYawThreshold = 20f;
    public float stareAngleThreshold = 12f;
    public float headNodPitchDelta = 14f;

    private const int MAX_DEFS = 128;
    private AchievementDefinition[] _defs = new AchievementDefinition[MAX_DEFS];
    private int[] _unlockedTiers = new int[MAX_DEFS];
    private GameObject[] _spawnedRows = new GameObject[MAX_DEFS];
    private int _defCount;

    private VRCPlayerApi _localPlayer;
    private bool _playerDataReady;
    private Vector3 _lastPos;
    private bool _hasLastPos;
    private bool _wasGrounded = true;
    private float _lastHeadPitch;
    private bool _hasHeadPitch;
    private float _nodCooldown;

    private float _statJumps;
    private float _statDistance;
    private float _statVerticalClimb;
    private float _statFallDistance;
    private float _statSprintTime;
    private float _statPlaytime;
    private float _statSessionTime;
    private float _statRespawns;
    private float _statPeakY;
    private float _statStillTime;
    private float _statHeadNods;
    private float _statLoneWolfTime;
    private float _statSocialiteTime;
    private float _statInteractions;
    private float _statAirborneTime;
    private float _statSideEyeTime;
    private float _statStaringTime;

    [HideInInspector] public string reportStatId;
    [HideInInspector] public float reportValue;
    [HideInInspector] public bool reportIsDelta;

    private const int QUEUE_CAP = 32;
    private int[] _queueDefIndex = new int[QUEUE_CAP];
    private int[] _queueTier = new int[QUEUE_CAP];
    private int[] _queuePoints = new int[QUEUE_CAP];
    private int _qHead;
    private int _qTail;
    private int _qCount;

    private bool _isShowingToast;
    private float _toastTimer;
    private Vector2 _toastHomePos;

    private void Start()
    {
        _localPlayer = Networking.LocalPlayer;

        if (toastPanel != null)
        {
            _toastHomePos = toastPanel.anchoredPosition;
            toastPanel.gameObject.SetActive(false);
        }

        CollectDefinitions();
        BuildBoardRows();
        SendCustomEventDelayedSeconds(nameof(PollTrackingLoop), pollInterval);
    }

    private void CollectDefinitions()
    {
        _defCount = 0;

        if (definitionsRoot != null)
        {
            int childCount = definitionsRoot.childCount;
            for (int i = 0; i < childCount; i++)
            {
                Transform child = definitionsRoot.GetChild(i);
                if (!child.gameObject.activeSelf) continue;
                AchievementDefinition def = child.GetComponent<AchievementDefinition>();
                if (def != null) AddDefinitionInternal(def);
            }
        }

        if (extraDefinitions != null)
        {
            for (int i = 0; i < extraDefinitions.Length; i++)
            {
                if (extraDefinitions[i] != null) AddDefinitionInternal(extraDefinitions[i]);
            }
        }
    }

    private int AddDefinitionInternal(AchievementDefinition def)
    {
        if (_defCount >= MAX_DEFS || string.IsNullOrEmpty(def.achievementId)) return -1;

        for (int i = 0; i < _defCount; i++)
        {
            if (_defs[i].achievementId == def.achievementId) return i;
        }

        int index = _defCount;
        _defs[index] = def;
        _unlockedTiers[index] = 0;
        _defCount++;
        return index;
    }

    public override void OnPlayerRestored(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal) return;

        _statJumps = LoadFloat("ach_stat_jumps", 0f);
        _statDistance = LoadFloat("ach_stat_dist", 0f);
        _statVerticalClimb = LoadFloat("ach_stat_climb", 0f);
        _statFallDistance = LoadFloat("ach_stat_fall", 0f);
        _statSprintTime = LoadFloat("ach_stat_sprint", 0f);
        _statPlaytime = LoadFloat("ach_stat_time", 0f);
        _statRespawns = LoadFloat("ach_stat_respawns", 0f);
        _statPeakY = LoadFloat("ach_stat_peaky", 0f);
        _statStillTime = LoadFloat("ach_stat_still", 0f);
        _statHeadNods = LoadFloat("ach_stat_nods", 0f);
        _statLoneWolfTime = LoadFloat("ach_stat_lonewolf", 0f);
        _statSocialiteTime = LoadFloat("ach_stat_social", 0f);
        _statInteractions = LoadFloat("ach_stat_interact", 0f);
        _statAirborneTime = LoadFloat("ach_stat_air", 0f);
        _statSideEyeTime = LoadFloat("ach_stat_sideeye", 0f);
        _statStaringTime = LoadFloat("ach_stat_staring", 0f);

        for (int i = 0; i < _defCount; i++)
        {
            int savedTier = LoadInt("ach_tier_" + _defs[i].achievementId, 0);
            _unlockedTiers[i] = savedTier;
            _defs[i].ApplyDirectUnlocks(savedTier);
        }

        _playerDataReady = true;

        if (powerupShop != null)
        {
            powerupShop.LoadFromPlayerData(_localPlayer);
        }

        EvaluatePlatformAchievements();
        RefreshBoardUI();
    }

    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal || !_playerDataReady) return;
        _statRespawns += 1f;
        PlayerData.SetFloat("ach_stat_respawns", _statRespawns);
        EvaluateAllMatching("respawns", _statRespawns);
    }

    private void EvaluatePlatformAchievements()
    {
        if (!Utilities.IsValid(_localPlayer)) return;
        if (_localPlayer.IsUserInVR())
            EvaluateAllMatching("vr_user", 1f);
        else
            EvaluateAllMatching("desktop_user", 1f);
    }

    private float LoadFloat(string key, float fallback)
    {
        return PlayerData.HasKey(_localPlayer, key) ? PlayerData.GetFloat(_localPlayer, key) : fallback;
    }

    private int LoadInt(string key, int fallback)
    {
        return PlayerData.HasKey(_localPlayer, key) ? PlayerData.GetInt(_localPlayer, key) : fallback;
    }

    public void ReportStatEvent()
    {
        if (!_playerDataReady || string.IsNullOrEmpty(reportStatId)) return;

        string id = reportStatId;
        float val = reportValue;
        bool isDelta = reportIsDelta;
        reportStatId = "";
        reportValue = 0f;
        reportIsDelta = false;

        if (id == "interactions")
        {
            _statInteractions = isDelta ? (_statInteractions + val) : val;
            PlayerData.SetFloat("ach_stat_interact", _statInteractions);
            EvaluateAllMatching(id, _statInteractions);
            return;
        }

        if (isDelta)
        {
            string key = "ach_custom_" + id;
            float nextVal = LoadFloat(key, 0f) + val;
            PlayerData.SetFloat(key, nextVal);
            EvaluateAllMatching(id, nextVal);
        }
        else
        {
            EvaluateAllMatching(id, val);
        }
		RefreshBoardUI();
    }

    public override void InputJump(bool value, VRC.Udon.Common.UdonInputEventArgs args)
    {
        if (!value || !_playerDataReady || !Utilities.IsValid(_localPlayer)) return;
        if (_localPlayer.IsPlayerGrounded())
        {
            _statJumps += 1f;
            PlayerData.SetFloat("ach_stat_jumps", _statJumps);
            EvaluateAllMatching("jumps", _statJumps);
			RefreshBoardUI();
        }
    }

    public void PollTrackingLoop()
    {
        SendCustomEventDelayedSeconds(nameof(PollTrackingLoop), pollInterval);
        if (!_playerDataReady || !Utilities.IsValid(_localPlayer)) return;

        _statPlaytime += pollInterval;
        _statSessionTime += pollInterval;
        EvaluateAllMatching("playtime", _statPlaytime);
        EvaluateAllMatching("session_time", _statSessionTime);

        int playerCount = VRCPlayerApi.GetPlayerCount();
        if (playerCount <= loneWolfMaxPlayers)
        {
            _statLoneWolfTime += pollInterval;
            EvaluateAllMatching("lonewolf", _statLoneWolfTime);
        }
        if (playerCount >= socialiteMinPlayers)
        {
            _statSocialiteTime += pollInterval;
            EvaluateAllMatching("socialite", _statSocialiteTime);
        }

        Vector3 currentPos = _localPlayer.GetPosition();
        if (currentPos.y > _statPeakY)
        {
            _statPeakY = currentPos.y;
            EvaluateAllMatching("y_high_altitude", _statPeakY);
        }
        if (currentPos.y >= ceilingY)
        {
            EvaluateAllMatching("y_ceiling", 1f);
        }
        if (currentPos.y <= deathPlaneY)
        {
            EvaluateAllMatching("y_death_plane", 1f);
        }

        bool movedMeaningfully = false;
        if (_hasLastPos)
        {
            Vector3 flatA = new Vector3(_lastPos.x, 0f, _lastPos.z);
            Vector3 flatB = new Vector3(currentPos.x, 0f, currentPos.z);
            float step = Vector3.Distance(flatA, flatB);
            if (step > 0.05f && step < maxStepDistance)
            {
                _statDistance += step;
                movedMeaningfully = true;
                EvaluateAllMatching("distance", _statDistance);
            }

            float dy = currentPos.y - _lastPos.y;
            if (dy > 0.05f && dy < maxStepDistance)
            {
                _statVerticalClimb += dy;
                movedMeaningfully = true;
                EvaluateAllMatching("vertical_climb", _statVerticalClimb);
            }
            else if (dy < -0.05f && Mathf.Abs(dy) < maxStepDistance)
            {
                _statFallDistance += Mathf.Abs(dy);
                EvaluateAllMatching("fall_distance", _statFallDistance);
            }
        }
        _lastPos = currentPos;
        _hasLastPos = true;

        float horizSpeed = new Vector3(_localPlayer.GetVelocity().x, 0f, _localPlayer.GetVelocity().z).magnitude;
        if (horizSpeed >= sprintSpeedThreshold)
        {
            _statSprintTime += pollInterval;
            EvaluateAllMatching("sprint_time", _statSprintTime);
        }

        bool grounded = _localPlayer.IsPlayerGrounded();
        if (!grounded && !_wasGrounded)
        {
            _statAirborneTime += pollInterval;
            EvaluateAllMatching("airborne", _statAirborneTime);
        }
        _wasGrounded = grounded;

        VRCPlayerApi.TrackingData headData = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        float pitch = Mathf.DeltaAngle(0f, headData.rotation.eulerAngles.x);
        if (_nodCooldown > 0f) _nodCooldown -= pollInterval;

        if (_hasHeadPitch && _nodCooldown <= 0f)
        {
            if (Mathf.Abs(pitch - _lastHeadPitch) >= headNodPitchDelta)
            {
                _statHeadNods += 1f;
                _nodCooldown = 1.2f;
                EvaluateAllMatching("head_nods", _statHeadNods);
            }
        }
        _lastHeadPitch = pitch;
        _hasHeadPitch = true;

        if (!movedMeaningfully && grounded && horizSpeed < 0.1f)
        {
            _statStillTime += pollInterval;
            EvaluateAllMatching("still_time", _statStillTime);
        }

        Quaternion leftEyeRot = _localPlayer.GetBoneRotation(HumanBodyBones.LeftEye);
        if (headData.rotation != Quaternion.identity && leftEyeRot != Quaternion.identity)
        {
            Quaternion relEye = Quaternion.Inverse(headData.rotation) * leftEyeRot;
            float yaw = Mathf.DeltaAngle(0f, relEye.eulerAngles.y);
            if (Mathf.Abs(yaw) >= sideEyeYawThreshold)
            {
                _statSideEyeTime += pollInterval;
                EvaluateAllMatching("sideeye", _statSideEyeTime);
            }
        }

        if (IsGazingAtAnyPlayer(headData))
        {
            _statStaringTime += pollInterval;
            EvaluateAllMatching("staring", _statStaringTime);
        }

        int hour = System.DateTime.Now.Hour;
        if (hour >= 0 && hour < 4)
        {
            EvaluateAllMatching("nightowl", 1f);
        }
        else if (hour >= 5 && hour < 8)
        {
            EvaluateAllMatching("earlybird", 1f);
        }

        if (Mathf.FloorToInt(_statPlaytime) % 10 == 0)
        {
            SaveTrackedStats();
        }
		if (_playerDataReady)
{
    RefreshBoardUI();
	}
    }

    private bool IsGazingAtAnyPlayer(VRCPlayerApi.TrackingData headData)
    {
        VRCPlayerApi[] players = new VRCPlayerApi[VRCPlayerApi.GetPlayerCount()];
        VRCPlayerApi.GetPlayers(players);
        Vector3 lookDir = headData.rotation * Vector3.forward;

        for (int i = 0; i < players.Length; i++)
        {
            VRCPlayerApi p = players[i];
            if (!Utilities.IsValid(p) || p.isLocal) continue;
            Vector3 otherHead = p.GetBonePosition(HumanBodyBones.Head);
            if (otherHead == Vector3.zero) otherHead = p.GetPosition() + Vector3.up * 1.5f;

            Vector3 toTarget = otherHead - headData.position;
            float dist = toTarget.magnitude;
            if (dist < 0.2f || dist > 10f) continue;

            float angle = Vector3.Angle(lookDir, toTarget / dist);
            if (angle <= stareAngleThreshold) return true;
        }
        return false;
    }


	
	public override void InputGrab(bool value, VRC.Udon.Common.UdonInputEventArgs args)
{
    if (!value || !_playerDataReady || !Utilities.IsValid(_localPlayer)) return;

    _statInteractions += 1f;
    PlayerData.SetFloat("ach_stat_interact", _statInteractions);
    EvaluateAllMatching("interactions", _statInteractions);
}


    private void SaveTrackedStats()
    {
        PlayerData.SetFloat("ach_stat_dist", _statDistance);
        PlayerData.SetFloat("ach_stat_climb", _statVerticalClimb);
        PlayerData.SetFloat("ach_stat_fall", _statFallDistance);
        PlayerData.SetFloat("ach_stat_sprint", _statSprintTime);
        PlayerData.SetFloat("ach_stat_time", _statPlaytime);
        PlayerData.SetFloat("ach_stat_respawns", _statRespawns);
        PlayerData.SetFloat("ach_stat_peaky", _statPeakY);
        PlayerData.SetFloat("ach_stat_still", _statStillTime);
        PlayerData.SetFloat("ach_stat_nods", _statHeadNods);
        PlayerData.SetFloat("ach_stat_lonewolf", _statLoneWolfTime);
        PlayerData.SetFloat("ach_stat_social", _statSocialiteTime);
        PlayerData.SetFloat("ach_stat_air", _statAirborneTime);
        PlayerData.SetFloat("ach_stat_sideeye", _statSideEyeTime);
        PlayerData.SetFloat("ach_stat_staring", _statStaringTime);
    }

    private void EvaluateAllMatching(string id, float value)
    {
        bool anyUnlocked = false;
        int totalEarnedPoints = 0;

        for (int i = 0; i < _defCount; i++)
        {
            AchievementDefinition def = _defs[i];
            if (def == null || def.achievementId != id) continue;

            int currentTier = _unlockedTiers[i];
            int maxTier = def.GetTierCount();
            if (currentTier >= maxTier) continue;

            int newTier = def.EvaluateTier(value);
            if (newTier > currentTier)
            {
                for (int t = currentTier + 1; t <= newTier; t++)
                {
                    int pts = def.GetPointsForTier(t);
                    totalEarnedPoints += pts;
                    EnqueueToast(i, t, pts);
                }

                _unlockedTiers[i] = newTier;
                PlayerData.SetInt("ach_tier_" + id, newTier);
                def.ApplyDirectUnlocks(newTier);

                if (powerupShop != null && !string.IsNullOrEmpty(def.autoGrantPowerupId)
                    && def.directUnlockAtTier > 0 && newTier >= def.directUnlockAtTier)
                {
                    powerupShop.GrantFreePowerup(def.autoGrantPowerupId);
                }

                anyUnlocked = true;
            }
        }

        if (anyUnlocked)
        {
            if (powerupShop != null && totalEarnedPoints > 0)
            {
                powerupShop.AwardPoints(totalEarnedPoints);
            }
            RefreshBoardUI();
            CheckCompletionist();
        }
    }

    private void CheckCompletionist()
    {
        int compIndex = -1;
        bool allDone = true;

        for (int i = 0; i < _defCount; i++)
        {
            AchievementDefinition def = _defs[i];
            if (def == null) continue;
            if (def.achievementId == "completionist")
            {
                compIndex = i;
                continue;
            }
            if (def.isHidden) continue;

            if (_unlockedTiers[i] < def.GetTierCount())
            {
                allDone = false;
            }
        }

        if (compIndex >= 0 && allDone && _unlockedTiers[compIndex] == 0)
        {
            AchievementDefinition compDef = _defs[compIndex];
            int pts = compDef.GetPointsForTier(1);
            _unlockedTiers[compIndex] = 1;
            PlayerData.SetInt("ach_tier_completionist", 1);
            compDef.ApplyDirectUnlocks(1);
            if (powerupShop != null && pts > 0) powerupShop.AwardPoints(pts);
            EnqueueToast(compIndex, 1, pts);
            RefreshBoardUI();
        }
    }

    private void EnqueueToast(int defIndex, int tier, int points)
    {
        if (_qCount >= QUEUE_CAP) return;
        _queueDefIndex[_qTail] = defIndex;
        _queueTier[_qTail] = tier;
        _queuePoints[_qTail] = points;
        _qTail = (_qTail + 1) % QUEUE_CAP;
        _qCount++;
    }

    private void Update()
    {
        if (!_isShowingToast && _qCount > 0)
        {
            StartNextToast();
        }

        if (_isShowingToast)
        {
            UpdateToastHeadAnchor(false);
            AnimateToast();
        }
    }

    private void UpdateToastHeadAnchor(bool snapImmediately)
    {
        if (toastHudAnchor == null || !Utilities.IsValid(_localPlayer)) return;

        VRCPlayerApi.TrackingData head = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
        Vector3 targetPos = head.position + (head.rotation * new Vector3(hudLocalOffset.x, hudLocalOffset.y, hudDistance));
        Quaternion targetRot = head.rotation;

        if (snapImmediately)
        {
            toastHudAnchor.SetPositionAndRotation(targetPos, targetRot);
        }
        else
        {
            float lerpFactor = 1f - Mathf.Exp(-hudFollowSharpness * Time.deltaTime);
            toastHudAnchor.position = Vector3.Lerp(toastHudAnchor.position, targetPos, lerpFactor);
            toastHudAnchor.rotation = Quaternion.Slerp(toastHudAnchor.rotation, targetRot, lerpFactor);
        }
    }

    private void StartNextToast()
    {
        int defIndex = _queueDefIndex[_qHead];
        int tier = _queueTier[_qHead];
        int pts = _queuePoints[_qHead];
        _qHead = (_qHead + 1) % QUEUE_CAP;
        _qCount--;

        AchievementDefinition def = _defs[defIndex];
        if (def == null) return;

        _isShowingToast = true;
        _toastTimer = 0f;

        if (toastTitleText != null) toastTitleText.text = def.title;
        if (toastDescText != null) toastDescText.text = def.description;

        int maxTier = def.GetTierCount();
        string tierLabel = maxTier > 1 ? ("TIER " + tier + " / " + maxTier) : "UNLOCKED";
        if (pts > 0) tierLabel += "  (+" + pts + " PTS)";
        if (toastTierText != null) toastTierText.text = tierLabel;

        if (toastIconImage != null)
        {
            Sprite icon = def.icon != null ? def.icon : fallbackIcon;
            toastIconImage.sprite = icon;
            toastIconImage.enabled = icon != null;
        }

        if (toastAudioSource != null)
        {
            AudioClip clip = def.unlockSound != null ? def.unlockSound : defaultUnlockSound;
            if (clip != null) toastAudioSource.PlayOneShot(clip, soundVolume);
        }

        UpdateToastHeadAnchor(true);

        if (toastPanel != null)
        {
            toastPanel.gameObject.SetActive(true);
        }
    }

    private void AnimateToast()
    {
        if (toastPanel == null)
        {
            _isShowingToast = false;
            return;
        }

        _toastTimer += Time.deltaTime;
        float totalTime = toastAnimDuration * 2f + toastDisplayDuration;

        if (_toastTimer >= totalTime)
        {
            toastPanel.gameObject.SetActive(false);
            toastPanel.anchoredPosition = _toastHomePos;
            toastPanel.localScale = Vector3.one;
            _isShowingToast = false;
            return;
        }

        float t;
        if (_toastTimer < toastAnimDuration)
        {
            float raw = Mathf.Clamp01(_toastTimer / toastAnimDuration);
            t = 1f - Mathf.Pow(1f - raw, 3f);
        }
        else if (_toastTimer > toastAnimDuration + toastDisplayDuration)
        {
            float raw = Mathf.Clamp01((_toastTimer - toastAnimDuration - toastDisplayDuration) / toastAnimDuration);
            t = 1f - Mathf.Pow(raw, 3f);
        }
        else
        {
            t = 1f;
        }

        if (toastCanvasGroup != null) toastCanvasGroup.alpha = t;

        if (toastAnimationMode == 0)
        {
            toastPanel.anchoredPosition = _toastHomePos;
            float scale = Mathf.Lerp(0.4f, 1f, t);
            toastPanel.localScale = new Vector3(scale, scale, 1f);
        }
        else
        {
            toastPanel.localScale = Vector3.one;
            Vector2 startOffset = Vector2.zero;
            if (toastAnimationMode == 1) startOffset = new Vector2(0f, -slideOffsetPixels);
            else if (toastAnimationMode == 2) startOffset = new Vector2(0f, slideOffsetPixels);
            else if (toastAnimationMode == 3) startOffset = new Vector2(slideOffsetPixels, 0f);
            else if (toastAnimationMode == 4) startOffset = new Vector2(-slideOffsetPixels, 0f);

            toastPanel.anchoredPosition = Vector2.Lerp(_toastHomePos + startOffset, _toastHomePos, t);
        }
    }

    private void BuildBoardRows()
    {
        if (boardContentRoot == null || achievementRowTemplate == null) return;
        achievementRowTemplate.SetActive(false);

        for (int i = 0; i < _defCount; i++)
        {
            AchievementDefinition def = _defs[i];
            if (def == null) continue;
            GameObject row = Instantiate(achievementRowTemplate, boardContentRoot);
            row.name = "AchRow_" + def.achievementId;
            row.SetActive(true);
            _spawnedRows[i] = row;
        }
        RefreshBoardUI();
    }

    private float GetCurrentMetricValue(string id)
    {
        if (string.IsNullOrEmpty(id)) return 0f;
        if (id == "jumps") return _statJumps;
        if (id == "distance") return _statDistance;
        if (id == "vertical_climb") return _statVerticalClimb;
        if (id == "fall_distance") return _statFallDistance;
        if (id == "sprint_time") return _statSprintTime;
        if (id == "playtime") return _statPlaytime;
        if (id == "session_time") return _statSessionTime;
        if (id == "respawns") return _statRespawns;
        if (id == "y_high_altitude") return _statPeakY;
        if (id == "still_time") return _statStillTime;
        if (id == "head_nods") return _statHeadNods;
        if (id == "lonewolf") return _statLoneWolfTime;
        if (id == "socialite") return _statSocialiteTime;
        if (id == "interactions") return _statInteractions;
        if (id == "airborne") return _statAirborneTime;
        if (id == "sideeye") return _statSideEyeTime;
        if (id == "staring") return _statStaringTime;

        if (!_playerDataReady || !Utilities.IsValid(_localPlayer)) return 0f;
        string customKey = "ach_custom_" + id;
        if (PlayerData.HasKey(_localPlayer, customKey))
        {
            return PlayerData.GetFloat(_localPlayer, customKey);
        }

        return 0f;
    }

    private string FormatProgressNumber(float value)
    {
        float rounded = Mathf.Round(value);
        if (Mathf.Abs(value - rounded) < 0.05f)
        {
            return ((int)rounded).ToString();
        }
        return value.ToString("0.0");
    }

    public void RefreshBoardUI()
    {
        int totalUnlockedTiers = 0;
        int totalPossibleTiers = 0;

        for (int i = 0; i < _defCount; i++)
        {
            AchievementDefinition def = _defs[i];
            if (def == null) continue;

            int maxTier = def.GetTierCount();
            int curTier = _unlockedTiers[i];
            totalUnlockedTiers += curTier;
            totalPossibleTiers += maxTier;

            GameObject row = _spawnedRows[i];
            if (row == null) continue;

            bool hidden = def.isHidden && curTier == 0;

            Transform iconTr = row.transform.Find("Icon");
            if (iconTr != null)
            {
                Image img = iconTr.GetComponent<Image>();
                if (img != null)
                {
                    Sprite sp = def.icon != null ? def.icon : fallbackIcon;
                    img.sprite = sp;
                    img.color = curTier > 0 ? Color.white : new Color(0.35f, 0.35f, 0.35f, 0.8f);
                }
            }

            Transform titleTr = row.transform.Find("TitleText");
            if (titleTr != null)
            {
                TextMeshProUGUI tmp = titleTr.GetComponent<TextMeshProUGUI>();
                if (tmp != null) tmp.text = hidden ? "???" : def.title;
            }

            Transform descTr = row.transform.Find("DescText");
            if (descTr != null)
            {
                TextMeshProUGUI tmp = descTr.GetComponent<TextMeshProUGUI>();
                if (tmp != null) tmp.text = hidden ? "Hidden Achievement" : def.description;
            }

Transform tierTr = row.transform.Find("TierText");
            Transform progTr = row.transform.Find("ProgressText");
            Transform barBgTr = row.transform.Find("ProgressBarBg");
            Transform barFillTr = barBgTr != null ? barBgTr.Find("Fill") : null;

            float fillRatio = 0f;

            if (tierTr != null)
            {
                TextMeshProUGUI tmp = tierTr.GetComponent<TextMeshProUGUI>();
                if (tmp != null)
                {
                    if (hidden)
                    {
                        tmp.text = "???";
                        tmp.color = new Color(0.55f, 0.55f, 0.6f);
                    }
                    else if (curTier >= maxTier)
                    {
                        tmp.text = "Tier : " + curTier + " / " + maxTier + " (MAX)";
                        tmp.color = new Color(0.3f, 0.95f, 0.55f);
                        fillRatio = 1f;
                    }
                    else
                    {
                        tmp.text = "Tier : " + curTier + " / " + maxTier;
                        tmp.color = curTier > 0 ? new Color(0.45f, 0.88f, 1f) : new Color(0.8f, 0.84f, 0.9f);
                    }
                }
            }

            if (progTr != null)
            {
                TextMeshProUGUI progTmp = progTr.GetComponent<TextMeshProUGUI>();
                if (progTmp != null)
                {
                    if (hidden)
                    {
                        progTmp.text = "";
                    }
                    else if (curTier >= maxTier)
                    {
                        float finalGoal = (def.tierThresholds != null && def.tierThresholds.Length > 0)
                            ? def.tierThresholds[def.tierThresholds.Length - 1]
                            : 1f;
                        float currentVal = Mathf.Max(GetCurrentMetricValue(def.achievementId), finalGoal);
                        string unit = string.IsNullOrEmpty(def.progressUnitLabel) ? "" : (" " + def.progressUnitLabel);
                        progTmp.text = FormatProgressNumber(currentVal) + " / " + FormatProgressNumber(finalGoal) + unit;
                        progTmp.color = new Color(0.3f, 0.95f, 0.55f);
                        fillRatio = 1f;
                    }
                    else
                    {
                        float prevGoal = (def.tierThresholds != null && curTier > 0 && curTier - 1 < def.tierThresholds.Length)
                            ? def.tierThresholds[curTier - 1]
                            : 0f;
                        float nextGoal = (def.tierThresholds != null && curTier < def.tierThresholds.Length)
                            ? def.tierThresholds[curTier]
                            : 1f;
                        float currentVal = GetCurrentMetricValue(def.achievementId);

                        string unit = string.IsNullOrEmpty(def.progressUnitLabel) ? "" : (" " + def.progressUnitLabel);
                        progTmp.text = FormatProgressNumber(currentVal) + " / " + FormatProgressNumber(nextGoal) + unit;
                        progTmp.color = new Color(0.75f, 0.82f, 0.9f);

                        float span = Mathf.Max(0.0001f, nextGoal - prevGoal);
                        fillRatio = Mathf.Clamp01((currentVal - prevGoal) / span);
                    }
                }
            }

            if (barBgTr != null)
            {
                barBgTr.gameObject.SetActive(!hidden);
            }

            if (barFillTr != null)
            {
                Image fillImg = barFillTr.GetComponent<Image>();
                if (fillImg != null)
                {
                    fillImg.type = Image.Type.Filled;
                    fillImg.fillMethod = Image.FillMethod.Horizontal;
                    fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
                    fillImg.fillAmount = fillRatio;
                    fillImg.color = curTier >= maxTier
                        ? new Color(0.3f, 0.95f, 0.55f)
                        : new Color(0.25f, 0.75f, 1f);
                }
            }
        }

        if (boardSummaryText != null)
        {
            boardSummaryText.text = "PROGRESS: " + totalUnlockedTiers + " / " + totalPossibleTiers + " TIERS UNLOCKED";
        }
    }
}