using System.Runtime.InteropServices;

namespace SunCode.Desktop.Infrastructure;

internal sealed record BrowserComponentPackage(string Target, string Id, string Version, string Sha256, string Library);

internal static class BrowserComponentCatalog
{
    internal const string Version = "158.0.7";
    internal static string SourceUrl(string source) => source switch
    {
        "official" => "https://api.nuget.org/v3/index.json",
        "mirror" => "https://repo.huaweicloud.com/repository/nuget/v3/index.json",
        _ => throw new ArgumentException("Unknown Chromium download source."),
    };

    // Digests of NuGet.org repository-signed packages, shared by all download sources.
    internal static BrowserComponentPackage? ForTarget(string target) => target switch
    {
        "win-x64" => new(target, "cef.runtime.win-x64", Version, "4c6e3d3c02d645a2caa1a7f511502e506b47dee4df657ecfc571b41de17044a4", "libcef.dll"),
        "win-arm64" => new(target, "cef.runtime.win-arm64", Version, "5fef260dd7609bf65c5eb285cc5f0a16641a1face22d8702511690003ee2512f", "libcef.dll"),
        "linux-x64" => new(target, "cef.runtime.linux-x64", Version, "aa4f816d4fbefdc159babb8c9168aa3d9294740724bcae9393c0023083a4243d", "libcef.so"),
        "linux-arm64" => new(target, "cef.runtime.linux-arm64", Version, "c05a7b292ed04c27758c14a8be641ff2d1037fd712e6864115fb8260ae1c9b0e", "libcef.so"),
        // The current binding searches inside the signed .app for framework resources.
        // External macOS frameworks need a binding change before they can be activated.
        _ => null,
    };

    internal static string Target => $"{(OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsLinux() ? "linux" : "osx")}-{RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}";
    internal static BrowserComponentPackage? Current => ForTarget(Target);
}

internal sealed class BrowserComponentException(string code) : Exception(code)
{
    internal string Code { get; } = code;
}
