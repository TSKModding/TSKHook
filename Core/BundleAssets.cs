using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TSKHook.Core;

// TSK's Android player strips the synchronous LoadAsset and LoadAllAssets
// internal calls. Request.asset / allAssets finish the load before returning.
internal static class BundleAssets
{
    internal static Object Load(AssetBundle bundle, string name, Il2CppSystem.Type type = null)
    {
        if (OperatingSystem.IsWindows())
            return type == null ? bundle.LoadAsset(name) : bundle.LoadAsset(name, type);

        var request = bundle.LoadAssetAsync(name, type ?? Il2CppType.Of<Object>());
        return request?.asset;
    }

    internal static Il2CppReferenceArray<Object> LoadAll(AssetBundle bundle, Il2CppSystem.Type type)
    {
        return OperatingSystem.IsWindows()
            ? bundle.LoadAllAssets(type)
            : bundle.LoadAllAssetsAsync(type)?.allAssets;
    }
}
