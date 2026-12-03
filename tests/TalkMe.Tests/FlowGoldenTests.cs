using System.Text.Json;
using TalkMe.Core;
using TalkMe.Core.Rules;
using Xunit.Abstractions;

namespace TalkMe.Tests;

/// <summary>
/// Vergleicht die Regel-Glaettung mit den Referenzfaellen aus dem Flow-Repo (tests/fixtures/flow-golden.json, MIT).
/// Die Quote darf nicht sinken (Ratsche); Einzelfaelle werden mit TALKME_VERBOSE=1 ausgegeben.
/// </summary>
public class FlowGoldenTests
{
    private readonly ITestOutputHelper _out;
    public FlowGoldenTests(ITestOutputHelper o) => _out = o;

    private static string FindFixture()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "tests", "fixtures", "flow-golden.json"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "tests", "fixtures", "flow-golden.json");
    }

    public static readonly string[] Tags = { "korrektur", "fehlstart", "ohne", "satzzeichen" };

    [Theory]
    [InlineData("korrektur", 0.80)]
    [InlineData("fehlstart", 0.80)]
    [InlineData("ohne", 0.90)]
    [InlineData("satzzeichen", 1.0)]
    public void Polish_cases_reach_quota(string tag, double minQuota)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(FindFixture()));
        int ok = 0, total = 0;
        foreach (var c in doc.RootElement.GetProperty("polish").EnumerateArray())
        {
            if (c.GetProperty("tag").GetString() != tag) continue;
            string input = c.GetProperty("input").GetString()!;
            string expected = c.GetProperty("expected").GetString()!;
            string actual = tag == "satzzeichen" ? PolishPipeline.Run(input, PolishStyle.Behutsam) : QuickPolish.Apply(Tidy.Apply(input));
            total++;
            if (actual == expected) ok++;
            else _out.WriteLine($"[{c.GetProperty("id").GetString()}] {input}\n   erwartet: {expected}\n   erhalten: {actual}");
        }
        _out.WriteLine($"{tag}: {ok}/{total}");
        Assert.True(total > 0);
        Assert.True((double)ok / total >= minQuota, $"{tag}: {ok}/{total} unter {minQuota:P0}");
    }
}
