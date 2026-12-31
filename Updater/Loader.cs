using BepInEx;
using System;
using System.IO;
using System.Reflection;

namespace TSKHook.Updater;

public class Loader
{
    public static string CoreDllPath = Path.Combine(Paths.PluginPath, "TSKHook.dll");

    public static void Boot()
    {
        try
        {
            if (!File.Exists(CoreDllPath))
            {
                UpdaterPlugin.Global.Log.LogError($"Core assembly not found at: {CoreDllPath}");
                return;
            }

            byte[] coreBytes = File.ReadAllBytes(CoreDllPath);
            Assembly coreAssembly = Assembly.Load(coreBytes);

            Type pluginType = coreAssembly.GetType("TSKHook.Core.Plugin");
            if (pluginType == null)
            {
                UpdaterPlugin.Global.Log.LogError("Failed to locate entry class 'TSKHook.Core.Plugin' in core assembly!");
                return;
            }

            MethodInfo initMethod = pluginType.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static);
            if (initMethod == null)
            {
                UpdaterPlugin.Global.Log.LogError("Failed to locate static method 'Initialize()' in 'TSKHook.Core.Plugin'!");
                return;
            }

            UpdaterPlugin.Global.Log.LogMessage("Loading TSKHook.Core...");
            initMethod.Invoke(null, null);
        }
        catch (Exception ex)
        {
            UpdaterPlugin.Global.Log.LogError($"Critical failure while loading TSKHook Core: {ex}");
        }
    }
}

