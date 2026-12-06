using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kst.Acoustics.Core.BuildingAcoustics.Calculation;
using Kst.Acoustics.Core.BuildingAcoustics.Models;

namespace Kst.Acoustics.App.BuildingAcoustics.ViewModels;

public static class DisSpektrumTaslagi
{
    public static bool MetniOku(string metin, out double[] bantlar, out string hata)
    {
        bantlar = [];
        var frekanslar = DisGurultuServisi.ExtendedThirdOctaveFreqler;
        var satirlar = metin.Trim().Replace("\r\n", "\n").Split('\n');
        string[] Degerler(string satir) => satir.Trim().Contains('\t')
            ? satir.TrimEnd('\r').Split('\t')
            : satir.Split([';', ' ', '\r'], StringSplitOptions.RemoveEmptyEntries);
        var tablo = satirlar.Select(Degerler).ToArray();
        var hucreler = tablo.SelectMany(s => s).ToArray();
        if (tablo.Length == frekanslar.Length && tablo.All(r => r.Length == 2))
        {
            if (!BasliklarDogru(tablo.Select(r => r[0])))
            {
                hata = "Frekans sütunu 50 Hz ile 3150 Hz arasında standart sırada olmalıdır.";
                return false;
            }
            hucreler = tablo.Select(r => r[1]).ToArray();
        }
        else if (tablo.Length == 2 && tablo.All(r => r.Length == frekanslar.Length))
        {
            if (!BasliklarDogru(tablo[0]))
            {
                hata = "Başlık satırındaki frekanslar beklenen bantlarla eşleşmiyor.";
                return false;
            }
            hucreler = tablo[1];
        }
        if (hucreler.Length != frekanslar.Length)
        {
            hata = $"19 bant gerekli. Girilen hücre sayısı {hucreler.Length}.";
            return false;
        }
        var sonuc = new double[frekanslar.Length];
        for (int i = 0; i < sonuc.Length; i++)
        {
            if (!double.TryParse(hucreler[i].Trim().Replace(',', '.'), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out sonuc[i]) || !double.IsFinite(sonuc[i]))
            {
                hata = $"{frekanslar[i]} Hz için geçerli bir dB değeri girin.";
                return false;
            }
        }
        bantlar = sonuc;
        hata = "";
        return true;

        bool BasliklarDogru(IEnumerable<string> basliklar) => basliklar.Select((baslik, i) =>
            string.Equals(baslik.Replace("Hz", "", StringComparison.OrdinalIgnoreCase).Trim(),
                frekanslar[i].ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)).All(ok => ok);
    }

    public static string DonemAdi(DisSpektrumDonemi donem) => donem switch
    {
        DisSpektrumDonemi.Gunduz => "Gündüz", DisSpektrumDonemi.Aksam => "Akşam",
        DisSpektrumDonemi.Gece => "Gece", DisSpektrumDonemi.GunduzAksam => "Gündüz ve akşam",
        DisSpektrumDonemi.TumGun => "24 saat", _ => "Lgag / Lden"
    };

    public static string Ozet(IReadOnlyList<double> bantlar, DisSpektrumAgirligi agirlik, DisSpektrumDonemi donem, double lgag)
    {
        var toplam = DisGurultuServisi.DisSpektrumToplamiDbA(bantlar, agirlik);
        if (!double.IsFinite(toplam)) return "19 bant girilmediğinde Lgag düzeyine göre varsayılan trafik spektrumu kullanılır.";
        var fark = donem == DisSpektrumDonemi.Lgag ? $" · Lgag farkı {toplam - lgag:+0.0;-0.0;0.0} dB" : "";
        return $"{DonemAdi(donem)} · {agirlik} ağırlıklı giriş · bant toplamı {toplam:F1} dBA{fark}";
    }
}

public partial class BinaProjesiViewModel
{
    public string DisSpektrumOzeti => DisSpektrumTaslagi.Ozet(Proje.DisGurultuThirdOctave,
        Proje.DisGurultuAgirligi, Proje.DisGurultuDonemi, Proje.DisGurultuDb);

    public void SpektrumUygula(IReadOnlyList<double> bantlar, SpektrumVeriKaynagi kaynak,
        DisSpektrumAgirligi agirlik, DisSpektrumDonemi donem)
    {
        if (ProjeKilitli || (bantlar.Count != 0 && !DisGurultuServisi.GecerliDisGurultuSpektrumu(bantlar))) return;
        if (bantlar.Count == 0)
        {
            kaynak = SpektrumVeriKaynagi.Varsayilan;
            agirlik = DisSpektrumAgirligi.A;
            donem = DisSpektrumDonemi.Lgag;
        }
        if (Proje.DisGurultuThirdOctave.SequenceEqual(bantlar) && Proje.DisGurultuSpektrumKaynagi == kaynak &&
            Proje.DisGurultuAgirligi == agirlik && Proje.DisGurultuDonemi == donem) return;
        Proje.DisGurultuThirdOctave = bantlar.ToList();
        Proje.DisGurultuSpektrumKaynagi = kaynak;
        Proje.DisGurultuAgirligi = agirlik;
        Proje.DisGurultuDonemi = donem;
        Kirlet();
        OnPropertyChanged(nameof(DisGurultuSpektrumMetni));
        OnPropertyChanged(nameof(SeciliDisGurultuSpektrumKaynagi));
        OnPropertyChanged(nameof(DisSpektrumOzeti));
        GuncelleDogrulamaUyarisi();
    }
}
