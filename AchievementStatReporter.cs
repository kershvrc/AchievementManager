using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class AchievementStatReporter : UdonSharpBehaviour
{
    public AchievementManager manager;
    public string statId = "secret_room";
    public float amount = 1f;
    public bool addToSavedProgress = true;
    public bool triggerOnInteract = true;
    public bool triggerOnLocalEnter = false;


    public void SendReport()
    {
        if (manager == null || string.IsNullOrEmpty(statId)) return;
        manager.SetProgramVariable("reportStatId", statId);
        manager.SetProgramVariable("reportValue", amount);
        manager.SetProgramVariable("reportIsDelta", addToSavedProgress);
        manager.SendCustomEvent("ReportStatEvent");
    }

    public override void Interact()
    {
        if (triggerOnInteract) SendReport();
    }

    public override void OnPlayerTriggerEnter(VRCPlayerApi player)
    {
        if (triggerOnLocalEnter && player != null && player.isLocal)
        {
            SendReport();
        }
    }
}