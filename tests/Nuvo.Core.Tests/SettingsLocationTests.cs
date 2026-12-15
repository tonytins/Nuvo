using Nuvo.Core.Settings;

namespace Nuvo.Core.Tests;

/// <summary>The home folder is one for the whole process, so the test that changes it runs alone.</summary>
[CollectionDefinition(nameof(HomeCollection), DisableParallelization = true)]
public sealed class HomeCollection;

/// <summary>Where the settings are kept for someone whose account is new.</summary>
[Collection(nameof(HomeCollection))]
public sealed class SettingsLocationTests
{
    // Linux's case: macOS and Windows always have the folder.
    [Fact]
    public void ANewAccountsSettingsGoInItsOwnFolder()
    {
        using TemporaryFolder home = new();
        var (oldHome, oldConfig) = (Environment.GetEnvironmentVariable("HOME"), Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"));
        try
        {
            Environment.SetEnvironmentVariable("HOME", home.Path);
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", null);

            Assert.True(Path.IsPathFullyQualified(NuvoSettings.DefaultPath), NuvoSettings.DefaultPath);
            if (OperatingSystem.IsLinux())
                Assert.Equal(Path.Combine(home.Path, ".config", "Nuvo", "settings.xml"), NuvoSettings.DefaultPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOME", oldHome);
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", oldConfig);
        }
    }
}
