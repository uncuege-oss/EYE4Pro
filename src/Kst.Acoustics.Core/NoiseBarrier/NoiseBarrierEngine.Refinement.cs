using System.Globalization;

namespace Kst.Acoustics.Core.NoiseBarrier;

public enum NoiseBarrierLineConvergenceStatus
{
    NotRequired,
    Converged,
    AlreadyAtMinimumStep,
    ResolutionLimit,
    WorkLimit,
    NoComparableResults
}

public sealed record NoiseBarrierLineConvergence(
    NoiseBarrierLineConvergenceStatus Status, double MaximumSegmentLength,
    double? MaximumChangeDb = null, bool AvailabilityChanged = false);

public partial class NoiseBarrierEngine
{
    private const double MinimumRefinementSegmentLength = 0.5;
    private const double RefinementToleranceDb = 0.2;
    private const int MaximumAdditionalSegmentReceiverPairs = 1_500_000;

    private readonly record struct AcousticReading(double Before, double After, double InsertionLoss)
    {
        public static AcousticReading Unavailable => new(double.NaN, double.NaN, double.NaN);
        public bool IsAvailable => double.IsFinite(Before) && double.IsFinite(After) && double.IsFinite(InsertionLoss);
    }

    /// <summary>
    /// Compares 2 m, 1 m and 0.5 m line segmentation as needed on the active receivers and leaves the
    /// finest completed result in the project. Point-only cases use the same one-pass calculation as RunSimulation.
    /// </summary>
    public NoiseBarrierLineConvergence RunConvergedSimulation(CancellationToken cancellationToken = default)
    {
        double previousLength = DefaultSegmentLength;
        var emissions = RunSimulation(previousLength, cancellationToken);
        if (emissions is null || emissions.Sources.All(emission => !emission.Source.IsLineLike))
            return new(NoiseBarrierLineConvergenceStatus.NotRequired, previousLength);

        int receiverCount = _project.Receivers.Count(receiver => receiver.IsEnabled);
        if (receiverCount == 0)
            return new(NoiseBarrierLineConvergenceStatus.NotRequired, previousLength);

        if (emissions.Sources.All(emission => emission.Length <= MinimumRefinementSegmentLength))
            return new(NoiseBarrierLineConvergenceStatus.AlreadyAtMinimumStep, MinimumRefinementSegmentLength);

        long remainingWork = MaximumAdditionalSegmentReceiverPairs;
        double? maximumChange = null;
        bool availabilityChanged = false;
        var status = NoiseBarrierLineConvergenceStatus.ResolutionLimit;
        for (double length = DefaultSegmentLength / 2; length >= MinimumRefinementSegmentLength; length /= 2)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (emissions.Sources.All(emission => SegmentCount(emission, previousLength) == SegmentCount(emission, length)))
                continue;

            long segmentCount = emissions.Sources.Sum(emission => (long)SegmentCount(emission, length));
            if (segmentCount > remainingWork / receiverCount)
            {
                status = NoiseBarrierLineConvergenceStatus.WorkLimit;
                break;
            }

            remainingWork -= segmentCount * receiverCount;
            var previous = CaptureReadings(cancellationToken);
            RunSimulation(length, cancellationToken, emissions);
            previousLength = length;
            var comparison = CompareReadings(previous, cancellationToken);
            maximumChange = comparison.MaximumChangeDb;
            availabilityChanged |= comparison.AvailabilityChanged;

            bool allLinesChecked = length == MinimumRefinementSegmentLength ||
                emissions.Sources.All(emission => emission.Length <= MinimumRefinementSegmentLength || SegmentCount(emission, length) > 1);
            if (allLinesChecked && !comparison.AvailabilityChanged && maximumChange is <= RefinementToleranceDb)
            {
                status = NoiseBarrierLineConvergenceStatus.Converged;
                break;
            }
            if (!comparison.AvailabilityChanged && maximumChange is null)
                status = NoiseBarrierLineConvergenceStatus.NoComparableResults;
            else
                status = NoiseBarrierLineConvergenceStatus.ResolutionLimit;
        }

        cancellationToken.ThrowIfCancellationRequested();
        AddRefinementWarnings(status, previousLength, maximumChange, availabilityChanged);
        return new(status, previousLength, maximumChange, availabilityChanged);
    }

    private AcousticReading[] CaptureReadings(CancellationToken cancellationToken)
    {
        int readingsPerReceiver = OctaveBands.Count + 1;
        var readings = new AcousticReading[_project.Receivers.Count * readingsPerReceiver];
        for (int i = 0; i < _project.Receivers.Count; i++)
        {
            if ((i & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
            var receiver = _project.Receivers[i];
            int offset = i * readingsPerReceiver;
            for (int band = 0; band < readingsPerReceiver; band++)
                readings[offset + band] = ReadReceiver(receiver, band);
        }
        return readings;
    }

    private (double? MaximumChangeDb, bool AvailabilityChanged) CompareReadings(AcousticReading[] previous,
        CancellationToken cancellationToken)
    {
        int readingsPerReceiver = OctaveBands.Count + 1;
        double? maximumChange = null;
        bool availabilityChanged = false;
        for (int i = 0; i < _project.Receivers.Count; i++)
        {
            if ((i & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
            var receiver = _project.Receivers[i];
            int offset = i * readingsPerReceiver;
            for (int band = 0; band < readingsPerReceiver; band++)
            {
                var first = previous[offset + band];
                var second = ReadReceiver(receiver, band);
                if (first.IsAvailable != second.IsAvailable) availabilityChanged = true;
                if (!first.IsAvailable || !second.IsAvailable) continue;

                double bandChange = Math.Max(Math.Abs(first.Before - second.Before), Math.Abs(first.After - second.After));
                bandChange = Math.Max(bandChange, Math.Abs(first.InsertionLoss - second.InsertionLoss));
                maximumChange = Math.Max(maximumChange ?? 0, bandChange);
            }
        }
        return (maximumChange, availabilityChanged);
    }

    private static AcousticReading ReadReceiver(ReceiverPoint receiver, int band)
    {
        if (!receiver.HasResult) return AcousticReading.Unavailable;
        if (band == OctaveBands.Count)
            return new(receiver.TotalDbANoBarrier, receiver.TotalDbAWithBarrier, receiver.InsertionLoss);
        double frequency = OctaveBands[band];
        return receiver.LevelNoBarrier.TryGetValue(frequency, out double before) && receiver.LevelWithBarrier.TryGetValue(frequency, out double after)
            ? new(before, after, before - after) : AcousticReading.Unavailable;
    }

    private void AddRefinementWarnings(NoiseBarrierLineConvergenceStatus status, double length, double? maximumChange, bool availabilityChanged)
    {
        string step = length.ToString("0.#", CultureInfo.GetCultureInfo("tr-TR"));
        var warnings = _project.ValidationWarnings;
        if (availabilityChanged)
            warnings.Add("Çizgisel kaynak adımı değiştiğinde bazı alıcıların veya oktav bantlarının hesaplanabilirliği değişti. Sonuçlar en ince tamamlanan hesaba aittir.");
        switch (status)
        {
            case NoiseBarrierLineConvergenceStatus.WorkLimit:
                warnings.Add($"Çizgisel kaynaklarda ek hesap iş sınırı nedeniyle 0,2 dB yakınsaması doğrulanamadı. Tamamlanan en ince adım üst sınırı {step} m.");
                break;
            case NoiseBarrierLineConvergenceStatus.ResolutionLimit:
                string difference = maximumChange is { } change
                    ? $" Ortak sonuçlardaki en büyük değişim {change.ToString("0.00", CultureInfo.GetCultureInfo("tr-TR"))} dB."
                    : "";
                warnings.Add($"Çizgisel kaynaklarda {step} m adım sınırında 0,2 dB yakınsaması doğrulanamadı.{difference}");
                break;
            case NoiseBarrierLineConvergenceStatus.NoComparableResults:
                warnings.Add("Çizgisel kaynak yakınsaması için karşılaştırılabilir alıcı sonucu bulunamadı.");
                break;
        }
    }
}
