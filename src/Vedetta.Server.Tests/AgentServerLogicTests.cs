using System.Text.Json.Nodes;
using Vedetta.Contracts.Config;
using Vedetta.Contracts.Snapshots;
using Vedetta.Server.Agents;
using Vedetta.Server.Components.Shared;
using Vedetta.Server.Services;

namespace Vedetta.Server.Tests;

public class AgentServerLogicTests
{
    [Fact]
    public void Api_keys_are_random_and_verified_against_the_hash()
    {
        var key = SecretKeys.Generate();
        var other = SecretKeys.Generate();
        var hash = SecretKeys.Hash(key);

        Assert.NotEqual(key, other);
        Assert.Equal(43, key.Length);
        Assert.Equal(64, hash.Length);
        Assert.DoesNotContain(key, hash);
        Assert.True(SecretKeys.Verify(key, hash));
        Assert.False(SecretKeys.Verify(other, hash));
        Assert.False(SecretKeys.Verify(key, null));
        Assert.False(SecretKeys.Verify("", hash));
    }

    [Fact]
    public void Config_merges_global_group_and_agent_overrides()
    {
        var global = new CollectorsConfig();

        var config = AgentConfigBuilder.Build(
            global,
            "{\"volumes\":{\"intervalSeconds\":300}}",
            "{\"Volumes\":{\"enabled\":false},\"system\":{\"intervalSeconds\":10}}");

        Assert.False(config.Collectors.Volumes.Enabled);
        Assert.Equal(300, config.Collectors.Volumes.IntervalSeconds);
        Assert.Equal(AgentConfigBuilder.MinIntervalSeconds, config.Collectors.System.IntervalSeconds);
        Assert.True(config.ConfigVersion > 0);
    }

    [Fact]
    public void Config_version_changes_only_when_content_changes()
    {
        var a = AgentConfigBuilder.Build(new CollectorsConfig(), null, null);
        var b = AgentConfigBuilder.Build(new CollectorsConfig(), "non è json", "");
        var c = AgentConfigBuilder.Build(new CollectorsConfig(), "{\"volumes\":{\"intervalSeconds\":600}}", null);

        Assert.Equal(a.ConfigVersion, b.ConfigVersion);
        Assert.NotEqual(a.ConfigVersion, c.ConfigVersion);
    }

    [Fact]
    public void Json_merge_is_recursive()
    {
        var target = new JsonObject { ["a"] = new JsonObject { ["x"] = 1, ["y"] = 2 }, ["b"] = 3 };

        AgentConfigBuilder.Merge(target, new JsonObject { ["A"] = new JsonObject { ["y"] = 5 }, ["c"] = 4 });

        Assert.Equal(1, (int)target["a"]!["x"]!);
        Assert.Equal(5, (int)target["a"]!["y"]!);
        Assert.Equal(3, (int)target["b"]!);
        Assert.Equal(4, (int)target["c"]!);
    }

    [Fact]
    public void Collection_time_is_normalized_to_utc_and_not_in_the_future()
    {
        var now = new DateTime(2026, 10, 26, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(now, SnapshotIngestService.NormalizeTime(default, now));
        Assert.Equal(now, SnapshotIngestService.NormalizeTime(now.AddHours(3), now));
        var unspecified = new DateTime(2026, 10, 26, 11, 0, 0, DateTimeKind.Unspecified);
        var normalized = SnapshotIngestService.NormalizeTime(unspecified, now);
        Assert.Equal(DateTimeKind.Utc, normalized.Kind);
        Assert.Equal(11, normalized.Hour);
    }

    [Theory]
    [InlineData(0L, "0")]
    [InlineData(2048L, "2 KB")]
    [InlineData(150L * 1024 * 1024 * 1024, "150,0 GB")]
    [InlineData(2L * 1024 * 1024 * 1024 * 1024, "2,00 TB")]
    public void Sizes_are_formatted_in_italian(long bytes, string expected)
    {
        Assert.Equal(expected, DisplayFormat.Bytes(bytes));
    }

    [Fact]
    public void Used_percent_is_rounded_and_safe()
    {
        Assert.Equal(82.0, DisplayFormat.UsedPercent(500, 90));
        Assert.Equal(0, DisplayFormat.UsedPercent(0, 0));
        Assert.Equal(0, DisplayFormat.UsedPercent(100, 200));
    }

    [Fact]
    public void Chart_is_downsampled_keeping_the_peaks()
    {
        var start = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        var points = Enumerable.Range(0, 1000)
            .Select(i => new ChartPoint(start.AddMinutes(15 * i), i == 500 ? 99 : 50))
            .ToList();

        var reduced = VolumeChartSvg.Downsample(points, 100);

        Assert.Equal(100, reduced.Count);
        Assert.Contains(reduced, p => p.Percent == 99);
        Assert.Equal(points[^1].Ts, reduced[^1].Ts);
    }

    [Fact]
    public void Chart_svg_encodes_text()
    {
        var start = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        var points = new[] { new ChartPoint(start, 10), new ChartPoint(start.AddDays(1), 20) };

        var svg = VolumeChartSvg.Render("<D:\\>", points, start, start.AddDays(1), 80, 90, t => t.ToString("dd/MM"));

        Assert.StartsWith("<svg", svg);
        Assert.Contains("&lt;D:\\&gt;", svg);
        Assert.Contains("<polyline class=\"series\"", svg);
    }

    [Fact]
    public void System_snapshot_is_accepted_in_version_1_and_2()
    {
        var versions = SnapshotIngestService.SupportedVersions[SnapshotTypes.System];

        Assert.Equal(2, SystemSnapshot.CurrentSchemaVersion);
        Assert.Contains(1, versions);
        Assert.Contains(2, versions);
    }

    [Fact]
    public void Primary_ip_prefers_the_adapter_with_a_gateway_and_skips_apipa()
    {
        var snapshot = new SystemSnapshot
        {
            NetworkAdapters =
            {
                new NetworkAdapterInfo { Name = "iSCSI", Addresses = { new IpAddressInfo { Address = "10.10.10.5", PrefixLength = 24 } } },
                new NetworkAdapterInfo { Name = "Backup", Addresses = { new IpAddressInfo { Address = "169.254.3.4" } }, Gateways = { "169.254.0.1" } },
                new NetworkAdapterInfo
                {
                    Name = "LAN", Gateways = { "192.168.1.1" },
                    Addresses = { new IpAddressInfo { Address = "fd00::20", PrefixLength = 64 }, new IpAddressInfo { Address = "192.168.1.20", PrefixLength = 24 } },
                },
            },
        };

        Assert.Equal("192.168.1.20", NetworkDisplay.PrimaryIpv4(snapshot));
        Assert.Equal(new[] { "10.10.10.5", "169.254.3.4", "192.168.1.20" }, NetworkDisplay.Ipv4Addresses(snapshot));
        Assert.Equal(@"\\192.168.1.20\Dati", NetworkDisplay.UncPath("192.168.1.20", "Dati"));
        Assert.Equal("fd00::20/64", NetworkDisplay.Address(snapshot.NetworkAdapters[2].Addresses[0]));

        // Senza gateway vale il primo IPv4 utilizzabile; senza snapshot nessuno.
        snapshot.NetworkAdapters[2].Gateways.Clear();
        Assert.Equal("10.10.10.5", NetworkDisplay.PrimaryIpv4(snapshot));
        Assert.Null(NetworkDisplay.PrimaryIpv4(null));
        Assert.Empty(NetworkDisplay.Ipv4Addresses(null));
    }
}
