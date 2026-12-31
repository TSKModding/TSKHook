using HarmonyLib;
using TSKHook.Core.Patches;

namespace TSKHook.Core;

public class Patch
{
    public static void Initialize()
    {
        if (System.OperatingSystem.IsWindows())
        {
            Harmony.CreateAndPatchAll(typeof(DesktopPatches));
        }

        Harmony.CreateAndPatchAll(typeof(Common));
        Harmony.CreateAndPatchAll(typeof(AdvManager));
        Harmony.CreateAndPatchAll(typeof(CharacterDetail));
        Harmony.CreateAndPatchAll(typeof(EquipDetail));
        Harmony.CreateAndPatchAll(typeof(EquipDetailViewSharedPatch));
        Harmony.CreateAndPatchAll(typeof(Exchange));
        Harmony.CreateAndPatchAll(typeof(Sd));
        Harmony.CreateAndPatchAll(typeof(LocalizedUiImage));
        Harmony.CreateAndPatchAll(typeof(LocalizedUiText));
        Harmony.CreateAndPatchAll(typeof(LocalizedSpine));
        Harmony.CreateAndPatchAll(typeof(LocalizedCustomFont));
        Harmony.CreateAndPatchAll(typeof(LocalizedAddressables));
    }
}