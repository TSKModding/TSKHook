using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace TSKHook.Core.Services;

public static class ScenarioSubmitter
{
    private const string ListApiUrl = "https://tsk.lolida.best/get_scenario_list";
    private const string SubmitApiUrl = "https://tsk.lolida.best/submit_scenario_info";
    private static readonly HttpClient client = new();

    static ScenarioSubmitter()
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"{MyPluginInfo.PLUGIN_NAME}/{MyPluginInfo.PLUGIN_VERSION}");
        client.Timeout = TimeSpan.FromSeconds(15);
    }

    public static async Task FetchAndSubmitNewScenariosAsync(Dictionary<string, string> localScenarios)
    {
        if (localScenarios == null || localScenarios.Count == 0) return;

        try
        {
            HashSet<long> existingIds = await GetExistingScenarioIdsAsync();

            var pendingToSubmit = localScenarios
                .Where(pair => long.TryParse(pair.Key, out long id) && !existingIds.Contains(id))
                .Where(pair => pair.Key.EndsWith("8"))
                .Where(pair => !string.IsNullOrWhiteSpace(pair.Value))
                .ToList();

            if (pendingToSubmit.Count == 0)
            {
                Plugin.Global.Log.LogMessage("No new scenario data to submit.");
                return;
            }

            Plugin.Global.Log.LogMessage($"Submitting {pendingToSubmit.Count} new scenario title to server...");

            await PostScenarioInfoAsync(pendingToSubmit);
        }
        catch (Exception ex)
        {
            Plugin.Global.Log.LogError($"Exception occurred during scenario submission: {ex.Message}");
        }
    }

    private static async Task<HashSet<long>> GetExistingScenarioIdsAsync()
    {
        try
        {
            var response = await client.GetAsync(ListApiUrl);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                string json = await response.Content.ReadAsStringAsync();

                var result = new HashSet<long>();
                string cleaned = json.Trim('[', ']', ' ', '\r', '\n');
                if (!string.IsNullOrEmpty(cleaned))
                {
                    foreach (var idStr in cleaned.Split(','))
                    {
                        if (long.TryParse(idStr.Trim(), out long id))
                        {
                            result.Add(id);
                        }
                    }
                }
                return result;
            }
        }
        catch
        {
            Plugin.Global.Log.LogWarning($"Failed to fetch existing IDs from server.");
        }

        return new HashSet<long>();
    }

    private static async Task PostScenarioInfoAsync(List<KeyValuePair<string, string>> payload)
    {
        var sb = new StringBuilder();
        sb.Append("{");

        for (int i = 0; i < payload.Count; i++)
        {
            var pair = payload[i];
            sb.Append($"\"{EscapeJsonString(pair.Key)}\":\"{EscapeJsonString(pair.Value)}\"");
            if (i < payload.Count - 1)
            {
                sb.Append(",");
            }
        }

        sb.Append("}");

        string jsonPayload = sb.ToString();

        var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
        HttpResponseMessage response = await client.PostAsync(SubmitApiUrl, content);
        string responseString = await response.Content.ReadAsStringAsync();

        if (response.StatusCode == HttpStatusCode.OK)
        {
            Plugin.Global.Log.LogMessage("Scenario data submitted successfully!");
        }
        else
        {
            Plugin.Global.Log.LogError($"Submission failed. Status: {response.StatusCode}, Details: {responseString}");
        }
    }

    private static string EscapeJsonString(string str)
    {
        if (string.IsNullOrEmpty(str)) return string.Empty;

        return str
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\n", "\\n")
            .Replace("\r", "\\r")
            .Replace("\t", "\\t");
    }
}