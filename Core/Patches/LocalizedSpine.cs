using HarmonyLib;
using Spine.Unity;
using TSKHook.Core.Localization;

namespace TSKHook.Core.Patches;

public static class LocalizedSpine
{
    [HarmonyPrefix]
    [HarmonyPatch(typeof(SkeletonGraphic), "Initialize", new[] { typeof(bool) })]
    public static void InitializePrefix(SkeletonGraphic __instance)
    {
        if (!TSKConfig.TranslationEnabled || !LocalizationIndex.IsLoaded || __instance == null)
            return;

        SkeletonDataAsset origSkeletonData = __instance.skeletonDataAsset;
        if (origSkeletonData == null || string.IsNullOrEmpty(origSkeletonData.name))
            return;

        if (LocalizedBundleProvider.IsLocalizedSkeletonData(origSkeletonData))
            return;

        if (!LocalizationIndex.TryGetSpineAsset(origSkeletonData.name, out var entry))
            return;

        SkeletonDataAsset localized = LocalizedBundleProvider.LoadSpineSkeletonData(entry, origSkeletonData);
        if (localized == null)
            return;

        __instance.skeletonDataAsset = localized;
    }
}
