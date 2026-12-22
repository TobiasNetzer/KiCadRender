using System;
using System.IO;
using System.Reflection;

namespace KiCadRender.Services;

public static class AppInfo
{
    /// <summary>Settings and the crash log live here.</summary>
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KiCadRender");

    /// <summary>The version the release workflow took from the tag, e.g. 1.2.0; 1.0.0 for local builds.</summary>
    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "dev";
}
