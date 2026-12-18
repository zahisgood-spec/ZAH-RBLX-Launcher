namespace RobloxMultiLauncher.Models;

public class LogEntry
{
    public DateTime At { get; set; } = DateTime.Now;
    /// <summary>ok / info / warn / err</summary>
    public string Level { get; set; } = "info";
    public string Account { get; set; } = "";
    public string Message { get; set; } = "";
    public string Time => At.ToString("HH:mm:ss");

    /// <summary>列表依日期分組用的標題:今天 / 昨天 / 日期。</summary>
    public string DateLabel
    {
        get
        {
            var d = At.Date;
            var today = DateTime.Today;
            if (d == today) return "今天";
            if (d == today.AddDays(-1)) return "昨天";
            return At.ToString("yyyy/MM/dd");
        }
    }
}
