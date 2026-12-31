using BepInEx.Unity.IL2CPP.Utils.Collections;
using Il2CppInterop.Runtime.Attributes;
using System;
using System.Collections;
using System.IO;
using TSKHook.Core.Localization;
using TSKHook.Core.Patches;
using TSKHook.Core.Translator;
using TSKHook.Updater;
using UnityEngine;
using Utage;

namespace TSKHook.Core;

public class PluginBehavior : MonoBehaviour
{
    private static readonly float WaitTime = 1.0f;
    private static readonly float CtrlWaitTime = 0.1f;
    public static bool IsGameSpeedChanged { get; set; }
    public static float CurrentGameSpeed { get; set; }
    private static float LastGSExecuteTime { get; set; }
    private static float LastFPSExecuteTime { get; set; }
    private static float LastSkipExecuteTime { get; set; }

    public PluginBehavior(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        Plugin.ProcessPendingTranslationApply();

        float unscaledDt = Time.unscaledDeltaTime;

        if (OperatingSystem.IsWindows())
        {
            HandleDesktopInput(unscaledDt);
        }

        LastGSExecuteTime += unscaledDt;
        if (IsGameSpeedChanged && LastGSExecuteTime >= WaitTime && !Mathf.Approximately(Time.timeScale, CurrentGameSpeed))
        {
            LastGSExecuteTime = 0.0f;
            Time.timeScale = CurrentGameSpeed;
            Plugin.Global.Log.LogInfo("Game speed changed. Reset to: " + CurrentGameSpeed + "x");
        }

        LastFPSExecuteTime += unscaledDt;
        if (TSKConfig.FPS > 60 && LastFPSExecuteTime >= WaitTime && Application.targetFrameRate < TSKConfig.FPS)
        {
            LastFPSExecuteTime = 0.0f;
            Application.targetFrameRate = TSKConfig.FPS;
            Plugin.Global.Log.LogInfo("FPS changed. Reset to: " + TSKConfig.FPS);
        }
    }

    [HideFromIl2Cpp]
    private void HandleDesktopInput(float unscaledDt)
    {
        if (Input.GetKeyDown(KeyCode.F8))
        {
            SetGameSpeed(Time.timeScale + (float)TSKConfig.Speed, "increased");
        }

        if (Input.GetKeyDown(KeyCode.F7))
        {
            SetGameSpeed(Time.timeScale - (float)TSKConfig.Speed, "decreased");
        }

        if (Input.GetKeyDown(KeyCode.F6))
        {
            SetGameSpeed(1.0f, "restored");
        }

        if (Input.GetKeyDown(KeyCode.F5))
        {
            SetGameSpeed(0.0f, "freezed");
        }

        if (Input.GetKeyDown(KeyCode.F10))
        {
            AdvTranslator.chapterDicts = new();
            LocalizedBundleProvider.ClearCaches();
            LocalizedCustomFont.ClearCache();
            if (TSKConfig.TranslationEnabled)
            {
                LocalizationIndex.Load();
                UiTextTranslator.Load();
            }
            Plugin.Global.Log.LogInfo("[Translator] cache cleared.");
            Notification.Popup("Translation", "Translation cache cleared.");
        }

        if (Input.GetKeyDown(KeyCode.F11))
        {
            TSKConfig.TranslationEnabled = !TSKConfig.TranslationEnabled;
            if (TSKConfig.TranslationEnabled)
            {
                Plugin.EnsureTranslationsInitializedAsync();
            }
            Plugin.Global.Log.LogInfo("Translation: " + (TSKConfig.TranslationEnabled ? "Enabled" : "Disabled"));
            Notification.Popup("Translation", TSKConfig.TranslationEnabled ? "Enabled" : "Disabled");
        }

        if (Input.GetKeyDown(KeyCode.F12))
        {
            StartCoroutine(ScreenshotFrame().WrapToIl2Cpp());
        }

        if (Input.GetKeyDown(KeyCode.F1))
        {
            TSKConfig.Read();
            Window.Init();
            if (TSKConfig.TranslationEnabled)
            {
                Plugin.EnsureTranslationsInitializedAsync();
            }
            Plugin.Global.Log.LogInfo("[Config] reloaded.");
        }

        LastSkipExecuteTime += unscaledDt;
        if (LastSkipExecuteTime >= CtrlWaitTime && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)))
        {
            LastSkipExecuteTime = 0.0f;
            AdvEngine advEngine = FindObjectOfType<AdvEngine>() as AdvEngine;
            if (advEngine != null && advEngine.page != null)
            {
                advEngine.page.EndPage();
            }
        }
    }

    [HideFromIl2Cpp]
    private static void SetGameSpeed(float targetSpeed, string action)
    {
        float clampedSpeed = Mathf.Max(0.0f, (float)Math.Round(targetSpeed, 4));
        CurrentGameSpeed = clampedSpeed;
        Time.timeScale = clampedSpeed;
        IsGameSpeedChanged = !Mathf.Approximately(clampedSpeed, 1.0f);
        LastGSExecuteTime = 0.0f;

        var text = $"Game speed {action}. Current: {clampedSpeed}x";
        Plugin.Global.Log.LogInfo(text);
        Notification.Popup("Game Speed", text);
    }

    [HideFromIl2Cpp]
    IEnumerator ScreenshotFrame()
    {
        yield return new WaitForEndOfFrame();

        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolderOption.Create);
        if (string.IsNullOrEmpty(pictures))
        {
            Plugin.Global.Log.LogWarning("Could not locate the Pictures folder for the screenshot.");
            yield break;
        }

        var location = Path.Combine(pictures, $"tsk_{DateTime.Now:yyyyMMdd_HHmmssff}.png");

        var texture = ScreenCapture.CaptureScreenshotAsTexture();
        if (texture == null) yield break;

        byte[] dataImage = texture.EncodeToPNG();
        if (dataImage != null)
        {
            File.WriteAllBytes(location, dataImage);
            Notification.SsPopup(location);
        }

        Destroy(texture);
    }
}
