using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using UtageExtensions;

namespace TSKHook.Core.Translator;

public class SkillTranslator
{
    private const string ValuePlaceholder = "{value}";

    // Robust Value Capture Pattern: Supports all combinations of <color> inside/outside numbers and ranges
    private const string ValueCapturePattern =
        @"((?:<color=[^>]+>)?\d+(?:\.\d+)?(?:</color>)?(?:[～~](?:<color=[^>]+>)?\d+(?:\.\d+)?(?:</color>)?)?)";

    private static readonly Regex RePrefix = new(@"^Lv\d+:\s*", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex ReCleanColor = new(@"</?color[^>]*>", RegexOptions.Compiled);
    private static readonly Regex ReExRange = new(@"(?:<color=[^>]+>)?\d+(?:\.\d+)?(?:</color>)?～(?:<color=[^>]+>)?\d+(?:\.\d+)?(?:</color>)?", RegexOptions.Compiled);
    private static readonly Regex ReNumber = new(@"\d+(?:\.\d+)?", RegexOptions.Compiled);
    private static readonly Regex ReLeftoverToken = new(@"__NUM_\d+__", RegexOptions.Compiled);
    private static readonly Regex ReMultiValue = new(@"\{value\}(?:[～~]\{value\})+|\{value\}+", RegexOptions.Compiled);
    private static readonly Regex ReExSkill = new(@"EX[12]\+?", RegexOptions.Compiled);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false
    };

    private Dictionary<string, string> _templates;
    private Dictionary<string, string> _exactMatches;
    private List<(Regex Pattern, string Translation)> _compiledTemplates;
    private bool _isCompiled;

    public Dictionary<string, string> Templates
    {
        get => _templates;
        set
        {
            _templates = value ?? new Dictionary<string, string>();
            _isCompiled = false;
        }
    }

    public SkillTranslator(string jsonString)
    {
        Templates = string.IsNullOrWhiteSpace(jsonString)
            ? new Dictionary<string, string>()
            : (JsonSerializer.Deserialize<Dictionary<string, string>>(jsonString) ?? new Dictionary<string, string>());
    }

    public SkillTranslator(Dictionary<string, string> templates)
    {
        Templates = templates ?? new Dictionary<string, string>();
    }

    private void EnsureCompiled()
    {
        if (_isCompiled) return;

        var exact = new Dictionary<string, string>(StringComparer.Ordinal);
        var compiled = new List<(Regex Pattern, string Translation)>();

        if (_templates != null)
        {
            foreach (var kvp in _templates)
            {
                if (string.IsNullOrEmpty(kvp.Key)) continue;

                string dictKey = kvp.Key.Trim().Replace("(", "（").Replace(")", "）");
                string dictValue = kvp.Value;

                // O(1) exact lookup for templates without {value} placeholders
                if (!dictKey.Contains(ValuePlaceholder, StringComparison.Ordinal))
                {
                    exact[dictKey] = dictValue;
                    continue;
                }

                string[] literalParts = dictKey.Split(ValuePlaceholder);
                for (int i = 0; i < literalParts.Length; i++)
                {
                    literalParts[i] = EscapeLiteralPart(literalParts[i]);
                }

                string pattern = "^" + string.Join(ValueCapturePattern, literalParts) + "$";

                try
                {
                    var regex = new Regex(pattern, RegexOptions.Compiled);
                    compiled.Add((regex, dictValue));
                }
                catch (ArgumentException ex)
                {
                    Plugin.Global.Log?.LogWarning($"[SkillTranslator] Skipping invalid template pattern: {ex.Message}");
                }
            }
        }

        _exactMatches = exact;
        _compiledTemplates = compiled;
        _isCompiled = true;
    }

    public bool TryGetValue(string input, out string translation)
    {
        var result = TranslateInput(input);
        translation = result.translation;
        return result.success;
    }

    public (string translation, bool success) TranslateInput(string input)
    {
        if (input.IsNullOrEmpty()) return ("empty input", false);
        if (_templates == null || _templates.Count == 0) return ("No matching translation template found", false);

        EnsureCompiled();

        // 1. Clean up prefix and normalize brackets (Full-width / Half-width alignment)
        string cleanInput = input.Trim().Replace("(", "（").Replace(")", "）");

        // 2. Fast O(1) exact match for static entries (skill names, fixed descriptions)
        if (_exactMatches.TryGetValue(cleanInput, out string exactValue) ||
            (cleanInput.Contains("<color", StringComparison.Ordinal) &&
             _exactMatches.TryGetValue(ReCleanColor.Replace(cleanInput, ""), out exactValue)))
        {
            if (string.IsNullOrWhiteSpace(exactValue))
            {
                return ("Matched template value is empty", false);
            }

            return (exactValue, true);
        }

        // 3. Match against precompiled {value} templates
        for (int t = 0; t < _compiledTemplates.Count; t++)
        {
            var entry = _compiledTemplates[t];
            var match = entry.Pattern.Match(cleanInput);

            if (match.Success)
            {
                // Return false if the matched template value is null, empty, or whitespace only
                if (string.IsNullOrWhiteSpace(entry.Translation))
                {
                    return ("Matched template value is empty", false);
                }

                string resultTranslation = entry.Translation;

                // Extract all captured values sequentially and fill them into {value}
                for (int i = 1; i < match.Groups.Count; i++)
                {
                    string capturedVal = match.Groups[i].Value;

                    int pos = resultTranslation.IndexOf(ValuePlaceholder, StringComparison.Ordinal);
                    if (pos >= 0)
                    {
                        resultTranslation = resultTranslation.Remove(pos, ValuePlaceholder.Length).Insert(pos, capturedVal);
                    }
                }

                return (resultTranslation, true);
            }
        }

        return ("No matching translation template found", false);
    }

    private static string EscapeLiteralPart(string literalPart)
    {
        var sb = new StringBuilder(literalPart.Length * 2);
        int lastIndex = 0;

        foreach (Match match in ReNumber.Matches(literalPart))
        {
            if (match.Index > lastIndex)
            {
                sb.Append(Regex.Escape(literalPart.Substring(lastIndex, match.Index - lastIndex)));
            }

            sb.Append("(?:<color=[^>]+>)?");
            sb.Append(Regex.Escape(match.Value));
            sb.Append("(?:</color>)?");
            lastIndex = match.Index + match.Length;
        }

        if (lastIndex < literalPart.Length)
        {
            sb.Append(Regex.Escape(literalPart.Substring(lastIndex)));
        }

        return sb.ToString();
    }

    public static string ProcessSkillTextWithDiff(List<string> input)
    {
        if (input == null || input.Count == 0) return "{}";

        // 1. Local function: Extract number tokens and structural template from raw text
        static (string template, List<string> tokens) Tokenize(string rawText)
        {
            string normalized = ReExRange.Replace(rawText, ValuePlaceholder);
            normalized = ReCleanColor.Replace(normalized, "");

            var tokensList = new List<string>();
            int count = 0;

            // Replace numbers sequentially with indexed placeholders __NUM_0__, __NUM_1__...
            string templateResult = ReNumber.Replace(normalized, match =>
            {
                tokensList.Add(match.Value);
                return $"__NUM_{count++}__";
            });

            return (templateResult, tokensList);
        }

        // 2. Group levels by structural template (preserving level order) so clauses unlocked at higher levels get their own entry
        var groups = new Dictionary<string, List<List<string>>>(StringComparer.Ordinal);
        var groupOrder = new List<string>();

        foreach (var entry in input)
        {
            if (string.IsNullOrWhiteSpace(entry)) continue;

            string raw = RePrefix.Replace(entry, "").Trim();
            if (string.IsNullOrEmpty(raw)) continue;

            (string template, List<string> tokens) = Tokenize(raw);
            if (!groups.TryGetValue(template, out var tokenRows))
            {
                tokenRows = new List<List<string>>();
                groups[template] = tokenRows;
                groupOrder.Add(template);
            }

            tokenRows.Add(tokens);
        }

        if (groupOrder.Count == 0) return "{}";

        // 3. Diff number tokens within each structural group
        var resultMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var template in groupOrder)
        {
            var tokenRows = groups[template];
            var firstTokens = tokenRows[0];
            string resultKey = template;

            for (int i = 0; i < firstTokens.Count; i++)
            {
                string val1 = firstTokens[i];
                string tokenKey = $"__NUM_{i}__";
                bool varies = false;

                for (int r = 1; r < tokenRows.Count; r++)
                {
                    if (tokenRows[r][i] != val1)
                    {
                        varies = true;
                        break;
                    }
                }

                // Value varies across levels in this group -> Replace with {value}
                // Value remains identical (e.g., 2 in "2つの条件") -> Restore original number
                resultKey = ReplaceFirst(resultKey, tokenKey, varies ? ValuePlaceholder : val1);
            }

            // 4. Clean up any remaining unmapped placeholders as a fallback mechanism
            resultKey = ReLeftoverToken.Replace(resultKey, ValuePlaceholder);

            // 5. Normalize consecutive duplicate {value} placeholders
            resultKey = ReMultiValue.Replace(resultKey, ValuePlaceholder);

            resultMap[resultKey] = "";
        }

        // 6. Output JSON format (preserves \n newline characters)
        return JsonSerializer.Serialize(resultMap, JsonOptions);
    }

    // Helper method to reliably replace only the first occurrence of a search string
    private static string ReplaceFirst(string text, string search, string replace)
    {
        int pos = text.IndexOf(search, StringComparison.Ordinal);
        if (pos < 0) return text;
        return text.Substring(0, pos) + replace + text.Substring(pos + search.Length);
    }

    public static string ProcessAbilityText(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "{}";

        string cleanInput = input.Trim();

        // 1. Clean <color> tags (Optional, ensures key cleanliness)
        string text = ReCleanColor.Replace(cleanInput, "");

        // 2. Protect EX Skill tags (Only EX1, EX2, EX1+, EX2+) using alphabetic placeholders
        var exMap = new Dictionary<string, string>();
        int exCount = 0;

        text = ReExSkill.Replace(text, match =>
        {
            // Use letters instead of digits to avoid matching ReNumber in step 3
            char letter = (char)('A' + exCount);
            string placeholder = $"__EXSKILLPLACEHOLDER_{letter}__";
            exMap[placeholder] = match.Value;
            exCount++;
            return placeholder;
        });

        // 3. Match pure numbers and decimals only (excluding % or ％)
        // 4. Replace only numerical values with {value}
        string resultKey = ReNumber.Replace(text, ValuePlaceholder);

        // 5. Normalize consecutive repeating {value} placeholders
        resultKey = ReMultiValue.Replace(resultKey, ValuePlaceholder);

        // 6. Restore protected EX Skill tags
        foreach (var kvp in exMap)
        {
            resultKey = resultKey.Replace(kvp.Key, kvp.Value);
        }

        // 7. Output JSON format (preserves \n newline characters)
        var resultMap = new Dictionary<string, string> { { resultKey, "" } };
        return JsonSerializer.Serialize(resultMap, JsonOptions);
    }
}