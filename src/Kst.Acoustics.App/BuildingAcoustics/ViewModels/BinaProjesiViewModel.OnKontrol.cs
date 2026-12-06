using System;
using System.Collections.Generic;
using System.Linq;
using Kst.Acoustics.Core.BuildingAcoustics.Models;

namespace Kst.Acoustics.App.BuildingAcoustics.ViewModels;

public enum KontrolHedefi
{
    Geometri, Islev, DisGurultu, Duvar, Aciklik, Doseme, Tavan,
    BagimsizBolum, Kullanim, Sinif, Emilim
}

public partial class BinaProjesiViewModel
{
    public event Action<AtamaBekleyenSatiri>? KontrolHedefiSecildi;

    public bool BagliGeometriVar => !string.IsNullOrWhiteSpace(Proje.BinaGeometriYolu);
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private bool _bagliGeometriGuncellemesiVar;
    public bool SeciliCepheMi => SeciliSonucSatiri?.CepheMi == true;
    public string SeciliCepheYalitimOzeti => SeciliSonucSatiri?.CepheYalitimOzeti ?? "";
    public string SeciliCepheIcGurultuOzeti => SeciliSonucSatiri?.CepheIcGurultuOzeti ?? "";
    public string OktavKaynakEtiketi => OktavBantGorunumleri.FirstOrDefault()?.Kaynak is { Length: > 0 } kaynak ? $"({kaynak})" : "";

    partial void OnProjeChanged(BinaProje value)
    {
        BagliGeometriGuncellemesiVar = false;
        OnPropertyChanged(nameof(BagliGeometriVar));
        OnPropertyChanged(nameof(DisSpektrumOzeti));
    }

    public void AciklikAtamasiniEsle(BolmeAcikligi aciklik)
    {
        if (ProjeKilitli || SeciliKat == null || string.IsNullOrWhiteSpace(aciklik.AciklikId)) return;
        foreach (var oda in SeciliKat.Mekanlar)
        {
            foreach (var es in oda.Bolmeler.SelectMany(b => b.Acikliklar)
                         .Where(a => a.AciklikId == aciklik.AciklikId && a.Tip == aciklik.Tip && a != aciklik))
            {
                es.YapiElemani = aciklik.YapiElemani;
                oda.BildirAtamaDurumu();
            }
        }
    }

    public void KontrolSatirinaGit(DogrulamaSatiri satir)
    {
        if (satir.Hedef != null) AtamaBekleyeneGit(satir.Hedef);
    }

    private void KontrolHedefleriniDoldur()
    {
        DogrulamaSatirlari.Clear();
        AtamaBekleyenler.Clear();
        var hedefler = new List<(string Aciklama, AtamaBekleyenSatiri Satir, bool Kritik)>();
        Kat? kat = null;
        Mekan? mekan = null;

        void Ekle(KontrolHedefi hedef, string tur, string mesaj, Bolme? bolme = null,
            BolmeAcikligi? aciklik = null, bool kritik = true, Mekan? hedefMekan = null)
        {
            var oda = hedefMekan ?? mekan;
            var eleman = bolme?.Ad;
            if (aciklik != null)
            {
                var sira = bolme!.Acikliklar.IndexOf(aciklik) + 1;
                eleman = $"{eleman} / {tur} {sira} ({aciklik.Genislik:0.##} × {aciklik.Yukseklik:0.##} m)";
            }
            var yer = string.Join(" / ", new[] { kat?.Ad, oda?.Ad, eleman }.Where(x => !string.IsNullOrWhiteSpace(x)));
            var satir = new AtamaBekleyenSatiri(kritik ? "!" : "≈", kritik ? "#E74C3C" : "#D09827",
                tur, kat?.KatNo ?? 0, oda, bolme, yer.Length > 0 ? yer : tur, mesaj)
                { Aciklik = aciklik, Hedef = hedef };
            hedefler.Add((mesaj, satir, kritik));
            if (oda != null) AtamaBekleyenler.Add(satir);
        }

        if (!Proje.Katlar.Any())
            Ekle(KontrolHedefi.Geometri, "Geometri", "Kat/geometri bulunmuyor");
        else if (!Proje.Katlar.SelectMany(k => k.Mekanlar).Any(m => !HesapDisiMekan(m)))
            Ekle(KontrolHedefi.Geometri, "Geometri", "Hesaba dahil mekan bulunmuyor");
        if (Proje.BinaIslevi == BinaIslevi.Tanimsiz)
            Ekle(KontrolHedefi.Islev, "Proje", "Bina işlevi seçilmemiş");
        bool disCepheVar = false;
        foreach (var k in Proje.Katlar)
        {
            kat = k;
            foreach (var m in k.Mekanlar.Where(m => !HesapDisiMekan(m)))
            {
                mekan = m;
                var bolmeler = m.Bolmeler.Where(b => !HesapDisiBolme(b)).ToList();
                if (bolmeler.Count == 0)
                    Ekle(KontrolHedefi.Geometri, "Geometri", "Duvar topolojisi bulunmayan mekan");
                if (m.Alan <= 0 || m.Yukseklik <= 0 || m.Hacim <= 0)
                    Ekle(KontrolHedefi.Geometri, "Geometri", "Alan/yükseklik/hacim bilgisi geçersiz mekan");
                if (m.ZeminYapiElemani?.Tip != YapiElemaniTipi.Doseme)
                    Ekle(KontrolHedefi.Doseme, "Döşeme", "Döşeme atanmamış mekan");
                if (m.TavanYapiElemani?.Tip != YapiElemaniTipi.Tavan)
                    Ekle(KontrolHedefi.Tavan, "Tavan", "Tavan atanmamış mekan");
                if (m.BagimsizBolumId == null)
                    Ekle(KontrolHedefi.BagimsizBolum, "Bağımsız bölüm", "Bağımsız bölüme atanmamış mekan");
                if (string.IsNullOrWhiteSpace(m.KullanimTipi))
                    Ekle(KontrolHedefi.Kullanim, "Kullanım", "Kullanım tipi belirsiz mekan");
                if (m.EmilimAlani <= 0)
                    Ekle(KontrolHedefi.Emilim, "Emilim", "Reverberasyon emilim verisi yerine varsayım kullanılan mekan", kritik: false);
                foreach (var b in bolmeler)
                {
                    if (b.YapiElemani == null)
                        Ekle(KontrolHedefi.Duvar, "Duvar", "Yapı elemanı atanmamış bölme", b);
                    else if (b.YapiElemani.Tip != YapiElemaniTipi.Duvar)
                        Ekle(KontrolHedefi.Duvar, "Duvar", "Duvara uyumsuz yapı elemanı atanmış", b);
                    foreach (var a in b.Acikliklar)
                    {
                        var pencere = a.Tip == BolmeAcikligiTipi.Pencere;
                        var tip = pencere ? YapiElemaniTipi.Pencere : YapiElemaniTipi.Kapi;
                        if (a.YapiElemani?.Tip != tip)
                            Ekle(KontrolHedefi.Aciklik, pencere ? "Pencere" : "Kapı",
                                a.YapiElemani == null ? "Malzemesi atanmamış kapı/pencere" : "Kapı/pencere tipine uyumsuz eleman atanmış", b, a);
                    }
                    var alici = b.IsDisCephe ? b.KaynakMekan : b.AliciMekan;
                    if (alici == null || (!b.IsDisCephe && b.KaynakMekan == null))
                        Ekle(KontrolHedefi.Geometri, "Geometri", "Kaynak/alıcı mekan bağlantısı eksik", b);
                    else if (!b.IsDisCephe && string.IsNullOrWhiteSpace(b.KaynakMekan!.KaynakDerecesi))
                        Ekle(KontrolHedefi.Sinif, "Kaynak sınıfı", "Kaynak/Alıcı sınıfı atanmamış", hedefMekan: b.KaynakMekan);
                    else if (string.IsNullOrWhiteSpace(alici.AliciSinifi))
                        Ekle(KontrolHedefi.Sinif, "Alıcı sınıfı", "Kaynak/Alıcı sınıfı atanmamış", hedefMekan: alici);
                    disCepheVar |= b.IsDisCephe;
                }
            }
        }
        kat = null;
        mekan = null;
        if (disCepheVar && !Proje.DisGurultuKullaniciTarafindanDogrulandi)
            Ekle(KontrolHedefi.DisGurultu, "Dış gürültü", $"Dış gürültü {Proje.DisGurultuDb:0.##} dBA; kullanıcı doğrulaması yok");
        foreach (var grup in hedefler.OrderByDescending(x => x.Kritik).GroupBy(x => x.Aciklama))
        {
            var ilk = grup.First();
            DogrulamaSatirlari.Add(new DogrulamaSatiri(ilk.Satir.Ikon, ilk.Satir.Renk, grup.Key, grup.Count(), ilk.Kritik)
                { Hedef = ilk.Satir });
        }
        OnPropertyChanged(nameof(AtamaBekleyenVarMi));
    }
}
