using BepInEx.Logging;
using Il2CppInterop.Runtime.Injection;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using TSKHook.Core.Localization;
using TSKHook.Core.Manager;
using TSKHook.Core.Translator;
using UnityEngine;

namespace TSKHook.Core;

public static class Plugin
{
    private static bool _translationsInitialized;
    private static bool _isInitializingTranslations;
    private static volatile bool _pendingTranslationApply;
    private static Dictionary<string, string> _stagedNameDicts;

    public static void Initialize()
    {
        Global.Log = BepInEx.Logging.Logger.CreateLogSource("TSKHook");

        if (OperatingSystem.IsWindows() && Console.LargestWindowWidth > 0)
        {
            Console.OutputEncoding = Encoding.UTF8;
        }

        Global.Log.LogInfo($"Plugin {MyPluginInfo.PLUGIN_GUID} is loaded!");

        TSKConfig.Read();

        if (OperatingSystem.IsWindows())
        {
            Window.Init();
        }

        if (TSKConfig.TranslationEnabled)
        {
            if (OperatingSystem.IsWindows())
            {
                try
                {
                    AdvTranslator.InitAsync().Wait();
                    Cacher.InitializeTranslationsAsync().Wait();
                }
                catch
                {
                    Global.Log.LogError("[Plugin] Non-fatal exception during async translation init.");
                }

                _translationsInitialized = true;
            }

            LoadLocalTranslations();
        }
        else
        {
            Global.Log.LogInfo("[Plugin] Translation disabled in config; skipping startup translation load.");
        }

        Patch.Initialize();
        AttachPluginBehavior();

        // Android can use cached translations while the network refresh runs off the Unity thread.
        if (!OperatingSystem.IsWindows())
        {
            EnsureTranslationsInitializedAsync();
        }
    }

    private static void LoadLocalTranslations()
    {
        CacheLoader.PreloadAllCaches();
        LocalizationIndex.Load();
        UiTextTranslator.Load();
    }

    public static void EnsureTranslationsInitializedAsync()
    {
        if (!TSKConfig.TranslationEnabled || _translationsInitialized || _isInitializingTranslations)
        {
            return;
        }

        _isInitializingTranslations = true;
        try
        {
            FontManager.Initialize();
        }
        catch (Exception ex) when (!OperatingSystem.IsWindows())
        {
            Global.Log.LogWarning($"[Plugin] Using game fonts: {ex}");
        }

        Task.Run(async () =>
        {
            try
            {
                _stagedNameDicts = await AdvTranslator.FetchNameDictsAsync();
                await Cacher.InitializeTranslationsAsync();
                _pendingTranslationApply = true;
            }
            catch
            {
                Global.Log.LogError("[Plugin] Non-fatal exception during deferred translation init.");
                _isInitializingTranslations = false;
            }
        });
    }

    public static void ProcessPendingTranslationApply()
    {
        if (!_pendingTranslationApply)
        {
            return;
        }

        _pendingTranslationApply = false;

        try
        {
            if (_stagedNameDicts != null)
            {
                AdvTranslator.nameDicts = _stagedNameDicts;
                _stagedNameDicts = null;
            }

            if (TSKConfig.TranslationEnabled)
            {
                CacheLoader.PreloadAllCaches();
                LocalizationIndex.Load();
                UiTextTranslator.Load();
                _translationsInitialized = true;
                Global.Log.LogInfo("[Plugin] Deferred translations loaded.");
            }
        }
        finally
        {
            _isInitializingTranslations = false;
        }
    }

    private static void AttachPluginBehavior()
    {
        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<PluginBehavior>())
        {
            ClassInjector.RegisterTypeInIl2Cpp<PluginBehavior>();
        }

        // Replaces the base.AddComponent<PluginBehavior>() call
        GameObject host = new GameObject("TSKHook_PluginBehavior");
        UnityEngine.Object.DontDestroyOnLoad(host);
        host.hideFlags = HideFlags.HideAndDontSave;
        host.AddComponent<PluginBehavior>();
    }

    public class Global
    {
        public static ManualLogSource Log { get; set; }
    }
}