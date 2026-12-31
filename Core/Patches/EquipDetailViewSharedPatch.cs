using HarmonyLib;
using System.Collections.Generic;
using TKS.Popup.View;
using TMPro;
using TSKHook.Core.Manager;
using UnityEngine;
using UnityEngine.UI;

namespace TSKHook.Core.Patches;

public static class EquipDetailViewSharedPatch
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(PictureBookEquipStatusView), "UpdateView")]
    public static void UpdatePictureBookView(EquipDataModel _model, int _index, PictureBookEquipStatusView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        ProcessEquipViewLayout(
            __instance.equipNameText != null ? __instance.equipNameText.text : null,
            __instance.equipPartText != null ? __instance.equipPartText.text : null,
            __instance.abilityText != null ? __instance.abilityText.text : null,
            __instance.abiltyTexts,
            true
        );

        if (__instance != null && __instance.transform != null)
        {
            Transform dropBtnRoot = __instance.transform.Find("ScrollRect/Content/DropStageBtnRoot") ?? __instance.transform.Find("Content/DropStageBtnRoot");
            if (dropBtnRoot == null)
            {
                foreach (Transform child in __instance.transform.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == "DropStageBtnRoot")
                    {
                        dropBtnRoot = child;
                        break;
                    }
                }
            }

            if (dropBtnRoot is RectTransform dropRt)
            {
                LayoutElement btnLe = dropRt.GetComponent<LayoutElement>();
                if (btnLe == null) btnLe = dropRt.gameObject.AddComponent<LayoutElement>();
                btnLe.enabled = true;
                btnLe.minHeight = 48f;
                btnLe.preferredHeight = 48f;
                VerticalLayoutGroup vlg = dropRt.parent?.GetComponent<VerticalLayoutGroup>();
                if (vlg != null)
                {
                    vlg.spacing = 15f;
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(dropRt);
            }
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PopupEquipDetailView), "UpdateEquipView")]
    public static void UpdatePopupView(EquipDataModel _model, ref PopupEquipDetailView __instance)
    {
        if (!TSKConfig.TranslationEnabled || __instance == null) return;

        ProcessEquipViewLayout(
            __instance.equipName != null ? __instance.equipName.text : null,
            __instance.exclusiveUnitNameText != null ? __instance.exclusiveUnitNameText.text : null,
            __instance.abilityText != null ? __instance.abilityText.text : null,
            __instance.abiltyTexts
        );
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(EquipStatusView), "Setup")]
    public static void EquipStatusViewSetup(EquipDataModel _model, bool isSelectEnchant, ref EquipStatusView __instance)
    {
        if (!TSKConfig.TranslationEnabled) return;

        ProcessEquipStatusViewOnly(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(EquipStatusView), "UpdateAbilityText")]
    public static void EquipStatusViewUpdateAbilityText(string _abi, bool isDisplayAbility, ref EquipStatusView __instance)
    {
        if (!TSKConfig.TranslationEnabled) return;

        ProcessEquipStatusViewOnly(__instance);
    }

    private static void ProcessEquipStatusViewOnly(EquipStatusView view)
    {
        if (view == null) return;
        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        // 1. Replace title fonts (without modifying position)
        if (view.equipName != null && view.equipName.text != null) view.equipName.text.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
        if (view.EquipCharaName != null && view.EquipCharaName.text != null) view.EquipCharaName.text.ReplaceFontOnly(FontManager.TMPTranslateFont, false);

        // 2. Process equipment ability text body only
        TextMeshProUGUI abilityText = view.equipAbility != null ? view.equipAbility.text : null;
        if (abilityText == null) return;

        abilityText.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
        abilityText.enableAutoSizing = false;
        abilityText.lineSpacing = -2f;
        abilityText.alignment = TextAlignmentOptions.TopLeft;
        abilityText.overflowMode = TextOverflowModes.Overflow;

        RectTransform textRt = abilityText.rectTransform;

        // Force reset standard width (328f) before calculating text bounds to prevent stale layout bounds
        textRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 328f);

        abilityText.ForceMeshUpdate(true, true);
        abilityText.Rebuild(CanvasUpdate.PreRender);

        // Calculate actual required text height safely without excessive padding
        float boundsY = abilityText.textBounds.size.y;
        float prefY = abilityText.preferredHeight;
        float realTextH = (boundsY > 10f && boundsY < 800f) ? boundsY : prefY;
        if (realTextH > 700f) realTextH = Mathf.Min(boundsY, prefY);

        float needH = string.IsNullOrEmpty(abilityText.text) ? 20f : realTextH;

        // Remove hard restrictions on the text body and set new height
        LayoutElement le = textRt.GetComponent<LayoutElement>();
        if (le != null) le.enabled = false;
        textRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, needH);

        // 3. Safely refresh parent container TextContent (preserve all fine-tuned padding to resolve blue title displacement)
        float topPaddingOffset = 45f;
        if (textRt.parent is RectTransform textContentRt && textContentRt != null)
        {
            LayoutElement parentLe = textContentRt.GetComponent<LayoutElement>();
            if (parentLe != null) parentLe.enabled = false;
            textContentRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 328f);
            textContentRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, needH);

            topPaddingOffset = Mathf.Abs(textContentRt.anchoredPosition.y);
            LayoutRebuilder.ForceRebuildLayoutImmediate(textContentRt);
        }

        // 4. Recalculate ScrollRect Content total layout and process child items (including AbilityRoot and ExclusiveRoot dynamically)
        ScrollRect sr = abilityText.GetComponentInParent<ScrollRect>();
        if (sr != null && sr.content != null)
        {
            RectTransform contentRT = sr.content;

            // Allow default VerticalLayoutGroup to layout child items automatically without forced stretching
            Canvas.ForceUpdateCanvases();

            // Calculate actual active child items height precisely
            VerticalLayoutGroup vlg = contentRT.GetComponent<VerticalLayoutGroup>();
            float spacing = vlg != null ? vlg.spacing : 0f;
            float paddingTop = vlg != null ? vlg.padding.top : 0f;
            float paddingBottom = vlg != null ? vlg.padding.bottom : 0f;

            float calculatedTotalHeight = paddingTop + paddingBottom;
            int activeChildCount = 0;

            for (int i = 0; i < contentRT.childCount; i++)
            {
                Transform child = contentRT.GetChild(i);
                if (child == null || !child.gameObject.activeSelf) continue;

                RectTransform childRt = child.GetComponent<RectTransform>();
                if (childRt != null)
                {
                    // Dynamically process AbilityRoot height during traversal with padding matching top distance
                    if (childRt.name == "AbilityRoot")
                    {
                        float requiredRootH = needH + topPaddingOffset;
                        ContentSizeFitter rootCsf = childRt.GetComponent<ContentSizeFitter>();
                        if (rootCsf != null) UnityEngine.Object.Destroy(rootCsf);

                        LayoutElement rootLe = childRt.GetComponent<LayoutElement>();
                        if (rootLe == null) rootLe = childRt.gameObject.AddComponent<LayoutElement>();
                        rootLe.enabled = true;
                        rootLe.minHeight = requiredRootH;
                        rootLe.preferredHeight = requiredRootH;
                        rootLe.flexibleHeight = -1f;

                        childRt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, requiredRootH);
                    }
                    // Process ExclusiveRoot or any exclusive-related child elements dynamically during traversal
                    else if (childRt.name.Contains("Exclusive"))
                    {
                        var exclusiveTexts = childRt.GetComponentsInChildren<TextMeshProUGUI>(true);
                        foreach (var exText in exclusiveTexts)
                        {
                            if (exText == null) continue;
                            exText.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
                            exText.lineSpacing = -2f; // Prevent line overlapping
                            exText.ForceMeshUpdate(true, true);
                        }
                    }

                    LayoutRebuilder.ForceRebuildLayoutImmediate(childRt);
                    calculatedTotalHeight += childRt.rect.height;
                    activeChildCount++;
                }
            }

            if (activeChildCount > 1)
            {
                calculatedTotalHeight += (activeChildCount - 1) * spacing;
            }

            contentRT.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, calculatedTotalHeight + 15f);

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRT);

            // Force scroll position reset to top
            sr.StopMovement();
            sr.normalizedPosition = new Vector2(0f, 1f);
            sr.velocity = Vector2.zero;
        }
    }

    private static void ProcessEquipViewLayout(
        TextMeshProUGUI nameText,
        TextMeshProUGUI exclusiveText,
        TextMeshProUGUI abilityText,
        IEnumerable<RectTransform> abiltyTexts,
        bool isBook = false)
    {
        FontManager.Initialize();
        if (FontManager.TMPTranslateFont == null) return;

        // Replace fonts
        if (nameText != null)
        {
            nameText.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
            nameText.ForceMeshUpdate(true, true);
        }

        if (exclusiveText != null)
        {
            exclusiveText.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
            exclusiveText.ForceMeshUpdate(true, true);
        }

        if (abilityText == null) return;

        // Skip layout processing if ability text is empty
        if (string.IsNullOrEmpty(abilityText.text)) return;

        // Ability text formatting parameters
        abilityText.ReplaceFontOnly(FontManager.TMPTranslateFont, false);
        abilityText.enableAutoSizing = false;
        abilityText.fontSize = 18f;
        abilityText.lineSpacing = -2f;
        abilityText.alignment = TextAlignmentOptions.TopLeft;
        abilityText.overflowMode = TextOverflowModes.Overflow;

        RectTransform textRect = abilityText.rectTransform;
        if (textRect == null) return;

        // Collect rects that need height adjustment
        var rects = new List<RectTransform>();
        if (abiltyTexts != null)
        {
            foreach (var r in abiltyTexts)
                if (r != null && !rects.Contains(r)) rects.Add(r);
        }

        if (!rects.Contains(textRect)) rects.Add(textRect);

        // Clean up legacy components from older mod versions
        if (textRect.parent != null && textRect.parent is RectTransform parentRect)
        {
            ScrollRect leftover = parentRect.GetComponent<ScrollRect>();
            if (leftover != null && leftover.content == textRect)
            {
                RectMask2D m2 = parentRect.GetComponent<RectMask2D>();
                if (m2 != null) UnityEngine.Object.Destroy(m2);
                UnityEngine.Object.Destroy(leftover);
            }
        }

        // Calculate exact text height
        abilityText.ForceMeshUpdate(true, true);
        abilityText.Rebuild(CanvasUpdate.PreRender);

        float boundsY = abilityText.textBounds.size.y;
        float prefY = abilityText.preferredHeight;
        float realTextH = (boundsY > 10f && boundsY < 600f) ? boundsY : prefY;

        float needH = realTextH + 10f;
        float containerH = needH + 45f; // Include 45f title header offset allowance for outer containers (AbilityRoot)

        foreach (var r in rects)
        {
            if (r == null) continue;

            TMP_Text tmp = r.GetComponent<TMP_Text>();

            if (isBook && tmp == null) continue;

            LayoutElement le = r.GetComponent<LayoutElement>();
            if (le != null)
            {
                le.enabled = false;
                UnityEngine.Object.Destroy(le);
            }

            if (r.parent != null)
            {
                HorizontalOrVerticalLayoutGroup hv = r.parent.GetComponent<HorizontalOrVerticalLayoutGroup>();
                if (hv != null)
                {
                    hv.childControlHeight = false;
                    hv.childForceExpandHeight = false;
                }
            }

            // Distinguish text transform from outer root container to prevent shrinking/overflowing
            float targetH = (r != textRect && r.name.Contains("Root")) ? containerH : needH;
            r.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, targetH);

            if (tmp != null)
            {
                tmp.ForceMeshUpdate(true, true);
            }
        }

        // Refresh internal Layout
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var r in rects)
                if (r != null) LayoutRebuilder.ForceRebuildLayoutImmediate(r);
        }

        // Fix outer ScrollRect and precisely calculate total accumulated Content height
        ScrollRect sr = abilityText.GetComponentInParent<ScrollRect>();
        if (sr != null && sr.content != null)
        {
            RectTransform contentRT = sr.content;

            ContentSizeFitter csf = contentRT.GetComponent<ContentSizeFitter>();
            if (csf != null) csf.enabled = false;

            // Force rebuild all child panels (StatusRoot, AbilityRoot) to resolve 1-frame height caching
            for (int i = 0; i < contentRT.childCount; i++)
            {
                Transform child = contentRT.GetChild(i);
                if (child == null || !child.gameObject.activeSelf) continue;

                RectTransform childRt = child.GetComponent<RectTransform>();
                if (childRt != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(childRt);
                }
            }

            // Calculate actual total Content height
            VerticalLayoutGroup vlg = contentRT.GetComponent<VerticalLayoutGroup>();
            float spacing = vlg != null ? vlg.spacing : 0f;
            float paddingTop = vlg != null ? vlg.padding.top : 0f;
            float paddingBottom = vlg != null ? vlg.padding.bottom : 0f;

            float calculatedTotalHeight = paddingTop + paddingBottom;
            int activeChildCount = 0;

            for (int i = 0; i < contentRT.childCount; i++)
            {
                Transform child = contentRT.GetChild(i);
                if (child == null || !child.gameObject.activeSelf) continue;

                RectTransform childRt = child.GetComponent<RectTransform>();
                if (childRt != null)
                {
                    calculatedTotalHeight += childRt.rect.height;
                    activeChildCount++;
                }
            }

            if (activeChildCount > 1)
            {
                calculatedTotalHeight += (activeChildCount - 1) * spacing;
            }

            // Add bottom padding
            float finalContentH = calculatedTotalHeight + 15f;
            contentRT.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, finalContentH);

            // Force Canvas sync to recalculate layout anchors synchronously
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRT);

            // Reset scroll position to top
            sr.StopMovement();
            sr.verticalNormalizedPosition = 1f;
            sr.Rebuild(CanvasUpdate.PostLayout);
        }
    }
}