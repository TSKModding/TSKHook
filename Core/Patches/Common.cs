using HarmonyLib;
using TSKHook.Core.Manager;
using UnityEngine;

namespace TSKHook.Core.Patches;

public class Common
{
    private static bool isLoaded;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(GameConfig), "set_FixedFrameRate")]
    public static void set_FixedFrameRate(ref int value)
    {
        if (TSKConfig.FPS > 60)
        {
            value = TSKConfig.FPS;
            Plugin.Global.Log.LogInfo("FPS setting was overridden: " + value);
        }
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MaximizeCharaView), "SetCharaRoot_Scale")]
    public static void SetCharaRoot_Scale(ref MaximizeZoomEventData _zoomData)
    {
        if (_zoomData == null) return;

        if (_zoomData.PinchData > 0)
        {
            _zoomData.PinchData = TSKConfig.zoom;
        }
        else
        {
            _zoomData.PinchData = -TSKConfig.zoom;
        }
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MaximizeCharaView), "initialize")]
    public static void CharaViewInit(ref MaximizeCharaView __instance)
    {
        if (__instance == null) return;

        __instance.maximizeMinSize = 0.1f;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(HomeView), "Awake")]
    public static void HomeViewAwake(ref HomeView __instance)
    {
        if (!isLoaded)
        {
            if (System.OperatingSystem.IsWindows())
            {
                CatalogCleaner.ScanAndPromptOnStartup();
            }

            if (TSKConfig.TranslationEnabled)
            {
                FontManager.Initialize();
            }
            isLoaded = true;
        }
    }
}

public static class DesktopPatches
{
    [HarmonyPrefix]
    [HarmonyPatch(typeof(Screen), "SetResolution", new[] { typeof(int), typeof(int), typeof(bool) })]
    public static bool SetWindowSize(ref int width, ref int height, ref bool fullscreen)
    {
        return false;
    }
}
