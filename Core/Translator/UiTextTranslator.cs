using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TSKHook.Core.Localization;

namespace TSKHook.Core.Translator;

public static class UiTextTranslator
{
    public static string CachedUiTextPath => Path.Combine(Cacher.CacheDir, "tsk_ui", "ui_text", "zh_Hant.json");
    public static string CachedCustomUiTextPath => Path.Combine(Cacher.CacheDir, "tsk_ui", "ui_text_custom", "zh_Hant.json");
    public static string UiTextPath => Path.Combine(LocalizationIndex.RootDir, "ui_text.json");
    public static string CustomUiTextPath => Path.Combine(LocalizationIndex.RootDir, "ui_text_custom.json");

    public static bool IsLoaded { get; private set; }

    private static readonly Regex RePlaceholder = new(@"\{(\d+)(?::[^}]+)?\}", RegexOptions.Compiled);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static Dictionary<string, string> _exactMap = new(StringComparer.Ordinal);
    private static List<FormatTemplate> _formatTemplates = new();

    private sealed class FormatTemplate
    {
        public Regex Pattern { get; }
        public string[] PlaceholderTokens { get; }
        public string Translation { get; }
        public string[] Anchors { get; }
        public int LongestAnchorLength { get; }
        public int TotalLiteralLength { get; }
        public bool IsCustom { get; }

        public FormatTemplate(
            Regex pattern,
            string[] placeholderTokens,
            string translation,
            string[] anchors,
            int longestAnchorLength,
            int totalLiteralLength,
            bool isCustom)
        {
            Pattern = pattern;
            PlaceholderTokens = placeholderTokens;
            Translation = translation;
            Anchors = anchors;
            LongestAnchorLength = longestAnchorLength;
            TotalLiteralLength = totalLiteralLength;
            IsCustom = isCustom;
        }
    }

    public static void Load()
    {
        if (!TSKConfig.TranslationEnabled) return;

        var exactMap = new Dictionary<string, string>(StringComparer.Ordinal);
        var formatTemplates = new List<FormatTemplate>();

        bool hasCachedBase = File.Exists(CachedUiTextPath);
        bool hasCachedCustom = File.Exists(CachedCustomUiTextPath);
        bool hasLocalBase = File.Exists(UiTextPath);
        bool hasLocalCustom = File.Exists(CustomUiTextPath);

        if (!hasCachedBase && !hasCachedCustom && !hasLocalBase && !hasLocalCustom)
        {
            Plugin.Global.Log?.LogInfo("[UiText] No cached or local UI text files found; UI text translation inactive.");
            ApplyTables(exactMap, formatTemplates, loaded: false);
            return;
        }

        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        var customKeys = new HashSet<string>(StringComparer.Ordinal);

        // Precedence (lowest -> highest):
        // 1. Downloaded Caches/tsk_ui/ui_text/zh_Hant.json
        // 2. Downloaded Caches/tsk_ui/ui_text_custom/zh_Hant.json
        // 3. Local Localization/ui_text.json
        // 4. Local Localization/ui_text_custom.json (also allows suppressing earlier entries via "" or identical value)
        int cachedBaseCount = hasCachedBase
            ? LoadFileIntoDictionary(CachedUiTextPath, merged, customKeys, isCustom: false, allowSuppress: false)
            : 0;
        int cachedCustomCount = hasCachedCustom
            ? LoadFileIntoDictionary(CachedCustomUiTextPath, merged, customKeys, isCustom: true, allowSuppress: false)
            : 0;
        int localBaseCount = hasLocalBase
            ? LoadFileIntoDictionary(UiTextPath, merged, customKeys, isCustom: false, allowSuppress: false)
            : 0;
        int localCustomCount = hasLocalCustom
            ? LoadFileIntoDictionary(CustomUiTextPath, merged, customKeys, isCustom: true, allowSuppress: true)
            : 0;

        if (merged.Count == 0)
        {
            Plugin.Global.Log?.LogWarning("[UiText] UI text dictionaries are empty.");
            ApplyTables(exactMap, formatTemplates, loaded: false);
            return;
        }

        var trimmedCandidates = new List<KeyValuePair<string, string>>();

        foreach (var kvp in merged)
        {
            string src = kvp.Key;
            string dst = kvp.Value;

            if (RePlaceholder.IsMatch(src))
            {
                var template = TryCompileTemplate(src, dst, customKeys.Contains(src));
                if (template != null)
                {
                    formatTemplates.Add(template);
                }
            }
            else
            {
                exactMap[src] = dst;

                // Queue trimmed variant so explicit exact keys always take precedence over auto-trimmed ones
                string trimmedSrc = src.Trim();
                string trimmedDst = dst.Trim();
                if (trimmedSrc.Length != src.Length &&
                    !string.IsNullOrEmpty(trimmedSrc) &&
                    !string.Equals(trimmedSrc, trimmedDst, StringComparison.Ordinal))
                {
                    trimmedCandidates.Add(new KeyValuePair<string, string>(trimmedSrc, trimmedDst));
                }
            }
        }

        for (int i = 0; i < trimmedCandidates.Count; i++)
        {
            var kvp = trimmedCandidates[i];
            if (!exactMap.ContainsKey(kvp.Key))
            {
                exactMap[kvp.Key] = kvp.Value;
            }
        }

        // Sort most-specific templates first:
        // 1) Total literal characters (e.g. "あと{0}時間" [4] before "あと{0}" [2])
        // 2) Longest individual literal anchor
        // 3) More placeholders
        // 4) Custom overlay entries win ties
        formatTemplates.Sort((a, b) =>
        {
            int cmp = b.TotalLiteralLength.CompareTo(a.TotalLiteralLength);
            if (cmp != 0) return cmp;
            cmp = b.LongestAnchorLength.CompareTo(a.LongestAnchorLength);
            if (cmp != 0) return cmp;
            cmp = b.PlaceholderTokens.Length.CompareTo(a.PlaceholderTokens.Length);
            if (cmp != 0) return cmp;
            return b.IsCustom.CompareTo(a.IsCustom);
        });

        ApplyTables(exactMap, formatTemplates, loaded: true);
        Plugin.Global.Log?.LogMessage(
            $"[UiText] Loaded UI text dictionary: {exactMap.Count} exact entries, {formatTemplates.Count} format templates " +
            $"(cache base: {cachedBaseCount}, cache custom: {cachedCustomCount}, local base: {localBaseCount}, local custom: {localCustomCount}).");
    }

    private static int LoadFileIntoDictionary(
        string path,
        Dictionary<string, string> target,
        HashSet<string> customKeys,
        bool isCustom,
        bool allowSuppress)
    {
        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonOptions);
            if (raw == null || raw.Count == 0)
            {
                return 0;
            }

            int applied = 0;
            foreach (var kvp in raw)
            {
                if (string.IsNullOrEmpty(kvp.Key))
                    continue;

                string src = NormalizeLineEndings(kvp.Key);
                string dst = kvp.Value != null ? NormalizeLineEndings(kvp.Value) : string.Empty;

                if (string.IsNullOrEmpty(dst) || string.Equals(src, dst, StringComparison.Ordinal))
                {
                    // In local ui_text_custom.json, an empty value or identical value suppresses an earlier entry.
                    // In Weblate cached JSONs, empty strings simply mean untranslated and are skipped.
                    if (allowSuppress && target.Remove(src))
                    {
                        customKeys.Remove(src);
                        applied++;
                    }
                    continue;
                }

                target[src] = dst;
                if (isCustom)
                {
                    customKeys.Add(src);
                }
                else
                {
                    customKeys.Remove(src);
                }
                applied++;
            }

            return applied;
        }
        catch (Exception ex)
        {
            Plugin.Global.Log?.LogError($"[UiText] Failed to load '{path}': {ex.Message}");
            return 0;
        }
    }

    private static void ApplyTables(
        Dictionary<string, string> exactMap,
        List<FormatTemplate> formatTemplates,
        bool loaded)
    {
        _exactMap = exactMap;
        _formatTemplates = formatTemplates;
        IsLoaded = loaded;
    }

    public static bool TryTranslate(string input, out string translated)
    {
        translated = input;
        if (!TSKConfig.TranslationEnabled || !IsLoaded || string.IsNullOrEmpty(input))
            return false;

        string normalized = input.IndexOf('\r') >= 0 ? input.Replace("\r\n", "\n") : input;

        // 1. Fast O(1) exact match
        if (_exactMap.TryGetValue(normalized, out string exact))
        {
            translated = exact;
            return !string.Equals(translated, input, StringComparison.Ordinal);
        }

        // 2. Fast O(1) trimmed match (preserving original leading/trailing whitespace/newlines)
        string trimmed = normalized.Trim();
        if (trimmed.Length != normalized.Length && trimmed.Length > 0 && _exactMap.TryGetValue(trimmed, out string trimmedExact))
        {
            int leadLen = normalized.IndexOf(trimmed, StringComparison.Ordinal);
            string prefix = leadLen > 0 ? normalized.Substring(0, leadLen) : string.Empty;
            string suffix = leadLen + trimmed.Length < normalized.Length
                ? normalized.Substring(leadLen + trimmed.Length)
                : string.Empty;
            translated = prefix + trimmedExact + suffix;
            return !string.Equals(translated, input, StringComparison.Ordinal);
        }

        // 3. Skip pure ASCII/numeric strings (e.g. "89000", "60/60", "LV", "HP", "OK") before scanning format templates
        if (_formatTemplates.Count == 0 || !ContainsNonAscii(trimmed))
            return false;

        // 4. Precompiled {0}/{1} format template matching (with fast multi-anchor substring pre-check)
        for (int i = 0; i < _formatTemplates.Count; i++)
        {
            var tmpl = _formatTemplates[i];
            bool anchorsMatched = true;
            for (int a = 0; a < tmpl.Anchors.Length; a++)
            {
                if (normalized.IndexOf(tmpl.Anchors[a], StringComparison.Ordinal) < 0)
                {
                    anchorsMatched = false;
                    break;
                }
            }
            if (!anchorsMatched) continue;

            var match = tmpl.Pattern.Match(normalized);
            if (!match.Success) continue;

            string result = tmpl.Translation;
            for (int g = 0; g < tmpl.PlaceholderTokens.Length && g + 1 < match.Groups.Count; g++)
            {
                result = result.Replace(tmpl.PlaceholderTokens[g], match.Groups[g + 1].Value);
            }

            translated = result;
            return !string.Equals(translated, input, StringComparison.Ordinal);
        }

        return false;
    }

    private static FormatTemplate TryCompileTemplate(string src, string dst, bool isCustom)
    {
        var matches = RePlaceholder.Matches(src);
        if (matches.Count == 0) return null;

        var sb = new StringBuilder("^");
        var tokens = new List<string>(matches.Count);
        var anchors = new List<string>();
        int longestAnchorLength = 0;
        int totalLiteralLength = 0;
        int lastIndex = 0;

        foreach (Match m in matches)
        {
            if (m.Index > lastIndex)
            {
                string literal = src.Substring(lastIndex, m.Index - lastIndex);
                totalLiteralLength += literal.Length;
                if (!string.IsNullOrWhiteSpace(literal))
                {
                    anchors.Add(literal);
                    if (literal.Length > longestAnchorLength)
                    {
                        longestAnchorLength = literal.Length;
                    }
                }
                sb.Append(Regex.Escape(literal));
            }

            tokens.Add(m.Value);
            sb.Append(@"([\s\S]+?)");
            lastIndex = m.Index + m.Length;
        }

        if (lastIndex < src.Length)
        {
            string trailing = src.Substring(lastIndex);
            totalLiteralLength += trailing.Length;
            if (!string.IsNullOrWhiteSpace(trailing))
            {
                anchors.Add(trailing);
                if (trailing.Length > longestAnchorLength)
                {
                    longestAnchorLength = trailing.Length;
                }
            }
            sb.Append(Regex.Escape(trailing));
        }

        sb.Append('$');

        // Require at least one non-whitespace anchor literal so a bare "{0}" never matches arbitrary text
        if (anchors.Count == 0)
            return null;

        // Sort anchors longest-first for fastest rejection in TryTranslate
        anchors.Sort((a, b) => b.Length.CompareTo(a.Length));

        try
        {
            var regex = new Regex(sb.ToString(), RegexOptions.Compiled);
            return new FormatTemplate(
                regex,
                tokens.ToArray(),
                dst,
                anchors.ToArray(),
                longestAnchorLength,
                totalLiteralLength,
                isCustom);
        }
        catch
        {
            return null;
        }
    }

    private static string NormalizeLineEndings(string s)
    {
        return s.Replace("\\n", "\n").Replace("\r\n", "\n");
    }

    private static bool ContainsNonAscii(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] > 0x7F) return true;
        }
        return false;
    }
}
