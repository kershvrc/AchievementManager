using UdonSharp;
using UnityEngine;

[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class ShopRowProxy : UdonSharpBehaviour
{
    public AchievementPowerupShop shop;
    public int rowIndex = -1;

    public void OnClickButton()
    {
        if (shop == null) return;
        int idx = rowIndex >= 0 ? rowIndex : (transform.parent != null ? transform.parent.GetSiblingIndex() - 1 : -1);
        shop.SetProgramVariable("clickedShopIndex", idx);
        shop.SendCustomEvent("OnShopRowClicked");
    }
}