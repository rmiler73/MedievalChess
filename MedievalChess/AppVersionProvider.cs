using System.Reflection;

namespace MedievalChess;

public static class AppVersionProvider
{
    public static string Current { get; } = ResolveVersion();

    private static string ResolveVersion()
    {
        Assembly assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();

        string? informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        if (!string.IsNullOrWhiteSpace(informational))
        {
            int plusIndex = informational.IndexOf('+');
            string clean = plusIndex >= 0 ? informational[..plusIndex] : informational;
            if (!string.IsNullOrWhiteSpace(clean))
                return clean.Trim();
        }

        Version? version = assembly.GetName().Version;
        if (version is not null)
            return $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";

        return "1.0.0";
    }
}