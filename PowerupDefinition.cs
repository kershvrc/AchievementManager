using UdonSharp;
using UnityEngine;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class PowerupDefinition : UdonSharpBehaviour
{
    [Header("Powerup Info")]
    public string powerupId = "double_jump";
    public string displayName = "Double Jump";
    [TextArea(1, 2)]
    public string description = "Jump a second time while mid-air.";
    public Sprite icon;
    public int pointCost = 50;

    [Header("Air Jump & Air Dash Modifiers")]
    public bool grantsDoubleJump = false;
    public int extraAirJumps = 1;
    public float doubleJumpVelocity = 6.2f;

    public bool grantsAirDash = false;
    public int maxAirDashes = 1;
    public float airDashSpeed = 10.5f;
    public float airDashUpwardLift = 1.5f;

    [Header("Slow Fall & Movement Multipliers")]
    public bool capFallSpeed = false;
    public float maxFallSpeed = -2.2f;

    public float walkSpeedMultiplier = 1f;
    public float runSpeedMultiplier = 1f;
    public float jumpImpulseMultiplier = 1f;
    public float gravityMultiplier = 1f;

    [Header("Aura / Trail & World Toggles")]
    public GameObject[] activeObjects;
    public GameObject[] inactiveObjects;
    public bool followLocalPlayerPosition = false;
    public Vector3 auraOffset = Vector3.zero;
    public float auraScale = 1f;
    public bool bobAura = false;
    public float auraBobSpeed = 2.5f;
    public float auraBobHeight = 0.12f;

    [HideInInspector] public bool isPurchased;
    [HideInInspector] public bool isEnabled;
}