using SimpleBehav;
using SimpleBehav.Reporter;

namespace SimpleBehav.Tests;

public class ArtifactTests
{
    [TestCase("given")]
    [TestCase("when")]
    [TestCase("then")]
    public async Task Scenario_AssertionFails_WritesArtifactsAndRethrowsOriginal(string phase)
    {
        var root = Directory.CreateTempSubdirectory("simplebehav-");
        try
        {
            var original = Assert.Throws<AssertionException>(() => Assert.Fail("expected failure"))!;
            void FailAt(string step)
            {
                if (step == phase)
                    throw original;
            }

            var scenario = Spec.FromTestMethod("scenario", new TraceAdapter(), root.FullName, "ArtifactTests.cs")
                .Given(new ScenarioSetup(() => FailAt("given")))
                .When<object>("action", _ => FailAt("when"))
                .Then("outcome", new ScenarioAssertion(() => FailAt("then")));
            var failure = await RecordFailureAsync(scenario);

            var bundlePath = Directory.GetFiles(root.FullName, "bundle.json", SearchOption.AllDirectories).Single();
            var scenarioDir = Path.GetDirectoryName(bundlePath)!;
            var cucumber = await File.ReadAllTextAsync(Path.Combine(scenarioDir, "cucumber.json"));
            var report = await File.ReadAllTextAsync(Path.Combine(Path.GetDirectoryName(scenarioDir)!, "index.html"));
            var bundle = await File.ReadAllTextAsync(bundlePath);
            Assert.Multiple(() =>
            {
                Assert.That(failure, Is.SameAs(original));
                Assert.That(failure?.StackTrace, Does.Contain(nameof(FailAt)));
                Assert.That(bundle, Does.Contain("\"status\": \"fail\""));
                Assert.That(cucumber, Does.Contain("\"status\": \"failed\""));
                Assert.That(report, Does.Contain("1 FAILED"));
                Assert.That(File.Exists(Path.Combine(scenarioDir, "trace.zip")), Is.True);
                Assert.That(File.Exists(Path.Combine(root.FullName, "trace-viewer", "index.html")), Is.True);
            });
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static async Task<Exception?> RecordFailureAsync(ThenToken scenario)
    {
        try
        {
            await scenario;
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private sealed class ScenarioAssertion(Action assert) : IAssertion
    {
        public string Label => "outcome";

        public Task RunAsync(ISetupContext context)
        {
            assert();
            return Task.CompletedTask;
        }
    }

    private sealed record ScenarioSetup(Action Apply) : ISetup
    {
        public string Label => "precondition";
    }

    private sealed class TraceAdapter : ISystemUnderTestBuilder, IScenarioTrace
    {
        private sealed class Context : ISetupContext { }

        public Task InitializeAsync() => Task.CompletedTask;
        public ISetupContext CreateContext() => new Context();
        public Task ApplyAsync(ISetupContext ctx, ISetup setup)
        {
            ((ScenarioSetup)setup).Apply();
            return Task.CompletedTask;
        }

        public T Construct<T>(ISetupContext ctx) where T : class => (T)(object)ctx;
        public Task DisposeAsync() => Task.CompletedTask;

        public Task StartTraceAsync() => Task.CompletedTask;
        public Task StopTraceAsync(string tracePath) => File.WriteAllTextAsync(tracePath, "recorded trace");

        public void EnsureViewer(string artifactsRoot)
        {
            var dir = Directory.CreateDirectory(Path.Combine(artifactsRoot, "trace-viewer"));
            File.WriteAllText(Path.Combine(dir.FullName, "index.html"), "trace viewer");
        }
    }

    [Test]
    public async Task EmitAsync_LongShardTitles_DoNotCollapseToTheSameDirectory()
    {
        var method = "UserFilledAllPropertyDetailsUpdatesThemProceedToTheNextStepAndValidatePayload";
        var tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var suite = new[] { "SimpleBehav.Tests", "OneOnboarding", "DetailsPageFeatures" };

        var mobile = await new ArtifactEmitter($"{method}[chromium-mobile {method}]")
            .EmitAsync(new ArtifactEmitter($"{method}[chromium-mobile {method}]").Build("pass"), tmp, suite);
        var desktop = await new ArtifactEmitter($"{method}[chromium-desktop {method}]")
            .EmitAsync(new ArtifactEmitter($"{method}[chromium-desktop {method}]").Build("pass"), tmp, suite);

        Assert.That(mobile, Is.Not.EqualTo(desktop));
        Assert.That(Directory.Exists(mobile));
        Assert.That(Directory.Exists(desktop));
        Directory.Delete(tmp, recursive: true);
    }

    [Test]
    public async Task RebuildAllAsync_RewritesSuiteIndex_FromEveryShardBundle()
    {
        var tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var suitePath = new[] { "SimpleBehav.Tests", "Booking", "CheckoutTests" };
        var suiteDir = Path.Combine(tmp, Path.Combine(suitePath));

        await WriteShard(tmp, suitePath, "PlaceOrder[chromium-mobile PlaceOrder]", "pass");
        await WriteShard(tmp, suitePath, "PlaceOrder[chromium-desktop PlaceOrder]", "pass");
        // Stale per-shard index that only lists mobile (simulates GitLab last-writer-wins).
        await File.WriteAllTextAsync(Path.Combine(suiteDir, "index.html"),
            "<html><body data-title=\"PlaceOrder[chromium-mobile PlaceOrder]\"></body></html>");

        var rebuilt = await SuiteReporter.RebuildAllAsync(tmp);
        var index = await File.ReadAllTextAsync(Path.Combine(suiteDir, "index.html"));

        Assert.That(rebuilt, Is.EqualTo(1));
        Assert.That(index, Does.Contain("chromium-mobile").And.Contain("chromium-desktop"));
        Directory.Delete(tmp, recursive: true);
    }

    private static async Task WriteShard(string root, string[] suitePath, string title, string status)
    {
        var emitter = new ArtifactEmitter(title);
        emitter.AddStep(new ArtifactStep { Type = StepType.Assert, Label = "ok", DurationMs = 1 });
        await emitter.EmitAsync(emitter.Build(status), root, suitePath);
    }

    [Test]
    public void Build_ReturnsBundle_WithCorrectFields()
    {
        var emitter = new ArtifactEmitter("my scenario");
        emitter.AddStep(new ArtifactStep { Type = StepType.Setup, Label = "preconditions applied", DurationMs = 5 });
        emitter.AddStep(new ArtifactStep { Type = StepType.Act, Label = "interaction complete", DurationMs = 120 });
        emitter.AddStep(new ArtifactStep { Type = StepType.Assert, Label = "toast visible", DurationMs = 300 });

        var bundle = emitter.Build("pass");

        Assert.That(bundle.Title, Is.EqualTo("my scenario"));
        Assert.That(bundle.Status, Is.EqualTo("pass"));
        Assert.That(bundle.Steps.Count, Is.EqualTo(3));
        Assert.That(bundle.Id, Is.Not.Empty);
    }

    [Test]
    public async Task EmitAsync_WritesArtifacts_UnderTestSourcePath()
    {
        var emitter = new ArtifactEmitter("emit test");
        emitter.AddStep(new ArtifactStep { Type = StepType.Assert, Label = "report is visible", DurationMs = 12 });
        var bundle = emitter.Build("pass");
        var tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        var dir = await emitter.EmitAsync(bundle, tmp, ["SimpleBehav.Tests", "Booking", "CheckoutTests"]);

        Assert.That(dir, Is.EqualTo(Path.Combine(tmp, "SimpleBehav.Tests", "Booking", "CheckoutTests", "emit-test")));
        Assert.That(File.Exists(Path.Combine(dir, "bundle.json")), Is.True);

        var bundleJson = await File.ReadAllTextAsync(Path.Combine(dir, "bundle.json"));
        Assert.Multiple(() =>
        {
            Assert.That(bundleJson, Does.Contain("\"title\": \"emit test\""));
            Assert.That(bundleJson, Does.Contain("\"type\": \"Assert\""));
        });

        var cucumber = await File.ReadAllTextAsync(Path.Combine(dir, "cucumber.json"));
        Assert.Multiple(() =>
        {
            Assert.That(cucumber, Does.Contain("\"keyword\": \"Then \""));
            Assert.That(cucumber, Does.Contain("\"name\": \"CheckoutTests\""));
            Assert.That(cucumber, Does.Contain("\"status\": \"passed\""));
        });

        Directory.Delete(tmp, recursive: true);
    }
}
