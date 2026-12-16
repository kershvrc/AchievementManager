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
    public PowerupDefinition[] powerups;

    [Header("Shop UI")]
    public Transform shopContentRoot;
    public GameObject shopRowTemplate;
    public TextMeshProUGUI shopPointsText;

    [Header("Base Locomotion Defaults")]
    public float baseWalkSpeed = 2f;
    public float baseRunSpeed = 4f;
    public float baseStrafeSpeed = 2f;
    public float baseJumpImpulse = 3f;
    public float baseGravityStrength = 1f;

    [Header("Aura Follow Settings")]
    public float auraFollowSpeed = 12f;

    private VRCPlayerApi _localPlayer;
    private bool _restored;

    private bool[] _owned;
    private bool[] _equipped;
    private int _airJumpsUsed;
    private float _dashCooldownTimer;

    private GameObject[] _spawnedRows;
    private TextMeshProUGUI[] _rowTitleTexts;
    private TextMeshProUGUI[] _rowDescTexts;
    private TextMeshProUGUI[] _rowCostTexts;
    private TextMeshProUGUI[] _rowButtonTexts;
    private Image[] _rowIconImages;

    private void Start()
    {
        _localPlayer = Networking.LocalPlayer;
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

                _owned[i] = PlayerData.TryGetBool(_localPlayer, "pwr_own_" + p.id, out bool isOwned) && isOwned;
                _equipped[i] = _owned[i] && PlayerData.TryGetBool(_localPlayer, "pwr_eq_" + p.id, out bool isEq) && isEq;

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

        if (_dashCooldownTimer > 0f)
        {
            _dashCooldownTimer -= Time.deltaTime;
        }

        if (_localPlayer.IsPlayerGrounded())
        {
            _airJumpsUsed = 0;
        }

        // Fall speed cap & aura follow updates
        float maxFallCap = -999f;
        Vector3 playerPos = _localPlayer.GetPosition();
        Quaternion playerRot = _localPlayer.GetRotation();

        for (int i = 0; i < powerups.Length; i++)
        {
            PowerupDefinition p = powerups[i];
            if (p == null || !_equipped[i]) continue;

            if (p.maxFallSpeed > 0f)
            {
                float cap = -Mathf.Abs(p.maxFallSpeed);
                if (cap > maxFallCap) maxFallCap = cap;
            }

            if (p.auraObject != null)
            {
                p.auraObject.SetActive(true);
                float bob = (p.auraBobAmplitude > 0f)
                    ? Mathf.Sin(Time.time * p.auraBobFrequency) * p.auraBobAmplitude
                    : 0f;
                Vector3 targetPos = playerPos + (playerRot * p.auraOffset) + new Vector3(0f, bob, 0f);
                p.auraObject.transform.position = Vector3.Lerp(p.auraObject.transform.position, targetPos, Time.deltaTime * auraFollowSpeed);
            }
        }

        if (maxFallCap > -999f && !_localPlayer.IsPlayerGrounded())
        {
            Vector3 vel = _localPlayer.GetVelocity();
            if (vel.y < maxFallCap)
            {
                vel.y = maxFallCap;
                _localPlayer.SetVelocity(vel);
            }
        }
    }

    public override void InputJump(bool value, UdonInputEventArgs args)
    {
        if (!value || !Utilities.IsValid(_localPlayer) || powerups == null) return;
        if (_localPlayer.IsPlayerGrounded()) return;

        int maxExtraJumps = 0;
        float airDashImpulse = 0f;

        for (int i = 0; i < powerups.Length; i++)
        {
            PowerupDefinition p = powerups[i];
            if (p == null || !_equipped[i]) continue;

            if (p.extraAirJumps > maxExtraJumps) maxExtraJumps = p.extraAirJumps;
            if (p.airDashImpulse > airDashImpulse) airDashImpulse = p.airDashImpulse;
        }

        if (_airJumpsUsed < maxExtraJumps)
        {
            _airJumpsUsed++;
            Vector3 vel = _localPlayer.GetVelocity();
            vel.y = _localPlayer.GetJumpImpulse();
            _localPlayer.SetVelocity(vel);

            if (airDashImpulse > 0f && _dashCooldownTimer <= 0f)
            {
                _dashCooldownTimer = 1.0f;
                Vector3 forward = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).rotation * Vector3.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude > 0.001f)
                {
                    _localPlayer.SetVelocity(_localPlayer.GetVelocity() + forward.normalized * airDashImpulse);
                }
            }
        }
    }

    public void OnShopRowClicked(int index)
    {
        if (!_restored || powerups == null || index < 0 || index >= powerups.Length) return;

        PowerupDefinition p = powerups[index];
        if (p == null) return;

        if (!_owned[index])
        {
            if (achievementManager == null || !achievementManager.TrySpendPoints(p.cost))
            {
                RefreshShopUI();
                return;
            }

            _owned[index] = true;
            _equipped[index] = true;
            PlayerData.SetBool("pwr_own_" + p.id, true);
            PlayerData.SetBool("pwr_eq_" + p.id, true);

            // Report Shopaholic (points_spent) and Perk Collector (powerups_owned)
            achievementManager.reportStatId = "points_spent";
            achievementManager.reportValue = p.cost;
            achievementManager.reportIsDelta = true;
            achievementManager.ReportStatEvent();

            int ownedCount = 0;
            for (int i = 0; i < _owned.Length; i++)
            {
                if (_owned[i]) ownedCount++;
            }
            ReportOwnedCount(ownedCount);
        }
        else
        {
            _equipped[index] = !_equipped[index];
            PlayerData.SetBool("pwr_eq_" + p.id, _equipped[index]);
        }

        ApplyAllActivePowerups();
        RefreshShopUI();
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

        float speedMult = 1f;
        float jumpMult = 1f;
        float gravMult = 1f;

        for (int i = 0; i < powerups.Length; i++)
        {
            PowerupDefinition p = powerups[i];
            if (p == null) continue;

            bool active = _equipped[i];

            if (active)
            {
                if (p.speedMultiplier > 0f) speedMult *= p.speedMultiplier;
                if (p.jumpMultiplier > 0f) jumpMult *= p.jumpMultiplier;
                if (p.gravityMultiplier > 0f) gravMult *= p.gravityMultiplier;
            }

            if (p.auraObject != null && !active)
            {
                p.auraObject.SetActive(false);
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

        _localPlayer.SetWalkSpeed(baseWalkSpeed * speedMult);
        _localPlayer.SetRunSpeed(baseRunSpeed * speedMult);
        _localPlayer.SetStrafeSpeed(baseStrafeSpeed * speedMult);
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
            Transform tBtnText = row.transform.Find("ActionButton/Label");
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
        if (shopPointsText != null)
        {
            shopPointsText.text = "Available Points: " + pts;
        }

        if (powerups == null || _spawnedRows == null) return;

        for (int i = 0; i < powerups.Length; i++)
        {
            PowerupDefinition p = powerups[i];
            if (p == null) continue;

            if (_rowTitleTexts[i] != null) _rowTitleTexts[i].text = p.title;
            if (_rowDescTexts[i] != null) _rowDescTexts[i].text = p.description;
            if (_rowCostTexts[i] != null) _rowCostTexts[i].text = _owned[i] ? "OWNED" : (p.cost + " pts");
            if (_rowButtonTexts[i] != null)
            {
                _rowButtonTexts[i].text = !_owned[i] ? "Buy" : (_equipped[i] ? "Equipped" : "Equip");
            }
            if (_rowIconImages[i] != null && p.icon != null) _rowIconImages[i].sprite = p.icon;
        }
    }
}