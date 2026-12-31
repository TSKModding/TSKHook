using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using UtageExtensions;

namespace TSKHook.Core.Translator;

public class SubClause
{
    public string RawInput { get; set; }  // Raw sub-clause string
    public string Prefix { get; set; }    // Leading newlines and whitespace
    public string CoreText { get; set; }  // Extracted core text content
    public string Suffix { get; set; }    // Trailing newlines and whitespace
    public string Template { get; set; }  // Template key (protects EX1, EX2, EX2+)
    public List<string> Values { get; set; } = new(); // Extracted dynamic values
}

public class ParsedEquipment
{
    public List<SubClause> Clauses { get; set; } = new();
}

public class EquipTranslator
{
    public static Dictionary<string, EquipTranslator> equipmentDict = [];
    public Dictionary<string, string> Templates { get; set; } = new();

    private static readonly Regex ReColor = new(@"</?color[^>]*>", RegexOptions.Compiled);
    private static readonly Regex ReExSkill = new(@"EX\d+\+?", RegexOptions.Compiled);
    private static readonly Regex ReRange = new(@"\d+(?:\.\d+)?[～~]\d+(?:\.\d+)?", RegexOptions.Compiled);
    private static readonly Regex ReNum = new(@"\d+(?:\.\d+)?", RegexOptions.Compiled);
    private static readonly Regex ReValue = new(@"\{value\}(?:[～~]\{value\})+|\{value\}+", RegexOptions.Compiled);
    private static readonly Regex ReValExtract = new(@"(?:<color=[^>]+>)?[\d\.]+(?:</color>)?(?:[～~](?:<color=[^>]+>)?[\d\.]+(?:</color>)?)|[\d\.]+", RegexOptions.Compiled);

    private static readonly string[] NumToWords = { "ZERO", "ONE", "TWO", "THREE", "FOUR", "FIVE", "SIX", "SEVEN", "EIGHT", "NINE" };

    public EquipTranslator(string jsonString)
    {
        if (!string.IsNullOrWhiteSpace(jsonString))
        {
            Templates = JsonSerializer.Deserialize<Dictionary<string, string>>(jsonString) ?? new();
        }
    }

    public EquipTranslator(Dictionary<string, string> templates)
    {
        Templates = templates ?? new();
    }

    public bool TryGetValue(string input, out string translation)
    {
        var result = TranslateEquipment(input);
        translation = result.translation;
        return result.success;
    }

    public (string translation, bool success) TranslateEquipment(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText)) return ("empty input", false);
        if (Templates == null || Templates.Count == 0) return (rawText, false);

        // 1. Direct O(1) exact match for single-line inputs like item names
        if (Templates.TryGetValue(rawText, out string directMatch) && !string.IsNullOrWhiteSpace(directMatch))
        {
            return (directMatch, true); ;
        }

        // 2. Split and parse multi-clause stat texts
        var parsed = ProcessEquipText(rawText);
        if (parsed.Clauses.Count == 0) return (rawText, false);

        List<string> translatedParts = new();
        bool hasAnyMatch = false;

        foreach (var clause in parsed.Clauses)
        {
            if (string.IsNullOrEmpty(clause.CoreText))
            {
                translatedParts.Add(clause.RawInput);
                continue;
            }

            // 3. Search for translation using the atomized template key
            if (Templates.TryGetValue(clause.Template, out string tmplVal) && !string.IsNullOrWhiteSpace(tmplVal))
            {
                hasAnyMatch = true;
                string result = tmplVal;

                // 4. Fill in the captured dynamic values sequentially
                foreach (var val in clause.Values)
                {
                    int pos = result.IndexOf("{value}");
                    if (pos >= 0)
                    {
                        result = result.Remove(pos, 7).Insert(pos, val);
                    }
                }

                // 5. Reattach leading and trailing whitespace/newlines
                translatedParts.Add(clause.Prefix + result + clause.Suffix);
            }
            else
            {
                // Fall back to original raw input if dictionary lookup fails
                translatedParts.Add(clause.RawInput);
            }
        }

        // 6. Reassemble with slash separator
        return (string.Join("/", translatedParts), hasAnyMatch);
    }

    public static ParsedEquipment ProcessEquipText(string rawText)
    {
        var parsed = new ParsedEquipment();
        if (string.IsNullOrWhiteSpace(rawText)) return parsed;

        string[] rawParts = rawText.Split('/');

        foreach (var part in rawParts)
        {
            SplitWhitespace(part, out string prefix, out string core, out string suffix);

            if (string.IsNullOrEmpty(core))
            {
                parsed.Clauses.Add(new SubClause
                {
                    RawInput = part,
                    Prefix = prefix,
                    Suffix = suffix
                });
                continue;
            }

            string templateKey = AtomizeToTemplate(core);
            List<string> extractedVals = ExtractValues(core);

            parsed.Clauses.Add(new SubClause
            {
                RawInput = part,
                Prefix = prefix,
                CoreText = core,
                Suffix = suffix,
                Template = templateKey,
                Values = extractedVals
            });
        }

        return parsed;
    }

    private static string AtomizeToTemplate(string str)
    {
        string s = str.Replace("%", "％").Replace("(", "（").Replace(")", "）");
        s = ReColor.Replace(s, "");

        // Step 1: Protect EX skill markers (e.g., EX1, EX2, EX2+) using alphabetic placeholders
        List<string> exMarkers = new();
        s = ReExSkill.Replace(s, match =>
        {
            string wordIdx = GetWordIndex(exMarkers.Count);
            exMarkers.Add(match.Value);
            return $"___EXMARKER{wordIdx}___";
        });

        // Step 2: Replace standard numbers and ranges with {value}
        s = ReRange.Replace(s, "{value}");
        s = ReNum.Replace(s, "{value}");
        s = ReValue.Replace(s, "{value}");

        // Step 3: Restore protected EX skill markers
        for (int i = 0; i < exMarkers.Count; i++)
        {
            string wordIdx = GetWordIndex(i);
            string placeholder = $"___EXMARKER{wordIdx}___";
            s = s.Replace(placeholder, exMarkers[i]);
        }

        return s;
    }

    private static List<string> ExtractValues(string input)
    {
        // Strip EX skill markers to prevent them from being misidentified as dynamic values
        string clean = ReExSkill.Replace(input, "");
        var matches = ReValExtract.Matches(clean);

        List<string> list = new();
        foreach (Match match in matches)
        {
            list.Add(match.Value);
        }
        return list;
    }

    private static string GetWordIndex(int idx)
    {
        if (idx < NumToWords.Length) return NumToWords[idx];
        return $"NUM{idx}";
    }

    private static void SplitWhitespace(string s, out string prefix, out string core, out string suffix)
    {
        if (string.IsNullOrEmpty(s))
        {
            prefix = core = suffix = "";
            return;
        }

        int start = 0;
        while (start < s.Length && (s[start] == ' ' || s[start] == '\n' || s[start] == '\r' || s[start] == '\t'))
        {
            start++;
        }

        int end = s.Length;
        while (end > start && (s[end - 1] == ' ' || s[end - 1] == '\n' || s[end - 1] == '\r' || s[end - 1] == '\t'))
        {
            end--;
        }

        prefix = s.Substring(0, start);
        core = s.Substring(start, end - start);
        suffix = s.Substring(end);
    }

    public static void ParseAndStore(string equipmentId, Dictionary<string, string> fullDict)
    {
        if (fullDict == null)
        {
            equipmentDict[equipmentId] = new EquipTranslator(new Dictionary<string, string>());
            return;
        }
        equipmentDict[equipmentId] = new EquipTranslator(fullDict);
    }

    public static string Translate(string equipmentId, string input)
    {
        if (!TSKConfig.TranslationEnabled || string.IsNullOrEmpty(equipmentId) || input.IsNullOrEmpty()) return input;

        if (equipmentDict.TryGetValue(equipmentId, out var translator) && translator != null && translator.TryGetValue(input, out string result))
        {
            return result.IsNullOrEmpty() ? input : result;
        }

        return input;
    }
}