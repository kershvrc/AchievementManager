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
    [Header("Modular Powerups Root")]
    public Transform powerupsRoot;

    [Header("World Shop UI References")]
    public TextMeshProUGUI pointsBalanceText;
    public Transform shopContentRoot;
    public GameObject shopRowTemplate;

    [Header("Audio")]
    public AudioSource shopAudioSource;
    public AudioClip purchaseClip;
    public AudioClip toggleClip;
    public AudioClip deniedClip;

    [Header("World Baseline Movement Settings")]
    public float baseWalkSpeed = 2f;
    public float baseRunSpeed = 4f;
    public float baseJumpImpulse = 3f;
    public float baseGravityStrength = 1f;

    [Header("ClientSim Testing")]
    public int debugPointsToAdd = 100;

    private const int MAX_POWERUPS = 64;
    private PowerupDefinition[] _powerups = new PowerupDefinition[MAX_POWERUPS];
    private GameObject[] _shopRows = new GameObject[MAX_POWERUPS];
    private int _powerupCount;

    private VRCPlayerApi _localPlayer;
    private bool _dataReady;
    private int _pointsBalance;

    // Combined active modifiers
    private bool _canDoubleJump;
    private int _maxAirJumps;
    private float _doubleJumpVel = 6.2f;
    private int _airJumpsUsed;

    private bool _canAirDash;
    private int _maxAirDashes;
    private float _airDashSpeed = 10.5f;
    private float _airDashLift = 1.5f;
    private int _airDashesUsed;

    private bool _capFallSpeed;
    private float _maxFallSpeed = -2.5f;

    private void Start()
    {
        _localPlayer = Networking.LocalPlayer;
        CollectPowerups();
        BuildShopRows();
        SendCustomEventDelayedSeconds(nameof(EnsureClientSimReady), 1.0f);
    }

    public void EnsureClientSimReady()
    {
        if (!_dataReady)
        {
            _dataReady = true;
            RefreshShopUI();
        }
    }

    public void AddDebugPoints()
    {
        _dataReady = true;
        _pointsBalance += debugPointsToAdd;
        if (Utilities.IsValid(_localPlayer))
        {
            PlayerData.SetInt("ach_points", _pointsBalance);
        }
        RefreshShopUI();
    }

    private void CollectPowerups()
    {
        _powerupCount = 0;
        if (powerupsRoot == null) return;

        int count = powerupsRoot.childCount;
        for (int i = 0; i < count; i++)
        {
            Transform child = powerupsRoot.GetChild(i);
            if (!child.gameObject.activeSelf) continue;
            PowerupDefinition p = child.GetComponent<PowerupDefinition>();
            if (p != null && _powerupCount < MAX_POWERUPS)
            {
                _powerups[_powerupCount] = p;
                _powerupCount++;
            }
        }
    }

    public void LoadFromPlayerData(VRCPlayerApi localPlayer)
    {
        _localPlayer = localPlayer;
        _pointsBalance = PlayerData.HasKey(_localPlayer, "ach_points")
            ? PlayerData.GetInt(_localPlayer, "ach_points")
            : 0;

        for (int i = 0; i < _powerupCount; i++)
        {
            PowerupDefinition p = _powerups[i];
            p.isPurchased = PlayerData.HasKey(_localPlayer, "pwr_own_" + p.powerupId)
                && PlayerData.GetInt(_localPlayer, "pwr_own_" + p.powerupId) == 1;
            p.isEnabled = p.isPurchased
                && PlayerData.HasKey(_localPlayer, "pwr_on_" + p.powerupId)
                && PlayerData.GetInt(_localPlayer, "pwr_on_" + p.powerupId) == 1;
        }

        _dataReady = true;
        ReapplyAllActivePowerups();
        RefreshShopUI();
    }

    public void AwardPoints(int amount)
    {
        _dataReady = true;
        if (amount <= 0) return;
        _pointsBalance += amount;
        if (Utilities.IsValid(_localPlayer))
        {
            PlayerData.SetInt("ach_points", _pointsBalance);
        }
        RefreshShopUI();
    }

    public void GrantFreePowerup(string powerupId)
    {
        if (string.IsNullOrEmpty(powerupId)) return;
        for (int i = 0; i < _powerupCount; i++)
        {
            PowerupDefinition p = _powerups[i];
            if (p.powerupId == powerupId && !p.isPurchased)
            {
                p.isPurchased = true;
                p.isEnabled = true;
                if (Utilities.IsValid(_localPlayer))
                {
                    PlayerData.SetInt("pwr_own_" + p.powerupId, 1);
                    PlayerData.SetInt("pwr_on_" + p.powerupId, 1);
                }
                ReapplyAllActivePowerups();
                RefreshShopUI();
                return;
            }
        }
    }

    [HideInInspector] public int clickedShopIndex = -1;
    public void OnShopRowClicked()
    {
        int idx = clickedShopIndex;
        clickedShopIndex = -1;
        if (idx < 0 || idx >= _powerupCount) return;
        _dataReady = true;

        PowerupDefinition p = _powerups[idx];
        if (!p.isPurchased)
        {
            if (_pointsBalance >= p.pointCost)
            {
                _pointsBalance -= p.pointCost;
                p.isPurchased = true;
                p.isEnabled = true;
                if (Utilities.IsValid(_localPlayer))
                {
                    PlayerData.SetInt("ach_points", _pointsBalance);
                    PlayerData.SetInt("pwr_own_" + p.powerupId, 1);
                    PlayerData.SetInt("pwr_on_" + p.powerupId, 1);
                }
                PlayClip(purchaseClip);
                ReapplyAllActivePowerups();
                RefreshShopUI();
            }
            else
            {
                PlayClip(deniedClip);
            }
        }
        else
        {
            p.isEnabled = !p.isEnabled;
            if (Utilities.IsValid(_localPlayer))
            {
                PlayerData.SetInt("pwr_on_" + p.powerupId, p.isEnabled ? 1 : 0);
            }
            PlayClip(toggleClip);
            ReapplyAllActivePowerups();
            RefreshShopUI();
        }
    }

    private void PlayClip(AudioClip clip)
    {
        if (shopAudioSource != null && clip != null)
            shopAudioSource.PlayOneShot(clip);
    }

    public void ReapplyAllActivePowerups()
    {
        _canDoubleJump = false;
        _maxAirJumps = 0;
        _doubleJumpVel = 6.2f;

        _canAirDash = false;
        _maxAirDashes = 0;
        _airDashSpeed = 10.5f;
        _airDashLift = 1.5f;

        _capFallSpeed = false;
        _maxFallSpeed = -2.5f;

        float walkMult = 1f;
        float runMult = 1f;
        float jumpMult = 1f;
        float gravMult = 1f;

        for (int i = 0; i < _powerupCount; i++)
        {
            PowerupDefinition p = _powerups[i];
            bool active = p.isPurchased && p.isEnabled;

            if (p.activeObjects != null)
            {
                for (int j = 0; j < p.activeObjects.Length; j++)
                {
                    if (p.activeObjects[j] != null)
                    {
                        p.activeObjects[j].SetActive(active);
                        if (active && p.auraScale > 0f && Mathf.Abs(p.auraScale - 1f) > 0.001f)
                        {
                            p.activeObjects[j].transform.localScale = Vector3.one * p.auraScale;
                        }
                    }
                }
            }
            if (p.inactiveObjects != null)
            {
                for (int j = 0; j < p.inactiveObjects.Length; j++)
                {
                    if (p.inactiveObjects[j] != null)
                        p.inactiveObjects[j].SetActive(!active);
                }
            }

            if (!active) continue;

            if (p.grantsDoubleJump)
            {
                _canDoubleJump = true;
                _maxAirJumps = Mathf.Max(_maxAirJumps, p.extraAirJumps);
                _doubleJumpVel = Mathf.Max(_doubleJumpVel, p.doubleJumpVelocity);
            }

            if (p.grantsAirDash)
            {
                _canAirDash = true;
                _maxAirDashes = Mathf.Max(_maxAirDashes, p.maxAirDashes);
                _airDashSpeed = Mathf.Max(_airDashSpeed, p.airDashSpeed);
                _airDashLift = Mathf.Max(_airDashLift, p.airDashUpwardLift);
            }

            if (p.capFallSpeed)
            {
                _capFallSpeed = true;
                _maxFallSpeed = Mathf.Max(_maxFallSpeed, p.maxFallSpeed);
            }

            walkMult *= p.walkSpeedMultiplier;
            runMult *= p.runSpeedMultiplier;
            jumpMult *= p.jumpImpulseMultiplier;
            gravMult *= p.gravityMultiplier;
        }

        if (Utilities.IsValid(_localPlayer))
        {
            _localPlayer.SetWalkSpeed(baseWalkSpeed * walkMult);
            _localPlayer.SetRunSpeed(baseRunSpeed * runMult);
            _localPlayer.SetJumpImpulse(baseJumpImpulse * jumpMult);
            _localPlayer.SetGravityStrength(baseGravityStrength * gravMult);
        }
    }

    public override void OnPlayerRespawn(VRCPlayerApi player)
    {
        if (player != null && player.isLocal)
        {
            _airJumpsUsed = 0;
            _airDashesUsed = 0;
            ReapplyAllActivePowerups();
        }
    }

    private void Update()
    {
        if (!Utilities.IsValid(_localPlayer)) return;

        bool grounded = _localPlayer.IsPlayerGrounded();
        if (grounded)
        {
            _airJumpsUsed = 0;
            _airDashesUsed = 0;
        }
        else if (_capFallSpeed)
        {
            Vector3 vel = _localPlayer.GetVelocity();
            if (vel.y < _maxFallSpeed)
            {
                _localPlayer.SetVelocity(new Vector3(vel.x, _maxFallSpeed, vel.z));
            }
        }

        Vector3 playerPos = _localPlayer.GetPosition();
        for (int i = 0; i < _powerupCount; i++)
        {
            PowerupDefinition p = _powerups[i];
            if (p.isPurchased && p.isEnabled && p.followLocalPlayerPosition && p.activeObjects != null)
            {
                for (int j = 0; j < p.activeObjects.Length; j++)
                {
                    if (p.activeObjects[j] != null)
                        p.activeObjects[j].transform.position = playerPos + p.auraOffset;
                }
            }
        }
    }

    public override void InputJump(bool value, UdonInputEventArgs args)
    {
        if (!value || !Utilities.IsValid(_localPlayer)) return;
        if (_localPlayer.IsPlayerGrounded()) return;

        if (_canDoubleJump && _airJumpsUsed < _maxAirJumps)
        {
            _airJumpsUsed++;
            Vector3 vel = _localPlayer.GetVelocity();
            _localPlayer.SetVelocity(new Vector3(vel.x, _doubleJumpVel, vel.z));
            return;
        }

        if (_canAirDash && _airDashesUsed < _maxAirDashes)
        {
            _airDashesUsed++;
            Quaternion headRot = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).rotation;
            Vector3 forward = headRot * Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = _localPlayer.GetRotation() * Vector3.forward;
            forward.Normalize();

            Vector3 dashVel = forward * _airDashSpeed;
            dashVel.y = Mathf.Max(_localPlayer.GetVelocity().y, _airDashLift);
            _localPlayer.SetVelocity(dashVel);
        }
    }

    private void BuildShopRows()
    {
        if (shopContentRoot == null || shopRowTemplate == null) return;
        shopRowTemplate.SetActive(false);

        for (int i = 0; i < _powerupCount; i++)
        {
            PowerupDefinition p = _powerups[i];
            GameObject row = Instantiate(shopRowTemplate, shopContentRoot);
            row.name = "ShopRow_" + p.powerupId;
            row.SetActive(true);
            _shopRows[i] = row;

            ShopRowProxy proxy = row.GetComponentInChildren<ShopRowProxy>();
            if (proxy != null)
            {
                proxy.shop = this;
                proxy.rowIndex = i;
            }
        }
        RefreshShopUI();
    }

    public void RefreshShopUI()
    {
        if (pointsBalanceText != null)
        {
            pointsBalanceText.text = "POINTS: " + _pointsBalance;
        }

        for (int i = 0; i < _powerupCount; i++)
        {
            PowerupDefinition p = _powerups[i];
            GameObject row = _shopRows[i];
            if (row == null) continue;

            Transform iconTr = row.transform.Find("Icon");
            if (iconTr != null)
            {
                Image img = iconTr.GetComponent<Image>();
                if (img != null && p.icon != null) img.sprite = p.icon;
            }

            Transform titleTr = row.transform.Find("TitleText");
            if (titleTr != null)
            {
                TextMeshProUGUI tmp = titleTr.GetComponent<TextMeshProUGUI>();
                if (tmp != null) tmp.text = p.displayName;
            }

            Transform descTr = row.transform.Find("DescText");
            if (descTr != null)
            {
                TextMeshProUGUI tmp = descTr.GetComponent<TextMeshProUGUI>();
                if (tmp != null) tmp.text = p.description;
            }

            Transform btnTr = row.transform.Find("ActionButton");
            if (btnTr != null)
            {
                Image btnImg = btnTr.GetComponent<Image>();
                TextMeshProUGUI btnTmp = btnTr.GetComponentInChildren<TextMeshProUGUI>();

                if (!p.isPurchased)
                {
                    bool canAfford = _pointsBalance >= p.pointCost;
                    if (btnTmp != null) btnTmp.text = "BUY (" + p.pointCost + " PTS)";
                    if (btnImg != null) btnImg.color = canAfford
                        ? new Color(0.2f, 0.65f, 0.95f)
                        : new Color(0.3f, 0.32f, 0.38f);
                }
                else
                {
                    if (btnTmp != null) btnTmp.text = p.isEnabled ? "ACTIVE (ON)" : "EQUIP (OFF)";
                    if (btnImg != null) btnImg.color = p.isEnabled
                        ? new Color(0.22f, 0.78f, 0.45f)
                        : new Color(0.45f, 0.48f, 0.55f);
                }
            }
        }
    }
}