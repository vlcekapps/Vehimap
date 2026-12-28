// SPDX-License-Identifier: GPL-3.0-or-later
using Xunit;

namespace Vehimap.Tests.UI;

public sealed class DesktopUiTestConfigurationTests
{
    [Theory]
    [InlineData(0, true, 0)]
    [InlineData(1, true, 1)]
    [InlineData(100, false, 50)]
    public void Teardown_removes_fixture_only_after_confirmed_process_exit(int runningProbes, bool expected, int expectedWaits)
    {
        var waits = 0;
        Assert.Equal(expected, DesktopAppiumTestSession.WaitForApplicationExit(() => runningProbes-- > 0, () => waits++));
        Assert.Equal(expectedWaits, waits);
    }

    [Fact]
    public void Teardown_preserves_fixture_when_process_status_cannot_be_read()
    {
        Assert.False(DesktopAppiumTestSession.WaitForApplicationExit(
            () => throw new System.ComponentModel.Win32Exception("unavailable"), () => { }));
    }

    [Theory]
    [InlineData("<Window IsModal='False' />", false)]
    [InlineData("<Window><Window IsModal='True' IsOffscreen='False' /></Window>", true)]
    [InlineData("<Window><Window IsModal='true' /></Window>", true)]
    [InlineData("<Window><Window IsModal='True' IsOffscreen='True' /></Window>", false)]
    [InlineData("<Window><Menu IsModal='True' /></Window>", false)]
    public void Teardown_dismisses_visible_modal_windows_before_using_the_owner_menu(string source, bool expected)
    {
        Assert.Equal(expected, DesktopAppiumTestSession.HasOpenModalWindow(source));
    }

    [Theory]
    [InlineData(false, null, true)]
    [InlineData(false, "", true)]
    [InlineData(false, "http://127.0.0.1:4725", false)]
    [InlineData(true, null, false)]
    public void Live_tests_are_skipped_only_when_not_requested(bool required, string? url, bool expectedSkip)
    {
        Assert.Equal(expectedSkip, AppiumFactAttribute.GetSkipReason(required, url) is not null);
    }

    [Theory]
    [InlineData(null, 45)]
    [InlineData("", 45)]
    [InlineData("5", 5)]
    [InlineData("0", 0)]
    [InlineData("50", 50)]
    public void Launch_delay_preserves_ci_default_and_accepts_supported_driver_values(string? value, int expected)
    {
        Assert.Equal(expected, DesktopUiTestConfiguration.ResolveAppLaunchWaitSeconds(value));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("51")]
    [InlineData("1.5")]
    [InlineData("invalid")]
    public void Invalid_launch_delay_does_not_silently_change_test_timing(string value)
    {
        Assert.Throws<ArgumentException>(() => DesktopUiTestConfiguration.ResolveAppLaunchWaitSeconds(value));
    }

    [Theory]
    [InlineData(null, "Windows")]
    [InlineData("", "Windows")]
    [InlineData("Windows", "Windows")]
    [InlineData(" windows ", "Windows")]
    [InlineData("NovaWindows", "NovaWindows")]
    [InlineData(" novawindows ", "NovaWindows")]
    public void Driver_selection_is_explicit_and_preserves_existing_ci_default(string? value, string expected)
    {
        Assert.Equal(expected, DesktopUiTestConfiguration.ResolveAutomationName(value));
    }

    [Fact]
    public void Unknown_driver_does_not_silently_fall_back_to_winappdriver()
    {
        Assert.Throws<ArgumentException>(() => DesktopUiTestConfiguration.ResolveAutomationName("NovaWindow"));
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(123, 0, false)]
    [InlineData(123, 456, false)]
    [InlineData(123, 123, true)]
    public void Keyboard_input_requires_the_verified_foreground_process(uint verified, uint foreground, bool expected)
    {
        Assert.Equal(expected, DesktopAppiumTestSession.IsInputTarget(verified, foreground));
    }

    [Theory]
    [InlineData("test/Vehimap.exe", true)]
    [InlineData("test/VEHIMAP.EXE", true)]
    [InlineData("other/Vehimap.exe", false)]
    [InlineData("test/Vehimap.exe.bak", false)]
    [InlineData(null, false)]
    public void Live_input_requires_the_exact_isolated_executable(string? path, bool matches)
    {
        Assert.Equal(matches, DesktopAppiumTestSession.IsExpectedExecutable(path, "test/Vehimap.exe"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Isolated_launch_never_opens_portable_data_or_reuses_local_updates(bool damaged)
    {
        var source = Directory.CreateTempSubdirectory("vehimap-test-publish-");
        try
        {
            var executable = Path.Combine(source.FullName, "Vehimap.exe");
            File.WriteAllText(executable, "app");
            var data = source.CreateSubdirectory("Data");
            var updates = source.CreateSubdirectory("update");
            var translations = source.CreateSubdirectory("cs-CZ");
            File.WriteAllText(Path.Combine(translations.FullName, "test.dll"), "translation");
            File.WriteAllText(Path.Combine(updates.FullName, "personal.ini"), "private");
            using var locked = File.Create(Path.Combine(data.FullName, "vehimap.db"));
            var launch = DesktopAppiumTestSession.CreateIsolatedLaunchCopy(executable, damaged);
            try
            {
                Assert.Equal("app", File.ReadAllText(launch.AppPath));
                Assert.Equal("translation", File.ReadAllText(Path.Combine(launch.RootPath, "cs-CZ", "test.dll")));
                Assert.False(File.Exists(Path.Combine(launch.RootPath, "update", "personal.ini")));
                Assert.True(File.Exists(Path.Combine(launch.RootPath, "update", "latest-dotnet-win-x64.ini")));
                var testData = Path.Combine(launch.RootPath, "data");
                Assert.Equal(damaged, File.Exists(Path.Combine(testData, "vehimap.db")));
                Assert.Equal(!damaged, File.Exists(Path.Combine(testData, "vehicles.tsv")));
                Assert.Single(Directory.GetDirectories(launch.RootPath), path =>
                    Path.GetFileName(path).Equals("data", StringComparison.OrdinalIgnoreCase));
            }
            finally { Directory.Delete(launch.RootPath, recursive: true); }
        }
        finally { source.Delete(recursive: true); }
    }
}
