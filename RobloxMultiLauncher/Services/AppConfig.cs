using System.Reflection;

namespace RobloxMultiLauncher.Services;

public static class AppConfig
{
    public static Version Current
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }
    }

    public static string VersionText => Current.ToString(3);
}
