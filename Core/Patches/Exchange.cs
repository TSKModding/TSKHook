using HarmonyLib;
using System;
using TKS.Network.Domain;
using TKS.Popup.View;
using TMPro;
using TSKHook.Core.Manager;
using TSKHook.Core.Translator;

namespace TSKHook.Core.Patches;

public class Exchange
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(PopupExchangeView), "UpdateView")]
    public static void UpdateView(ref PopupExchangeView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null || __instance.productNameValueText == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        var nameText = __instance.productNameValueText.text;
        FormatItemNameText(nameText);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(ProductListItemView), "UpdateView")]
    public static void UpdateView(ref ProductListItemView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null || __instance.productNameValueText == null) return;

        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        var nameText = __instance.productNameValueText.text;
        FormatItemNameText(nameText);
    }

    public static void FormatItemNameText(TextMeshProUGUI nameText)
    {
        if (nameText == null || FontManager.TMPTranslateFont == null) return;

        nameText.ReplaceFontOnly(FontManager.TMPTranslateFont, disableAutoSizing: true);

        nameText.enableWordWrapping = true;
        nameText.overflowMode = TextOverflowModes.Overflow;

        nameText.lineSpacing = 0f;
        nameText.lineSpacingAdjustment = 0f;

        nameText.SetAllDirty();
        nameText.ForceMeshUpdate(true, true);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ProductModel), "InjectData", new Type[] {typeof(ProductEntity), typeof(int) })]
    public static void InjectData(ProductEntity productEntity, int index)
    {
        if (!TSKConfig.TranslationEnabled || productEntity?.product_detail_list == null) return;

        var equipId = "";

        foreach (var detail in productEntity.product_detail_list)
        {
            if (detail != null && detail.equip_unit_illust_id > 0)
            {
                equipId = detail.reward_id.ToString();
            }
        }

        if (equipId != "")
        {
            productEntity.product_name = EquipTranslator.Translate(equipId, productEntity.product_name);
        }
    }
}