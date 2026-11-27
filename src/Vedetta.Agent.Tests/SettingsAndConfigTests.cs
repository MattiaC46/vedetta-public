using Vedetta.Agent.Core.Config;
using Vedetta.Agent.Core.Settings;
using Vedetta.Contracts.Config;
using Vedetta.Contracts.Snapshots;

namespace Vedetta.Agent.Tests;

public class SettingsAndConfigTests
{
    private const string Thumbprint = "039058C6F2C0CB492C533B0A4D14EF77CC0F78ABCCCED5287D84A1A2011CFB81";

    [Fact]
    public void Policy_values_win_over_local_values()
    {
        var policy = new Dictionary<string, string?>
        {
            ["ServerUrl"] = "https://192.168.1.50/",
            ["Group"] = "  ",
        };
        var local = new Dictionary<string, string?>
        {
            ["ServerUrl"] = "https://10.0.0.1",
            ["EnrollmentToken"] = "token-locale",
            ["Group"] = "Server",
            ["CertThumbprint"] = "03:90:58:c6:f2:c0:cb:49:2c:53:3b:0a:4d:14:ef:77:cc:0f:78:ab:cc:ce:d5:28:7d:84:a1:a2:01:1c:fb:81",
            ["LogLevel"] = "debug",
        };

        var settings = LocalSettings.Resolve(policy, local);

        Assert.Equal("https://192.168.1.50", settings.ServerUrl);
        Assert.Equal("token-locale", settings.EnrollmentToken);
        Assert.Equal("Server", settings.Group);
        Assert.Equal(Thumbprint, settings.CertThumbprint);
        Assert.True(settings.DebugLog);
        Assert.Empty(settings.Validate());
    }

    [Fact]
    public void Validation_requires_https_and_a_valid_thumbprint()
    {
        var empty = LocalSettings.Resolve(new Dictionary<string, string?>(), new Dictionary<string, string?>());
        Assert.Single(empty.Validate());

        var http = new LocalSettings { ServerUrl = "http://192.168.1.50" };
        Assert.Contains(http.Validate(), e => e.Contains("https://"));

        var badPin = new LocalSettings { ServerUrl = "https://192.168.1.50", CertThumbprint = "ABCD" };
        Assert.Contains(badPin.Validate(), e => e.Contains("CertThumbprint"));
    }

    [Fact]
    public void Connection_differs_when_server_or_thumbprint_change()
    {
        var a = new LocalSettings { ServerUrl = "https://192.168.1.50", CertThumbprint = Thumbprint };

        Assert.False(a.ConnectionDiffers(new LocalSettings { ServerUrl = "HTTPS://192.168.1.50", CertThumbprint = Thumbprint, Group = "Altro" }));
        Assert.True(a.ConnectionDiffers(new LocalSettings { ServerUrl = "https://192.168.1.51", CertThumbprint = Thumbprint }));
        Assert.True(a.ConnectionDiffers(new LocalSettings { ServerUrl = "https://192.168.1.50" }));
    }

    [Fact]
    public void Remote_config_is_clamped_to_safe_limits()
    {
        var config = ConfigSanitizer.Sanitize(new AgentConfig
        {
            ConfigVersion = 42,
            Collectors = new CollectorsConfig
            {
                System = new CollectorSettings { Enabled = true, IntervalSeconds = 5, TimeoutSeconds = 99999 },
                Volumes = new CollectorSettings { Enabled = false, IntervalSeconds = 0 },
            },
        });

        Assert.Equal(42, config.ConfigVersion);
        Assert.Equal(ConfigSanitizer.MinIntervalSeconds, config.Collectors.System.IntervalSeconds);
        Assert.Equal(ConfigSanitizer.MaxTimeoutSeconds, config.Collectors.System.TimeoutSeconds);
        Assert.False(config.Collectors.Volumes.Enabled);
        Assert.Equal(900, config.Collectors.Volumes.IntervalSeconds);
        Assert.Equal(ConfigSanitizer.DefaultTimeoutSeconds, config.Collectors.Volumes.TimeoutSeconds);
    }

    [Fact]
    public void Missing_config_gets_defaults()
    {
        var config = ConfigSanitizer.Sanitize(null);

        Assert.Equal(0, config.ConfigVersion);
        Assert.Equal(86400, config.Collectors.System.IntervalSeconds);
        Assert.Same(config.Collectors.Volumes, ConfigSanitizer.For(config, SnapshotTypes.Volumes));
        Assert.Null(ConfigSanitizer.For(config, "hyperv"));
    }
}
