using System.Text.Json;
using Microsoft.Playwright;
using SimpleBehav;
using SimpleBehav.NUnit;
using static SimpleBehav.Spec;

namespace SimpleBehav.Tests;

[PlaywrightScenario]
[Parallelizable(ParallelScope.All)]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class NUnitScenarioIsolationTests : IScenarioDefaults
{
    private readonly string _fixtureId = Guid.NewGuid().ToString("N");

    public GivenToken Configure(GivenToken token) => token.Given(new FixtureSetup(_fixtureId));

    [TestCase("first")]
    [TestCase("second")]
    public async Task Scenario_UsesTestVariantAndFixtureDefaults(string variant)
    {
        var name = "fixture-" + _fixtureId;
        await Scenario(name, name + ".cs")
            .When<IPage>("open page", async page => { await page.GotoAsync("data:text/html,<title>fixture</title>"); })
            .Then("fixture defaults applied", new FixtureAssertion(_fixtureId));

        var root = Environment.GetEnvironmentVariable("SIMPLEBEHAV_ARTIFACTS") ?? "artifacts";
        var project = GetType().Assembly.GetName().Name!;
        var suite = Path.Combine(root, project, name);
        var bundlePath = Directory.GetFiles(suite, "bundle.json", SearchOption.AllDirectories)
            .Single(path => File.ReadAllText(path).Contains(name));
        using var bundle = JsonDocument.Parse(await File.ReadAllTextAsync(bundlePath));
        Assert.That(bundle.RootElement.GetProperty("title").GetString(), Is.EqualTo($"{name}[{variant}]"));
        Assert.That(bundle.RootElement.GetRawText(), Does.Contain("fixture " + _fixtureId));
    }

    private sealed class FixtureSetup(string id) : IPlaywrightSetup
    {
        public string Label => "fixture " + id;
        public void Apply(SetupContext context) => context.AddInitScript($"window.fixtureId = '{id}';");
    }

    private sealed class FixtureAssertion(string id) : IAssertion
    {
        public string Label => "fixture defaults applied";
        public async Task RunAsync(ISetupContext context)
        {
            var page = ((SetupContext)context).Page;
            var actual = await page.EvaluateAsync<string>("window.fixtureId");
            if (actual != id) throw new InvalidOperationException("Wrong fixture defaults or page");
        }
    }
}
