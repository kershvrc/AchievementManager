using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VRC.SDKBase;
using VRC.SDK3.Persistence;
using VRC.Udon.Common;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AchievementPowerupShop : UdonSharpBehaviour
{
    [Header("References")]
    public AchievementManager achievementManager;
    public Transform powerupsRoot;
    public PowerupDefinition[] powerups;

    [Header("Shop UI")]
    public Transform shopContentRoot;
    public GameObject shopRowTemplate;
    public TextMeshProUGUI pointsBalanceText;
    public AudioSource shopAudioSource;

    [Header("Base Locomotion Defaults")]
    public float baseWalkSpeed = 2f;
    public float baseRunSpeed = 4f;
    public float baseStrafeSpeed = 2f;
    public float baseJumpImpulse = 3f;
    public float baseGravityStrength = 1f;

    [Header("Aura Follow Settings")]
    public float auraFollowSpeed = 12f;

    [HideInInspector] public int clickedShopIndex = -1;

    private VRCPlayerApi _localPlayer;
    private bool _restored;

    private bool[] _owned;
    private bool[] _equipped;
    private int _airJumpsUsed;
    private int _airDashesUsed;

    private GameObject[] _spawnedRows;
    private TextMeshProUGUI[] _rowTitleTexts;
    private TextMeshProUGUI[] _rowDescTexts;
    private TextMeshProUGUI[] _rowCostTexts;
    private TextMeshProUGUI[] _rowButtonTexts;
    private Image[] _rowIconImages;

    private void Start()
    {
        _localPlayer = Networking.LocalPlayer;
        CollectPowerupsFromRootIfNeeded();

        int count = (powerups != null) ? powerups.Length : 0;
        _owned = new bool[count];
        _equipped = new bool[count];

        if (shopRowTemplate != null)
        {
            shopRowTemplate.SetActive(false);
        }

        BuildShopRows();
        RefreshShopUI();
    }

    private void CollectPowerupsFromRootIfNeeded()
    {
        if (powerupsRoot == null) return;
        int childCount = powerupsRoot.childCount;
        if (childCount <= 0) return;

        if (powerups == null || powerups.Length == 0)
        {
            PowerupDefinition[] found = new PowerupDefinition[childCount];
            int count = 0;
            for (int i = 0; i < childCount; i++)
            {
                PowerupDefinition p = powerupsRoot.GetChild(i).GetComponent<PowerupDefinition>();
                if (p != null)
                {
                    found[count++] = p;
                }
            }

            powerups = new PowerupDefinition[count];
            for (int i = 0; i < count; i++)
            {
                powerups[i] = found[i];
            }
        }
    }

    public override void OnPlayerRestored(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal) return;

        _localPlayer = player;
        _restored = true;

        int ownedCount = 0;
        if (powerups != null)
        {
            for (int i = 0; i < powerups.Length; i++)
            {
                PowerupDefinition p = powerups[i];
                if (p == null) continue;

                bool savedOwned = PlayerData.TryGetBool(_localPlayer, "pwr_own_" + p.powerupId, out bool isOwned) && isOwned;
                bool savedEq = savedOwned && PlayerData.TryGetBool(_localPlayer, "pwr_eq_" + p.powerupId, out bool isEq) && isEq;

                _owned[i] = savedOwned;
                _equipped[i] = savedEq;
                p.isPurchased = savedOwned;
                p.isEnabled = savedEq;

                if (_owned[i]) ownedCount++;
            }
        }

        ReportOwnedCount(ownedCount);
        ApplyAllActivePowerups();
        RefreshShopUI();
    }

    private void Update()
    {
        if (!Utilities.IsValid(_localPlayer) || powerups == null) return;

        if (_localPlayer.IsPlayerGrounded())
        {
            _airJumpsUsed = 0;
            _airDashesUsed = 0;
        }

        bool hasFallCap = false;
        float highestAllowedFallY = -999f;
        Vector3 playerPos = _localPlayer.GetPosition();
        Quaternion playerRot = _localPlayer.GetRotation();

        for (int i = 0; i < powerups.Length; i++)
        {
            PowerupDefinition p = powerups[i];
            if (p == null || !_equipped[i]) continue;

            if (p.capFallSpeed)
            {
                hasFallCap = true;
                float capY = -Mathf.Abs(p.maxFallSpeed);
                if (capY > highestAllowedFallY) highestAllowedFallY = capY;
            }

            if (p.followLocalPlayerPosition && p.activeObjects != null)
            {
                float bob = p.bobAura
                    ? Mathf.Sin(Time.time * p.auraBobSpeed) * p.auraBobHeight
                    : 0f;
                Vector3 targetPos = playerPos + (playerRot * p.auraOffset) + new Vector3(0f, bob, 0f);

                for (int j = 0; j < p.activeObjects.Length; j++)
                {
                    GameObject obj = p.activeObjects[j];
                    if (obj == null) continue;
                    obj.transform.position = Vector3.Lerp(obj.transform.position, targetPos, Time.deltaTime * auraFollowSpeed);
                    if (p.auraScale > 0f && !Mathf.Approximately(p.auraScale, 1f))
                    {
                        obj.transform.localScale = Vector3.one * p.auraScale;
                    }
                }
            }
        }

        if (hasFallCap && !_localPlayer.IsPlayerGrounded())
        {
            Vector3 vel = _localPlayer.GetVelocity();
            if (vel.y < highestAllowedFallY)
            {
                vel.y = highestAllowedFallY;
                _localPlayer.SetVelocity(vel);
            }
        }
    }

    public override void InputJump(bool value, UdonInputEventArgs args)
    {
        if (!value || !Utilities.IsValid(_localPlayer) || powerups == null) return;
        if (_localPlayer.IsPlayerGrounded()) return;

        int maxExtraJumps = 0;
        float jumpVelOverride = 0f;
        bool canAirDash = false;
        int maxDashes = 0;
        float dashSpeed = 0f;
        float dashLift = 0f;

        for (int i = 0; i < powerups.Length; i++)
        {
            PowerupDefinition p = powerups[i];
            if (p == null || !_equipped[i]) continue;

            if (p.grantsDoubleJump || p.extraAirJumps > 0)
            {
                int jumps = Mathf.Max(1, p.extraAirJumps);
                if (jumps > maxExtraJumps) maxExtraJumps = jumps;
                if (p.doubleJumpVelocity > jumpVelOverride) jumpVelOverride = p.doubleJumpVelocity;
            }

            if (p.grantsAirDash)
            {
                canAirDash = true;
                int dashes = Mathf.Max(1, p.maxAirDashes);
                if (dashes > maxDashes) maxDashes = dashes;
                if (p.airDashSpeed > dashSpeed) dashSpeed = p.airDashSpeed;
                if (p.airDashUpwardLift > dashLift) dashLift = p.airDashUpwardLift;
            }
        }

        if (_airJumpsUsed < maxExtraJumps)
        {
            _airJumpsUsed++;
            Vector3 vel = _localPlayer.GetVelocity();
            vel.y = (jumpVelOverride > 0f) ? jumpVelOverride : _localPlayer.GetJumpImpulse();
            _localPlayer.SetVelocity(vel);
        }

        if (canAirDash && _airDashesUsed < maxDashes)
        {
            _airDashesUsed++;
            Vector3 forward = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).rotation * Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.001f)
            {
                Vector3 vel = _localPlayer.GetVelocity();
                Vector3 horizDir = forward.normalized * dashSpeed;
                vel.x = horizDir.x;
                vel.z = horizDir.z;
                if (dashLift > 0f && vel.y < dashLift)
                {
                    vel.y = dashLift;
                }
                _localPlayer.SetVelocity(vel);
            }
        }
    }

    public void GrantFreePowerup(string powerupId)
    {
        if (string.IsNullOrEmpty(powerupId) || powerups == null) return;

        for (int i = 0; i < powerups.Length; i++)
        {
            PowerupDefinition p = powerups[i];
            if (p != null && p.powerupId == powerupId)
            {
                if (!_owned[i])
                {
                    _owned[i] = true;
                    _equipped[i] = true;
                    p.isPurchased = true;
                    p.isEnabled = true;

                    if (Utilities.IsValid(_localPlayer))
                    {
                        PlayerData.SetBool("pwr_own_" + p.powerupId, true);
                        PlayerData.SetBool("pwr_eq_" + p.powerupId, true);
                    }

                    ReportOwnedCount(CountOwnedPowerups());
                    ApplyAllActivePowerups();
                    RefreshShopUI();
                }
                return;
            }
        }
    }

    public void OnShopRowClicked()
    {
        int index = clickedShopIndex;
        clickedShopIndex = -1;
        if (!_restored || powerups == null || index < 0 || index >= powerups.Length) return;

        PowerupDefinition p = powerups[index];
        if (p == null) return;

        if (!_owned[index])
        {
            if (achievementManager == null || !achievementManager.TrySpendPoints(p.pointCost))
            {
                RefreshShopUI();
                return;
            }

            _owned[index] = true;
            _equipped[index] = true;
            p.isPurchased = true;
            p.isEnabled = true;
            PlayerData.SetBool("pwr_own_" + p.powerupId, true);
            PlayerData.SetBool("pwr_eq_" + p.powerupId, true);

            achievementManager.reportStatId = "points_spent";
            achievementManager.reportValue = p.pointCost;
            achievementManager.reportIsDelta = true;
            achievementManager.ReportStatEvent();

            ReportOwnedCount(CountOwnedPowerups());
        }
        else
        {
            _equipped[index] = !_equipped[index];
            p.isEnabled = _equipped[index];
            PlayerData.SetBool("pwr_eq_" + p.powerupId, _equipped[index]);
        }

        ApplyAllActivePowerups();
        RefreshShopUI();
    }

    private int CountOwnedPowerups()
    {
        int ownedCount = 0;
        if (_owned == null) return 0;
        for (int i = 0; i < _owned.Length; i++)
        {
            if (_owned[i]) ownedCount++;
        }
        return ownedCount;
    }

    private void ReportOwnedCount(int ownedCount)
    {
        if (achievementManager == null) return;
        achievementManager.reportStatId = "powerups_owned";
        achievementManager.reportValue = ownedCount;
        achievementManager.reportIsDelta = false;
        achievementManager.ReportStatEvent();
    }

    public void ApplyAllActivePowerups()
    {
        if (!Utilities.IsValid(_localPlayer) || powerups == null) return;

        float walkMult = 1f;
        float runMult = 1f;
        float jumpMult = 1f;
        float gravMult = 1f;

        for (int i = 0; i < powerups.Length; i++)
        {
            PowerupDefinition p = powerups[i];
            if (p == null) continue;

            bool active = _equipped[i];

            if (active)
            {
                if (p.walkSpeedMultiplier > 0f) walkMult *= p.walkSpeedMultiplier;
                if (p.runSpeedMultiplier > 0f) runMult *= p.runSpeedMultiplier;
                if (p.jumpImpulseMultiplier > 0f) jumpMult *= p.jumpImpulseMultiplier;
                if (p.gravityMultiplier > 0f) gravMult *= p.gravityMultiplier;
            }

            if (p.activeObjects != null)
            {
                for (int j = 0; j < p.activeObjects.Length; j++)
                {
                    if (p.activeObjects[j] != null) p.activeObjects[j].SetActive(active);
                }
            }

            if (p.inactiveObjects != null)
            {
                for (int j = 0; j < p.inactiveObjects.Length; j++)
                {
                    if (p.inactiveObjects[j] != null) p.inactiveObjects[j].SetActive(!active);
                }
            }
        }

        _localPlayer.SetWalkSpeed(baseWalkSpeed * walkMult);
        _localPlayer.SetRunSpeed(baseRunSpeed * runMult);
        _localPlayer.SetStrafeSpeed(baseStrafeSpeed * walkMult);
        _localPlayer.SetJumpImpulse(baseJumpImpulse * jumpMult);
        _localPlayer.SetGravityStrength(baseGravityStrength * gravMult);
    }

    private void BuildShopRows()
    {
        if (powerups == null || shopContentRoot == null || shopRowTemplate == null) return;

        int count = powerups.Length;
        _spawnedRows = new GameObject[count];
        _rowTitleTexts = new TextMeshProUGUI[count];
        _rowDescTexts = new TextMeshProUGUI[count];
        _rowCostTexts = new TextMeshProUGUI[count];
        _rowButtonTexts = new TextMeshProUGUI[count];
        _rowIconImages = new Image[count];

        for (int i = 0; i < count; i++)
        {
            GameObject row = Object.Instantiate(shopRowTemplate, shopContentRoot);
            row.name = "ShopRow_" + i;
            row.SetActive(true);
            _spawnedRows[i] = row;

            Transform tTitle = row.transform.Find("TitleText");
            Transform tDesc = row.transform.Find("DescText");
            Transform tCost = row.transform.Find("CostText");
            Transform tBtnText = row.transform.Find("ActionButton/ButtonText");
            if (tBtnText == null) tBtnText = row.transform.Find("ActionButton/Label");
            Transform tIcon = row.transform.Find("Icon");

            if (tTitle != null) _rowTitleTexts[i] = tTitle.GetComponent<TextMeshProUGUI>();
            if (tDesc != null) _rowDescTexts[i] = tDesc.GetComponent<TextMeshProUGUI>();
            if (tCost != null) _rowCostTexts[i] = tCost.GetComponent<TextMeshProUGUI>();
            if (tBtnText != null) _rowButtonTexts[i] = tBtnText.GetComponent<TextMeshProUGUI>();
            if (tIcon != null) _rowIconImages[i] = tIcon.GetComponent<Image>();

            ShopRowProxy proxy = row.GetComponentInChildren<ShopRowProxy>();
            if (proxy != null)
            {
                proxy.shop = this;
                proxy.rowIndex = i;
            }
        }
    }

    public void RefreshShopUI()
    {
        int pts = (achievementManager != null) ? achievementManager.GetAvailablePoints() : 0;
        if (pointsBalanceText != null)
        {
            pointsBalanceText.text = "POINTS: " + pts;
        }

        if (powerups == null || _spawnedRows == null) return;

        for (int i = 0; i < powerups.Length; i++)
        {
            PowerupDefinition p = powerups[i];
            if (p == null) continue;

            if (_rowTitleTexts[i] != null) _rowTitleTexts[i].text = p.displayName;
            if (_rowDescTexts[i] != null) _rowDescTexts[i].text = p.description;
            if (_rowCostTexts[i] != null) _rowCostTexts[i].text = _owned[i] ? "OWNED" : (p.pointCost + " pts");
            if (_rowButtonTexts[i] != null)
            {
                _rowButtonTexts[i].text = !_owned[i] ? "Buy" : (_equipped[i] ? "Equipped" : "Equip");
            }
            if (_rowIconImages[i] != null && p.icon != null) _rowIconImages[i].sprite = p.icon;
        }
    }
}