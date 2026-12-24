// SPDX-License-Identifier: GPL-3.0-or-later
using System.Diagnostics;
using Xunit;

namespace Vehimap.Tests.Unit;

public sealed partial class DesktopReleaseWorkflowTests
{
    [Fact]
    public void Nightly_publication_runs_once_per_night_or_on_manual_request_and_guards_both_jobs()
    {
        var workflow = NormalizeLineEndings(ReadWorkflow());

        Assert.Contains("\n  schedule:\n    - cron: \"17 2 * * *\"", workflow, StringComparison.Ordinal);
        Assert.Single(workflow.Split('\n'), line => line.TrimStart().StartsWith("- cron:", StringComparison.Ordinal));
        Assert.DoesNotContain("- \"dotnet-nightly\"", workflow, StringComparison.Ordinal);
        Assert.Contains("workflow_dispatch:", workflow, StringComparison.Ordinal);
        Assert.Contains("RELEASE_CHANNEL: ${{ inputs.release_channel }}", workflow, StringComparison.Ordinal);

        foreach (var job in new[] { "release", "update-manifests" })
        {
            // The raw literal inherits the C# checkout's line endings, independently of the YAML.
            var expectedGuard = NormalizeLineEndings($"""
                  {job}:
                    if: >-
                      needs.metadata.outputs.should_release == 'true' &&
                      (needs.metadata.outputs.channel != 'nightly' ||
                        github.event_name == 'schedule' ||
                        (github.event_name == 'workflow_dispatch' && inputs.release_channel == 'nightly'))
                """);
            Assert.Contains(expectedGuard, workflow, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Only_the_rolling_release_moves_its_tag_and_pins_source_to_the_tested_commit()
    {
        var workflow = NormalizeLineEndings(ReadWorkflow());
        var begin = workflow.IndexOf("\n  release:\n", StringComparison.Ordinal);
        var end = workflow.IndexOf("\n  update-manifests:\n", StringComparison.Ordinal);
        Assert.True(begin > 0 && end > begin);
        var release = workflow[begin..end];
        var guard = release.IndexOf("if [[ \"$tag\" == \"dotnet-nightly\" ]]; then", StringComparison.Ordinal);
        var guardEnd = release.IndexOf("\n          fi\n", guard, StringComparison.Ordinal);
        var nightly = release[guard..guardEnd];

        Assert.Contains("ref: ${{ github.sha }}", release);
        Assert.Contains("ref=refs/tags/dotnet-nightly", nightly);
        Assert.Contains("git ls-remote --refs origin \"$ref\"", nightly);
        Assert.Contains("git push --force-with-lease=\"$ref:$previous\" origin \"$GITHUB_SHA:$ref\"", nightly);
        Assert.Contains("gh release delete", nightly);
        Assert.DoesNotContain("gh release delete", release.Remove(guard, guardEnd - guard));
        Assert.DoesNotContain("git push", release.Remove(guard, guardEnd - guard));
        Assert.Contains("--verify-tag", release);
        Assert.Contains("/tree/%s", release);
        Assert.Contains("cancel-in-progress: false", workflow);
    }

    [Theory]
    [InlineData("Get-DotnetReleaseTrainStatus.ps1")]
    [InlineData("Test-DotnetReleasePromotion.ps1")]
    [InlineData("New-DotnetDesktopReleaseTag.ps1")]
    public void Promotion_checks_query_remote_tags_without_clobbering_a_local_nightly_tag(string filename)
    {
        var script = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "dotnet", "build", filename));
        Assert.Contains("Invoke-Git fetch --no-tags origin main", script);
        Assert.Contains("Invoke-Git ls-remote --tags origin", script);
        Assert.DoesNotContain("fetch origin main --tags", script);
    }

    [Fact]
    public void Desktop_publication_cross_publishes_both_mac_targets_without_waiting_for_an_arm_runner()
    {
        var workflow = NormalizeLineEndings(ReadWorkflow());

        foreach (var rid in new[] { "osx-x64", "osx-arm64" })
        {
            Assert.Contains($"- os: macos-15-intel\n            rid: {rid}\n            artifact: vehimap-desktop-release-{rid}", workflow);
        }
        Assert.Contains("-r ${{ matrix.rid }} --self-contained true", workflow);
        Assert.Contains("-ExpectedRuntimeIdentifier \"${{ matrix.rid }}\"", workflow);
    }

    [Fact]
    public void Release_tag_helper_rejects_nightly_before_any_git_or_build_operation()
    {
        var script = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "dotnet", "build", "New-DotnetDesktopReleaseTag.ps1"));
        var rejection = script.IndexOf("if ($Channel -eq \"nightly\")", StringComparison.Ordinal);

        Assert.True(rejection >= 0);
        Assert.True(rejection < script.IndexOf("$dotnetRoot =", StringComparison.Ordinal));
        Assert.Contains("throw \"Nightly releases run on schedule or via workflow_dispatch", script, StringComparison.Ordinal);
        Assert.DoesNotContain("\"nightly\" { \"dotnet-nightly\" }", script, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("schedule", "branch", "main", "", true, "nightly", 0)]
    [InlineData("schedule", "branch", "main", "stable", true, "nightly", 0)]
    [InlineData("push", "branch", "main", "nightly", false, "stable", 0)]
    [InlineData("pull_request", "branch", "feature", "nightly", false, "stable", 0)]
    [InlineData("workflow_dispatch", "branch", "main", "stable", false, "stable", 0)]
    [InlineData("workflow_dispatch", "branch", "main", "beta", false, "beta", 0)]
    [InlineData("workflow_dispatch", "branch", "main", "", false, "stable", 0)]
    [InlineData("workflow_dispatch", "branch", "main", "nightly", true, "nightly", 0)]
    [InlineData("workflow_dispatch", "branch", "feature", "nightly", false, "", 1)]
    [InlineData("workflow_dispatch", "tag", "dotnet-nightly", "nightly", false, "", 1)]
    [InlineData("workflow_dispatch", "tag", "dotnet-nightly", "stable", false, "stable", 0)]
    [InlineData("push", "tag", "dotnet-v{version}", "", true, "stable", 0)]
    [InlineData("push", "tag", "dotnet-beta-v{version}", "", true, "beta", 0)]
    [InlineData("push", "tag", "dotnet-nightly", "", false, "", 1)]
    public async Task Workflow_metadata_only_enables_authorized_release_events(
        string eventName, string refType, string refName, string requestedChannel,
        bool shouldRelease, string expectedChannel, int expectedExitCode)
    {
        // Execute the actual metadata step without running any build, network or release job.
        var workflow = NormalizeLineEndings(ReadWorkflow());
        var start = workflow.IndexOf("        run: |\n", StringComparison.Ordinal) + "        run: |\n".Length;
        var end = workflow.IndexOf("\n  test:", start, StringComparison.Ordinal);
        Assert.True(start > "        run: |\n".Length && end > start);
        var script = string.Join('\n', workflow[start..end].Split('\n').Select(line =>
            line.StartsWith("          ", StringComparison.Ordinal) ? line[10..] : line));
        var root = FindRepositoryRoot();
        var version = File.ReadAllText(Path.Combine(root, "src", "VERSION")).Trim();
        var outputPath = Path.GetTempFileName();
        try
        {
            var startInfo = new ProcessStartInfo(FindGitBash())
            {
                WorkingDirectory = root,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var argument in new[] { "--noprofile", "--norc", "-e", "-s" })
            {
                startInfo.ArgumentList.Add(argument);
            }
            startInfo.Environment.Remove("BASH_ENV");
            startInfo.Environment["GITHUB_EVENT_NAME"] = eventName;
            startInfo.Environment["GITHUB_REF_TYPE"] = refType;
            startInfo.Environment["GITHUB_REF_NAME"] = refName.Replace("{version}", version, StringComparison.Ordinal);
            startInfo.Environment["RELEASE_CHANNEL"] = requestedChannel;
            startInfo.Environment["GITHUB_RUN_NUMBER"] = "123";
            startInfo.Environment["GITHUB_RUN_ATTEMPT"] = "2";
            startInfo.Environment["GITHUB_OUTPUT"] = outputPath.Replace('\\', '/');

            using var process = Process.Start(startInfo)!;
            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            await process.StandardInput.WriteAsync(script + "\n");
            process.StandardInput.Close();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                throw;
            }

            Assert.True(process.ExitCode == expectedExitCode,
                $"Metadata exit code {process.ExitCode}: {await standardOutput} {await standardError}");
            var output = File.ReadAllLines(outputPath);
            if (expectedExitCode != 0)
            {
                Assert.Empty(output);
                return;
            }

            Assert.Contains($"should_release={shouldRelease.ToString().ToLowerInvariant()}", output);
            Assert.Contains($"channel={expectedChannel}", output);
            var expectedVersion = expectedChannel == "nightly" ? $"{version}-nightly.123.2" : version;
            Assert.Contains($"effective_version={expectedVersion}", output);
            var expectedTag = expectedChannel switch
            {
                "nightly" => "dotnet-nightly",
                "beta" => $"dotnet-beta-v{version}",
                _ => $"dotnet-v{version}"
            };
            Assert.Contains($"release_tag={expectedTag}", output);
            Assert.Contains($"prerelease={(expectedChannel == "stable" ? "false" : "true")}", output);
        }
        finally
        {
            File.Delete(outputPath);
        }
    }

    private static string FindGitBash()
    {
        if (!OperatingSystem.IsWindows())
        {
            return "/bin/bash";
        }

        var gitDirectories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => path.Trim('"'))
            .Where(path => File.Exists(Path.Combine(path, "git.exe")));
        var candidates = gitDirectories.SelectMany(path => new[]
        {
            Path.Combine(path, "bash.exe"),
            Path.Combine(path, "..", "bin", "bash.exe")
        }).Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "bin", "bash.exe"));
        return candidates.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("Git for Windows with Git Bash is required to test workflow metadata.");
    }
}
