using Microsoft.Extensions.DependencyInjection;
using SimpleBehav;

namespace SimpleBehav.Tests;

public class DependencyInjectionBuilderTests
{
    [Test]
    public async Task GivenSetup_IsAwaitedOnceAfterBootAndBeforeWhen()
    {
        var output = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var inventory = new Inventory();
        var services = new InventoryServices(inventory);
        var finishSetup = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var setupCalls = 0;
        int? stockAtWhen = null;
        var builder = new DependencyInjectionBuilder<Inventory>(
            () => services,
            state => { state.Stock = 1; return Task.CompletedTask; },
            _ => throw new InvalidOperationException("This scenario does not use a page"));

        try
        {
            Task scenario = Spec.FromTestMethod("Customer checks available inventory", builder, outDir: output)
                .Given(DependencyInjectionBuilder<Inventory>.Boot)
                .And(Setup.Create("three items are in stock", async () =>
                {
                    setupCalls++;
                    await finishSetup.Task;
                    inventory.Stock += 2;
                }))
                .When<Inventory>("customer checks inventory", state => { stockAtWhen = state.Stock; })
                .Then("three items are available", new Check(() =>
                {
                    Assert.That(stockAtWhen, Is.EqualTo(3));
                    Assert.That(setupCalls, Is.EqualTo(1));
                }));

            var setupCallsWhilePaused = setupCalls;
            var stockObservedWhilePaused = stockAtWhen;
            finishSetup.SetResult();
            await scenario;

            Assert.That(setupCallsWhilePaused, Is.EqualTo(1), "Given should have started before the gate was released.");
            Assert.That(stockObservedWhilePaused, Is.Null, "When must not start while Given is paused.");
        }
        finally
        {
            await builder.DisposeAsync();
            if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
        }
    }

    [Test]
    public async Task UnsupportedSetup_IsRejected()
    {
        var services = new InventoryServices(new Inventory());
        var builder = new DependencyInjectionBuilder<Inventory>(
            () => services, _ => Task.CompletedTask, _ => throw new NotSupportedException());

        try
        {
            var context = builder.CreateContext();
            var error = Assert.ThrowsAsync<InvalidOperationException>(
                () => builder.ApplyAsync(context, new UnsupportedSetup()));
            Assert.That(error!.Message, Does.Contain("unsupported inventory setup"));
        }
        finally
        {
            await builder.DisposeAsync();
        }
    }

    private sealed class Inventory
    {
        internal int Stock { get; set; }
    }

    private sealed class InventoryServices(Inventory inventory) : IServiceProvider, IServiceScopeFactory, IServiceScope
    {
        public IServiceProvider ServiceProvider => this;
        public IServiceScope CreateScope() => this;
        public void Dispose() { }
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IServiceScopeFactory) ? this :
            serviceType == typeof(Inventory) ? inventory : null;
    }

    private sealed class Check(Action check) : IAssertion
    {
        public string Label => "three items are available";
        public Task RunAsync(ISetupContext context) { check(); return Task.CompletedTask; }
    }

    private sealed class UnsupportedSetup : ISetup
    {
        public string Label => "unsupported inventory setup";
    }
}
