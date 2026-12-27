// SPDX-License-Identifier: GPL-3.0-or-later
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Vehimap.Application;
using Vehimap.Application.Abstractions;
using Vehimap.Application.Services;

namespace Vehimap.Platform;

public sealed class PlatformAutostartService : IAutostartService
{
    private const string MacLabel = "cz.vlcekapps.vehimap.desktop";
    private readonly IAppLocalizer _localizer;
    private readonly string _channel;
    private readonly string? _directory;
    private readonly LaunchCommand _command;

    public PlatformAutostartService(IAppLocalizer? localizer = null)
        : this(AssemblyAppBuildInfoProvider.ResolveCurrentReleaseChannel(), null, ResolveLaunchCommand(), localizer)
    {
    }

    internal PlatformAutostartService(string channel, string? directory, LaunchCommand command, IAppLocalizer? localizer = null)
    {
        _channel = ReleaseChannelService.Normalize(channel);
        _directory = directory;
        _command = command;
        _localizer = localizer ?? new ResourceAppLocalizer();
    }

    public Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(OwnsEntry(false) || OwnsEntry(true));
    }

    public Task SetEnabledAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (enabled)
        {
            if (!OwnsEntry(false) && !OwnsEntry(true)) CreateEntry();
        }
        else
        {
            // The old filename was shared by all channels. Never remove another install's entry.
            if (OwnsEntry(false)) File.Delete(EntryPath(false));
            if (OwnsEntry(true)) File.Delete(EntryPath(true));
        }

        return Task.CompletedTask;
    }

    private bool OwnsEntry(bool legacy)
    {
        var path = EntryPath(legacy);
        var file = new FileInfo(path);
        if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length > 65536)
            return false;

        if (OperatingSystem.IsWindows())
            return AccessWindowsShortcut(path, _command, _localizer, save: false);
        if (OperatingSystem.IsMacOS())
            return File.ReadAllText(path) == BuildMacLaunchAgentContent(_command, legacy ? null : _channel);

        // A language change may have changed Name/Comment since the entry was written.
        var expected = "Exec=" + LinuxExec(_command);
        return File.ReadLines(path).Where(line => line.StartsWith("Exec=", StringComparison.Ordinal))
            .SequenceEqual([expected]);
    }

    private void CreateEntry()
    {
        var path = EntryPath(false);
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp{Path.GetExtension(path)}");
        try
        {
            if (OperatingSystem.IsWindows())
                AccessWindowsShortcut(temporary, _command, _localizer, save: true);
            else
                File.WriteAllText(temporary, OperatingSystem.IsMacOS()
                    ? BuildMacLaunchAgentContent(_command, _channel)
                    : BuildLinuxDesktopEntryContent(_command, _localizer, _channel), new UTF8Encoding(false));

            File.Move(temporary, path, overwrite: false);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    internal string EntryPath(bool legacy)
    {
        var directory = _directory ?? GetAutostartDirectory();
        if (!Path.IsPathFullyQualified(directory)) throw new DirectoryNotFoundException();
        var name = OperatingSystem.IsWindows()
            ? (legacy ? "Vehimap Desktop.lnk" : ReleaseChannelService.GetApplicationName(_channel) + ".lnk")
            : OperatingSystem.IsMacOS()
                ? (legacy ? MacLabel + ".plist" : $"{MacLabel}.{_channel}.plist")
                : (legacy ? "vehimap-desktop.desktop" : $"vehimap-desktop-{_channel}.desktop");
        return Path.Combine(directory, name);
    }

    private static string GetAutostartDirectory()
    {
        if (OperatingSystem.IsWindows())
            return Environment.GetFolderPath(Environment.SpecialFolder.Startup);

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
            return Path.Combine(home, "Library", "LaunchAgents");

        var configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return Path.Combine(!string.IsNullOrEmpty(configHome) && Path.IsPathFullyQualified(configHome)
            ? configHome : Path.Combine(home, ".config"), "autostart");
    }

    private static LaunchCommand ResolveLaunchCommand()
    {
        var appBasePath = AppContext.BaseDirectory;
        var entryAssemblyLocation = Assembly.GetEntryAssembly()?.Location;
        var processPath = Environment.ProcessPath
            ?? entryAssemblyLocation
            ?? Path.Combine(appBasePath, OperatingSystem.IsWindows() ? "Vehimap.exe" : "Vehimap");

        if (IsDotnetHost(processPath))
        {
            var dllPath = Path.Combine(appBasePath, "Vehimap.dll");
            if (File.Exists(dllPath))
            {
                return new LaunchCommand(processPath, [dllPath]);
            }
        }

        var preferredExecutable = Path.Combine(appBasePath, OperatingSystem.IsWindows() ? "Vehimap.exe" : "Vehimap");
        if (File.Exists(preferredExecutable))
        {
            return new LaunchCommand(preferredExecutable, []);
        }

        return new LaunchCommand(processPath, []);
    }

    private static bool IsDotnetHost(string? processPath)
    {
        if (string.IsNullOrWhiteSpace(processPath))
        {
            return false;
        }

        var fileName = Path.GetFileName(processPath);
        return string.Equals(fileName, "dotnet", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "dotnet.exe", StringComparison.OrdinalIgnoreCase);
    }

    [SupportedOSPlatform("windows")]
    private static bool AccessWindowsShortcut(string shortcutPath, LaunchCommand command, IAppLocalizer localizer, bool save)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException(localizer.GetString("Platform.Autostart.WScriptUnavailable"));
        var shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException(localizer.GetString("Platform.Autostart.WScriptCreateFailed"));
        object? shortcut = null;

        try
        {
            shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [shortcutPath])
                ?? throw new InvalidOperationException(localizer.GetString("Platform.Autostart.ShortcutCreateFailed"));
            var shortcutType = shortcut.GetType();
            var arguments = string.Join(' ', command.Arguments.Select(QuoteCommandArgument));
            if (!save)
            {
                var target = shortcutType.InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null) as string;
                var args = shortcutType.InvokeMember("Arguments", BindingFlags.GetProperty, null, shortcut, null) as string;
                return string.Equals(target, command.ExecutablePath, StringComparison.OrdinalIgnoreCase)
                    && (args ?? "") == arguments;
            }
            shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, [command.ExecutablePath]);
            shortcutType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, [arguments]);
            shortcutType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, [Path.GetDirectoryName(command.ExecutablePath) ?? AppContext.BaseDirectory]);
            shortcutType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, [localizer.GetString("Platform.Autostart.Description")]);
            shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            return true;
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject(shortcut))
            {
                Marshal.FinalReleaseComObject(shortcut);
            }

            if (Marshal.IsComObject(shell))
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }
    }

    private static string LinuxExec(LaunchCommand command) =>
        string.Join(' ', command.Arguments.Prepend(command.ExecutablePath).Select(QuoteCommandArgument));

    internal static string BuildLinuxDesktopEntryContent(LaunchCommand command, IAppLocalizer? localizer = null, string? channel = null)
    {
        localizer ??= new ResourceAppLocalizer();
        var exec = LinuxExec(command);
        if (exec.Contains('\n') || exec.Contains('\r')) throw new InvalidDataException();
        return $$"""
[Desktop Entry]
Type=Application
Version=1.0
Name={{(channel is null ? localizer.GetString("Platform.Autostart.DisplayName") : ReleaseChannelService.GetApplicationName(channel))}}
Comment={{localizer.GetString("Platform.Autostart.Description")}}
Exec={{exec}}
Terminal=false
X-GNOME-Autostart-enabled=true
""";
    }

    internal static string BuildMacLaunchAgentContent(LaunchCommand command, string? channel = null)
    {
        var builder = new StringBuilder();
        builder.AppendLine("""<?xml version="1.0" encoding="UTF-8"?>""");
        builder.AppendLine("""<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "https://www.apple.com/DTDs/PropertyList-1.0.dtd">""");
        builder.AppendLine("""<plist version="1.0">""");
        builder.AppendLine("<dict>");
        builder.AppendLine("  <key>Label</key>");
        var label = channel is null ? MacLabel : $"{MacLabel}.{ReleaseChannelService.Normalize(channel)}";
        builder.AppendLine($"  <string>{label}</string>");
        builder.AppendLine("  <key>ProgramArguments</key>");
        builder.AppendLine("  <array>");
        builder.AppendLine($"    <string>{System.Security.SecurityElement.Escape(command.ExecutablePath)}</string>");
        foreach (var argument in command.Arguments)
        {
            builder.AppendLine($"    <string>{System.Security.SecurityElement.Escape(argument)}</string>");
        }

        builder.AppendLine("  </array>");
        builder.AppendLine("  <key>RunAtLoad</key>");
        builder.AppendLine("  <true/>");
        builder.AppendLine("  <key>WorkingDirectory</key>");
        builder.AppendLine($"  <string>{System.Security.SecurityElement.Escape(GetUnixWorkingDirectory(command.ExecutablePath))}</string>");
        builder.AppendLine("</dict>");
        builder.AppendLine("</plist>");
        return builder.ToString();
    }

    private static string GetUnixWorkingDirectory(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return AppContext.BaseDirectory;
        }

        var normalized = executablePath.Replace('\\', '/');
        var lastSeparator = normalized.LastIndexOf('/');
        return lastSeparator switch
        {
            < 0 => AppContext.BaseDirectory,
            0 => "/",
            _ => normalized[..lastSeparator]
        };
    }

    internal static string QuoteCommandArgument(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "\"\"";
        }

        return value.Contains(' ') || value.Contains('"')
            ? $"\"{value.Replace("\"", "\\\"", StringComparison.Ordinal)}\""
            : value;
    }

    internal sealed record LaunchCommand(
        string ExecutablePath,
        IReadOnlyList<string> Arguments);
}
