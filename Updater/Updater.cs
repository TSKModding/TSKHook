using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using System;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace TSKHook.Updater;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class UpdaterPlugin : BasePlugin
{
    public override void Load()
    {
        if (OperatingSystem.IsWindows() && Console.LargestWindowWidth > 0)
        {
            Console.OutputEncoding = Encoding.UTF8;
        }

        Global.Log = Log;
        Log.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} is loaded!");

        if (!OperatingSystem.IsWindows() && Application.platform == RuntimePlatform.Android)
        {
            AddComponent<AndroidUpdateRunner>();
            return;
        }

        VersionChecker.Run();
    }

    public class Global
    {
        public static ManualLogSource Log { get; set; }
    }
}

// Keep Unity responsive during downloads. The core installs Harmony patches and
// creates Unity objects, so it must still start on the game thread.
public sealed class AndroidUpdateRunner : MonoBehaviour
{
    private Task _pending;

    public AndroidUpdateRunner(IntPtr ptr) : base(ptr) { }

    public void Start()
    {
        _pending = Task.Run(() => VersionChecker.CheckAsync(android: true));
    }

    public void Update()
    {
        if (_pending == null || !_pending.IsCompleted) return;

        var completed = _pending;
        _pending = null;
        enabled = false;

        VersionChecker.Finish(completed);
    }
}
