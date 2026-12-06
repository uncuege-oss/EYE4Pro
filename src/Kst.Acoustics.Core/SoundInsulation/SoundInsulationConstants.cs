using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Kst.Acoustics.Core.SoundInsulation;

public static class SoundInsulationConstants
{
    /// <summary>
    /// Standard 1/3 octave band center frequencies for sound insulation calculations (50 Hz - 5000 Hz).
    /// </summary>
    public static readonly ReadOnlyCollection<int> ThirdOctaveBands = new(new[]
    {
        50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1000, 1250, 1600, 2000, 2500, 3150, 4000, 5000
    });

    /// <summary>IEC 61260-1, base-ten band limits. Rounded display labels never set integration limits.</summary>
    public static (double Lower, double Upper) ThirdOctaveEdges(int nominalHz)
    {
        if (nominalHz <= 0) throw new ArgumentOutOfRangeException(nameof(nominalHz));
        int index = (int)Math.Round(10 * Math.Log10(nominalHz / 1000d));
        return (1000 * Math.Pow(10, (index - 0.5) / 10), 1000 * Math.Pow(10, (index + 0.5) / 10));
    }

    /// <summary>
    /// Standard octave band center frequencies.
    /// </summary>
    public static readonly ReadOnlyCollection<int> OctaveBands = new(new[]
    {
        63, 125, 250, 500, 1000, 2000, 4000
    });
}
