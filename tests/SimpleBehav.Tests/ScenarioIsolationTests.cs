using System.Text.Json;
using SimpleBehav;

namespace SimpleBehav.Tests;

public class ScenarioIsolationTests
{
    [TestCase("scenario")]
    [TestCase("batch")]
    [TestCase("override")]
    public async Task ConcurrentConfigurations_KeepFixturesVariantsAndArtifactsSeparate(string entrypoint)
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var configuredA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var configuredB = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var startedA = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var startedB = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task Run(string id, TaskCompletionSource configured, Task waitForConfiguration,
            TaskCompletionSource started, Task waitForStart)
        {
            var adapter = new IsolationAdapter(id);
            var output = Path.Combine(root, id);
            Spec.Configure(adapter, output, "Project" + id);
            Spec.ResolveVariant = () => id;
            Spec.ConfigureScenario = token => token.Given(new IsolationSetup(id));
            configured.SetResult();
            await waitForConfiguration;
            var name = "scenario-" + id;

            ThenToken Build(GivenToken token) => token
                .When<IsolationContext>("run " + id, async context =>
                {
                    started.SetResult();
                    await waitForStart;
                    Assert.That(context.Id, Is.EqualTo(id), "Fixture ID");
                    Assert.That(context.Setup, Is.EqualTo(id), "Scenario defaults");
                })
                .Then("verified " + id, new IsolationAssertion(id));

            if (entrypoint == "batch")
                await Spec.RunScenariosAsync([new ScenarioDefinition(name, Build)], "Isolation.cs");
            else if (entrypoint == "override")
                await Build(Spec.FromTestMethod(name, adapter, output, "Isolation.cs"));
            else
                await Build(Spec.FromTestMethod(name, sourceFile: "Isolation.cs"));
        }

        try
        {
            var a = Task.Run(() => Run("A", configuredA, configuredB.Task, startedA, startedB.Task));
            await configuredA.Task;
            var b = Task.Run(() => Run("B", configuredB, Task.CompletedTask, startedB, startedA.Task));
            await Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(15));

            foreach (var id in new[] { "A", "B" })
            {
                var files = Directory.GetFiles(Path.Combine(root, id), "bundle.json", SearchOption.AllDirectories);
                Assert.That(files, Has.Length.EqualTo(1));
                Assert.That(files[0], Does.Contain("Project" + id));
                using var bundle = JsonDocument.Parse(await File.ReadAllTextAsync(files[0]));
                Assert.That(bundle.RootElement.GetProperty("title").GetString(), Is.EqualTo($"scenario-{id}[{id}]"));
                var json = bundle.RootElement.GetRawText();
                Assert.That(json, Does.Contain("defaults " + id).And.Contain("verified " + id));
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [TestFixture]
    public class AsyncFixtureSetup
    {
        private ISystemUnderTestBuilder _builder = null!;
        private string _output = null!;

        [OneTimeSetUp]
        public async Task InitializeFixture()
        {
            await Task.Yield();
            _builder = new IsolationAdapter("fixture");
            _output = Directory.CreateTempSubdirectory("simplebehav-async-fixture-").FullName;
        }

        [SetUp]
        public void ConfigureScenario() => Spec.Configure(_builder, _output, "AsyncFixture");

        [OneTimeTearDown]
        public void DeleteArtifacts() => Directory.Delete(_output, recursive: true);

        [Test]
        public async Task ScenarioUsesFixtureInitializedByAsyncOneTimeSetUp()
        {
            await Task.Yield();
            await Spec.Scenario(sourceFile: "AsyncSetup.cs")
                .Given(new IsolationSetup("fixture"))
                .When<IsolationContext>("read fixture", context => Assert.That(context.Id, Is.EqualTo("fixture")))
                .Then("verified fixture", new IsolationAssertion("fixture"));

            var suite = Path.Combine(_output, "AsyncFixture", "AsyncSetup");
            var bundlePath = Directory.GetFiles(suite, "bundle.json", SearchOption.AllDirectories).Single();
            using var bundle = JsonDocument.Parse(await File.ReadAllTextAsync(bundlePath));
            Assert.That(bundle.RootElement.GetProperty("title").GetString(), Is.EqualTo(nameof(ScenarioUsesFixtureInitializedByAsyncOneTimeSetUp)));
            Assert.That(bundle.RootElement.GetProperty("status").GetString(), Is.EqualTo("pass"));
        }
    }

    private sealed class IsolationSetup(string id) : ISetup
    {
        public string Label => "defaults " + id;
        public string Id => id;
    }

    private sealed class IsolationContext(string id) : ISetupContext
    {
        public string Id => id;
        public string? Setup { get; set; }
    }

    private sealed class IsolationAdapter(string id) : ISystemUnderTestBuilder
    {
        public Task InitializeAsync() => Task.CompletedTask;
        public Task DisposeAsync() => Task.CompletedTask;
        public ISetupContext CreateContext() => new IsolationContext(id);
        public Task ApplyAsync(ISetupContext context, ISetup setup)
        {
            ((IsolationContext)context).Setup = ((IsolationSetup)setup).Id;
            return Task.CompletedTask;
        }
        public T Construct<T>(ISetupContext context) where T : class => (T)context;
    }

    private sealed class IsolationAssertion(string id) : IAssertion
    {
        public string Label => "verified " + id;
        public Task RunAsync(ISetupContext context)
        {
            var fixture = (IsolationContext)context;
            if (fixture.Id != id || fixture.Setup != id)
                throw new InvalidOperationException("Wrong fixture or defaults");
            return Task.CompletedTask;
        }
    }
}
