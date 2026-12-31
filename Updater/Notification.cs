using System;
using System.Diagnostics;
using System.Text;

namespace TSKHook.Updater;

public class Notification
{
    public static void Popup(string title, string text)
    {
        string safeTitle = (title ?? string.Empty).Replace("'", "''");
        string safeText = (text ?? string.Empty).Replace("'", "''");

        string script = $@"
$headlineText = '{safeTitle}'
$bodyText = '{safeText}'

$ToastText02 = [Windows.UI.Notifications.ToastTemplateType, Windows.UI.Notifications, ContentType = WindowsRuntime]::ToastText02
$TemplateContent = [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]::GetTemplateContent($ToastText02)

$TemplateContent.SelectSingleNode('//text[@id=""1""]').InnerText = $headlineText
$TemplateContent.SelectSingleNode('//text[@id=""2""]').InnerText = $bodyText

$AppId = 'Twinkle Star Knight'
[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]::CreateToastNotifier($AppId).Show($TemplateContent)
";

        ExecutePowerShell(script);
    }

    public static void SsPopup(string location)
    {
        if (string.IsNullOrEmpty(location)) return;
        string launchUri = new Uri(location).AbsoluteUri.Replace("'", "''");
        string safeLocation = location.Replace("'", "''");

        string script = $@"
$xml = @""
<toast activationType=""protocol"">
  <visual>
    <binding template=""ToastGeneric"">
      <text>Click to view</text>
      <text></text>
    </binding>
  </visual>
</toast>
""@

$XmlDocument = [Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime]::New()
$XmlDocument.loadXml($xml)
$XmlDocument.DocumentElement.SetAttribute('launch', '{launchUri}')
$XmlDocument.SelectSingleNode('//text[2]').InnerText = 'Screenshot saved at {safeLocation}'
$AppId = 'Twinkle Star Knight'
[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime]::CreateToastNotifier($AppId).Show($XmlDocument)
";

        ExecutePowerShell(script);
    }

    private static void ExecutePowerShell(string script)
    {
        if (!OperatingSystem.IsWindows()) return;

        try
        {
            byte[] scriptBytes = Encoding.Unicode.GetBytes(script);
            string encodedScript = Convert.ToBase64String(scriptBytes);

            var start = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encodedScript}"
            };
            Process.Start(start);
        }
        catch (Exception ex)
        {
            UpdaterPlugin.Global.Log?.LogError($"Failed to trigger toast notification: {ex}");
        }
    }
}
