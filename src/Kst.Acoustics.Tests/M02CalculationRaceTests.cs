using System.Collections.Concurrent;
using System.Diagnostics;
using Kst.Acoustics.App.ViewModels;
using Kst.Acoustics.Core.PanelDesign;
using Xunit;

namespace Kst.Acoustics.Tests;

public class M02CalculationRaceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompletedWorkerMustStillRespectCancellationAndNewerEdits(bool cancel)
    {
        // Hold UI continuations while the actual acoustic worker finishes.
        await Task.Run(() =>
        {
            var vm = new PanelDesignViewModel();
            vm.CancelCalculationCommand.Execute(null); // stop the initial debounce
            using var release = new ManualResetEventSlim();
            vm.Layers.Add(new LayerViewModel(new WaitingSheet(release), "Test sheet"));
            var originalContext = SynchronizationContext.Current;
            using var ui = new ManualContext();
            SynchronizationContext.SetSynchronizationContext(ui);
            try
            {
                var refresh = vm.RecalculateCommand.ExecuteAsync(null);
                release.Set();
                var publish = ui.Take();
                Assert.Empty(vm.PlotPoints);

                if (cancel) vm.CancelCalculationCommand.Execute(null);
                else vm.Layers[0].Thickness = 1;

                publish();
                ui.Finish(refresh);
                if (cancel)
                {
                    Assert.Empty(vm.PlotPoints);
                    Assert.False(vm.IsCalculating);
                    var retry = vm.RecalculateCommand.ExecuteAsync(null);
                    ui.Finish(retry);
                }

                var inputs = vm.Layers.Select(l => l.Model).ToArray();
                var expected = TmmCalculator.CalculateNormalAbsorption(inputs, 500);
                Assert.Equal(expected, Assert.Single(vm.PlotPoints, p => p.X == 500).Y, 10);
            }
            finally
            {
                vm.CancelCalculationCommand.Execute(null);
                release.Set();
                SynchronizationContext.SetSynchronizationContext(originalContext);
            }
        });
    }

    private sealed class WaitingSheet(ManualResetEventSlim release) : FabricLayer
    {
        public override TransferMatrix GetTransferMatrix(double frequency)
        {
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Calculation gate");
            return new(1, 0, 0, 1);
        }
    }

    private sealed class ManualContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<Action> _queue = new();
        public override void Post(SendOrPostCallback callback, object? state) => _queue.Add(() => callback(state));
        public Action Take() => _queue.TryTake(out var next, TimeSpan.FromSeconds(15)) ? next : throw new TimeoutException("UI continuation");
        public void Finish(Task task)
        {
            var deadline = Stopwatch.StartNew();
            while (!task.IsCompleted && deadline.Elapsed < TimeSpan.FromSeconds(15))
                if (_queue.TryTake(out var next, 20)) next();
            Assert.True(task.IsCompletedSuccessfully, $"Task status: {task.Status} {task.Exception}");
            while (_queue.TryTake(out var next)) next();
        }
        public void Dispose() => _queue.Dispose();
    }
}
