namespace Kst.Acoustics.Core.BuildingAcoustics.Models;

public enum DisSpektrumDonemi { Lgag, Gunduz, Aksam, Gece, GunduzAksam, TumGun }
public enum DisSpektrumAgirligi { A, Z }

public record DisCepheSpektralSonuc(
    double[] Frekanslar,
    double[] DisSpektrum,
    double[] DntSpektrum,
    double[] IcSpektrum,
    double DnTATr,
    double D2mNt50,
    double IcToplam,
    string Kaynak)
{
    public string DusukFrekansKaynagi { get; init; } = "";
    public double CinlamaSuresiSn { get; init; }
    public bool IcGurultuKarariVerilebilir { get; init; }
    public string IcGurultuKosullari { get; init; } = "";
}
