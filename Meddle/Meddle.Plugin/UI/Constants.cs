namespace Meddle.Plugin.UI;

public class Constants
{
    public const string KoFiUrl = "https://ko-fi.com/ramen_au";
    public const string CarrdUrl = "https://meddle.carrd.co/";
    public const string DiscordUrl = "https://discord.gg/2jnZMNVM4p";
    public const string MeddleToolsUrl = "https://github.com/PassiveModding/MeddleTools";
    public const string MeddleUrl = "https://github.com/PassiveModding/Meddle";
    /// <summary>問題回報指我方 repo：台服移植的問題不該送到上游。致謝、上游連結、贊助、Discord 照舊指上游。</summary>
    public const string BugReportUrl = "https://github.com/ffxiv-tc-port/Meddle/issues";

    /// <summary>只開絕對的 https 網址，傳正規化後的 <see cref="Uri.AbsoluteUri"/>；其餘一律不開。</summary>
    public static void OpenHttpsUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = uri.AbsoluteUri, UseShellExecute = true
        });
    }

    /// <summary>
    ///     台服加固：場景／地形分頁用的結構偏移（RenderLight、EnvLighting、DecalItem、SgbFile、Terrain…）
    ///     抄自對全球版寫的參考實作，沒有對台服客戶端逐欄驗過。
    /// </summary>
    public const string TcUnverifiedOffsetWarning =
        "⚠️ 結構偏移未對台服驗證，展開可能導致崩潰；NPC 匯出不需要此分頁。";
}
