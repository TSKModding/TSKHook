using BepInEx;
using System.IO;
using System.Text.Json;

namespace TSKHook.Core;

public class TSKConfig
{
    private static string ConfigPath => Path.Combine(Paths.PluginPath, "config.json");

    public static double Speed;
    public static int FPS;
    public static bool TranslationEnabled;
    public static int width;
    public static int height;
    public static float zoom;

    public static void Read()
    {
        if (File.Exists(ConfigPath))
        {
            var content = File.ReadAllText(ConfigPath);
            using var doc = JsonDocument.Parse(content);
            var config = doc.RootElement;

            var needWrite = false;

            if (config.TryGetProperty("speed", out var sValue))
            {
                Speed = sValue.GetDouble();
            }
            else
            {
                Speed = 0.5;
                needWrite = true;
            }

            if (config.TryGetProperty("fps", out var fValue))
            {
                FPS = fValue.GetInt32();
            }
            else
            {
                FPS = 60;
                needWrite = true;
            }

            if (config.TryGetProperty("translation", out var tValue))
            {
                TranslationEnabled = tValue.GetBoolean();
            }
            else
            {
                TranslationEnabled = true;
                needWrite = true;
            }

            if (config.TryGetProperty("width", out var wValue))
            {
                width = wValue.GetInt32();
            }
            else
            {
                width = 1280;
                needWrite = true;
            }

            if (config.TryGetProperty("height", out var hValue))
            {
                height = hValue.GetInt32();
            }
            else
            {
                height = 720;
                needWrite = true;
            }

            if (config.TryGetProperty("zoom", out var zValue))
            {
                zoom = (float)zValue.GetDouble();
            }
            else
            {
                zoom = 1.0f;
                needWrite = true;
            }

            if (needWrite) WriteJsonFile(Speed, FPS, TranslationEnabled, width, height, zoom);

            Plugin.Global.Log.LogInfo("Current setting:");
            Plugin.Global.Log.LogInfo("Game speed(each step): " + Speed);
            Plugin.Global.Log.LogInfo("FPS: " + FPS);
            Plugin.Global.Log.LogInfo("Translation: " + (TranslationEnabled ? "Enabled" : "Disabled"));
            Plugin.Global.Log.LogInfo("Zoom ratio: " + zoom);
        }
        else
        {
            Plugin.Global.Log.LogWarning("config.json not found!!!");
            Plugin.Global.Log.LogWarning("Using default config.");
            Speed = 0.5;
            FPS = 60;
            TranslationEnabled = true;
            width = 1280;
            height = 720;
            zoom = 1.0f;

            // Create default JSON file
            WriteJsonFile(0.5, 60, true, width, height, zoom);
        }
    }

    public static void WriteJsonFile(double speed, int fps, bool enabled, int w, int h, float z)
    {
        var config = new config
        {
            speed = speed,
            fps = fps,
            translation = enabled,
            width = w,
            height = h,
            zoom = z
        };

        var json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(ConfigPath, json);
    }

    public class config
    {
        public double speed { get; set; }
        public int fps { get; set; }
        public bool translation { get; set; }
        public int width { get; set; }
        public int height { get; set; }
        public float zoom { get; set; }
    }
}