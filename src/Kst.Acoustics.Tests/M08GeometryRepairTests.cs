using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.BuildingAcoustics.Calculation;
using Kst.Acoustics.Core.BuildingAcoustics.Geometry;
using Kst.Acoustics.Core.BuildingAcoustics.Models;
using Kst.Acoustics.Core.BuildingAcoustics.Parsers;
using Kst.Acoustics.App.BuildingAcoustics.ViewModels;
using Kst.Acoustics.Core.Electric.BasitProjeCiz.Models;

namespace Kst.Acoustics.Tests;

public static class M08GeometryRepairTests
{
    public static void ViewportOpeningTypesAndLocalSillElevations()
    {
        using var vm = new BinaProjesiViewModel();
        var geo = IkiKat();
        var kat = geo.Katlar[0];
        kat.TabanKotuM = 3;
        kat.Odalar[0].TabanKotuOverrideM = 3.4;
        var pencere = Aciklik("P", 2, 4, 3, 4);
        pencere.EsikYuksekligiM = 1.1;
        var kapi = Aciklik("K", 2, 0, 3, 0);
        kapi.Tip = BinaAciklikTipi.Kapi;
        kat.Acikliklar.AddRange([pencere, kapi]);
        BinaGeometriMekanAdapteri.Uygula(vm.Proje, geo);
        foreach (var k in vm.Proje.Katlar) vm.Katlar.Add(k);
        vm.ZorlaCizimYenile();
        var gorunen = vm.RenderAcikliklar ?? throw new InvalidOperationException("Açıklık önizlemesi boş.");
        var p = gorunen.Single(a => a.Tip == BpcAciklikTipi.Pencere);
        var d = gorunen.Single(a => a.Tip == BpcAciklikTipi.Kapı);
        if (Math.Abs(p.Bas.Z - 4.5) > 1e-9 || Math.Abs(p.Bit.Z - 4.5) > 1e-9 || Math.Abs(d.Bas.Z - 3.4) > 1e-9)
            throw new InvalidOperationException("Kapı ve pencere çizgileri yerel oda kotu + eşik yüksekliğinde olmalı.");
        vm.SeciliBolmePaneli = vm.Proje.Katlar[0].Mekanlar[0].Bolmeler.Single(b => b.Acikliklar.Any(a => a.AciklikId == "P"));
        vm.SeciliAciklikPaneli = vm.SeciliBolmePaneli.Acikliklar.Single();
        if (vm.SeciliAciklikSegment?.Bas != p.Bas || vm.SeciliAciklikSegment?.Bit != p.Bit)
            throw new InvalidOperationException("Seçim çizgisi önizlemedeki açıklık çizgisiyle çakışmalı.");
    }

    public static void OpeningsOnEveryEdgeAndBothSharedFaces()
    {
        var geo = new BinaGeometri();
        var kat = new BinaKat { KatNo = 1, KatYuksekligiM = 3 };
        kat.Odalar.Add(Oda("Oda A", 0, 5));
        kat.Odalar.Add(Oda("Oda B", 5, 10));
        kat.Acikliklar.AddRange([
            Aciklik("alt", 2, 0, 3, 0), Aciklik("üst", 2, 4, 3, 4),
            Aciklik("sol", 0, 1, 0, 2), Aciklik("sağ", 10, 1, 10, 2),
            Aciklik("ortak", 5, 1, 5, 2), Aciklik("uzak", 18, 1, 18, 2)]);
        geo.Katlar.Add(kat);
        var p = new BinaProje();
        var sonuc = BinaGeometriMekanAdapteri.Uygula(p, geo);
        var duvarlar = p.Katlar[0].Mekanlar.SelectMany(m => m.Bolmeler).ToList();
        var ortak = duvarlar.Where(b => b.Acikliklar.Any(a => a.AciklikId == "ortak")).ToList();
        if (sonuc.AtananAciklik != 5 || sonuc.EslesmeyenAciklik != 1 ||
            duvarlar.Sum(b => b.Acikliklar.Count) != 6 || ortak.Count != 2 ||
            ortak[0].AliciMekan != ortak[1].KaynakMekan)
            throw new InvalidOperationException("Dört dış kenar ve ortak duvarın iki yüzü eşleşmeliydi.");
        var malzeme = new YapiElemani { Ad = "PVC", Tip = YapiElemaniTipi.Pencere, Rw = 34 };
        ortak[0].Acikliklar.Single().YapiElemani = malzeme;
        BinaGeometriMekanAdapteri.Uygula(p, geo);
        var kopyalar = p.Katlar[0].Mekanlar.SelectMany(m => m.Bolmeler)
            .SelectMany(b => b.Acikliklar).Where(a => a.AciklikId == "ortak").ToList();
        if (kopyalar.Count != 2 || kopyalar.Any(a => a.YapiElemani != malzeme))
            throw new InvalidOperationException("Ortak pencere malzemesi her iki yönde korunmalı.");
    }

    public static void FloorReorderPreservesAssignmentsAndRemovedSourceJoins()
    {
        var geo = IkiKat();
        var p = new BinaProje();
        var ustKat = geo.Katlar[0];
        var altKat = geo.Katlar[1];
        var m50Birlesim = new BinaDuseyBirlesim
        {
            UstKatNo = 1, AltKatNo = 2,
            Uyeler = [
                new() { KatNo = 1, OdaId = ustKat.Odalar[0].Id, DosemeAcik = true, TavanAcik = false },
                new() { KatNo = 2, OdaId = altKat.Odalar[0].Id, TavanAcik = true, DosemeAcik = false }]
        };
        geo.DuseyBirlesimleri.Add(m50Birlesim);
        BinaGeometriMekanAdapteri.Uygula(p, geo);
        var ust = p.Katlar[0].Mekanlar[0];
        ust.EmilimAlani = 18;
        ust.TesisatSurekliDb = 32;
        ust.BagimsizBolumId = Guid.NewGuid();
        ust.Bolmeler[0].YapiElemani = new YapiElemani { Ad = "Duvar", Rw = 50 };
        var duvarId = ust.Bolmeler[0].Id;
        var yerel = new DuseyMekanBirlesimi { AktifMi = false };
        p.DuseyMekanBirlesimleri.Add(yerel);
        // Önceki şemada kat kimliği ve birleşimin sahiplik alanı hiç yazılmıyordu.
        foreach (var kat in p.Katlar) { kat.GeometriKatId = null; kat.TabanKotuM = null; }
        p.DuseyMekanBirlesimleri[0].M50denGeldi = false;
        BinaProjeMigrator.Normalize(p);
        geo.DuseyBirlesimleri.Clear();
        geo.Katlar.Move(0, 1);
        geo.Katlar[0].KatNo = 1; geo.Katlar[1].KatNo = 2;
        var sonuc = BinaGeometriMekanAdapteri.Uygula(p, geo);
        var tasinan = p.Katlar.Single(k => k.GeometriKatId == ustKat.Id).Mekanlar.Single();
        if (tasinan.Id != ust.Id || tasinan.EmilimAlani != 18 || tasinan.TesisatSurekliDb != 32 ||
            tasinan.BagimsizBolumId == null || !tasinan.Bolmeler.Any(b => b.Id == duvarId && b.YapiElemani?.Rw == 50) ||
            sonuc.KorunanAtamaliMekan != 1 || sonuc.SilinenAtamaliMekan != 0)
            throw new InvalidOperationException("Yeniden sıralanan katın oda ve duvar atamaları korunmalı.");
        if (!p.DuseyMekanBirlesimleri.SequenceEqual([yerel]))
            throw new InvalidOperationException("M50'de silinen birleşim kalkmalı, M08 yerel kaydı korunmalı.");

    }

    public static void PhysicalStoreyDirectionAndBothAirbornePaths()
    {
        var geo = IkiKat();
        var p = new BinaProje();
        BinaGeometriMekanAdapteri.Uygula(p, geo);
        var ust = p.Katlar[0].Mekanlar.Single();
        var alt = p.Katlar[1].Mekanlar.Single();
        ust.ZeminYapiElemani = new YapiElemani { Ad = "Üst döşeme", Tip = YapiElemaniTipi.Doseme, Rw = 52, Lnw = 68 };
        alt.ZeminYapiElemani = new YapiElemani { Ad = "Alt döşeme", Tip = YapiElemaniTipi.Doseme, Rw = 29, Lnw = 48 };
        var servis = new KatlarArasiDarbeYoluServisi();
        var darbe = servis.DegerlendirilmisDarbeBolmeleri(p).Single();
        var hava = servis.DegerlendirilmisHavaBolmeleri(p);
        if (darbe.KaynakMekan != ust || darbe.AliciMekan != alt || darbe.YapiElemani?.Lnw != 68 ||
            !darbe.DarbeYolu || hava.Count != 2 || hava.Select(b => b.AliciMekan).Distinct().Count() != 2 ||
            hava.Any(b => b.DarbeYolu || b.YapiElemani != ust.ZeminYapiElemani || b.Alan != 20 ||
                b.YatayDosemeSahibi != ust || b.Dntw <= 0 || b.OktavHavaSesiSonucu == null) ||
            hava.Append(darbe).Select(b => b.Id).Distinct().Count() != 3)
            throw new InvalidOperationException("M50 üst katının döşemesi 1 darbe ve 2 yönlü hava yolu üretmeli.");

        geo.DuseyBirlesimleri.Add(new BinaDuseyBirlesim
        {
            AltKatNo = 2, UstKatNo = 1,
            Uyeler = [
                new() { KatNo = 2, OdaId = alt.Id.ToString(), TavanAcik = true, DosemeAcik = false },
                new() { KatNo = 1, OdaId = ust.Id.ToString(), DosemeAcik = true, TavanAcik = false }]
        });
        BinaGeometriMekanAdapteri.Uygula(p, geo);
        if (servis.DegerlendirilmisHavaBolmeleri(p).Count != 0 || servis.DegerlendirilmisDarbeBolmeleri(p).Count != 0)
            throw new InvalidOperationException("Açık birleşimde fiziksel ayırıcı için sonuç üretilmemeli.");
        geo.DuseyBirlesimleri.Clear();
        BinaGeometriMekanAdapteri.Uygula(p, geo);
        if (servis.DegerlendirilmisHavaBolmeleri(p).Count != 2 || servis.DegerlendirilmisDarbeBolmeleri(p).Count != 1)
            throw new InvalidOperationException("Kapanan ara döşemenin üç değerlendirmesi yeniden oluşmalı.");

        geo.Katlar[0].TabanKotuM = -2; geo.Katlar[1].TabanKotuM = 1;
        BinaGeometriMekanAdapteri.Uygula(p, geo);
        if (servis.DegerlendirilmisDarbeBolmeleri(p).Single().KaynakMekan != alt)
            throw new InvalidOperationException("Açıkça verilen fiziksel kat kotu öncelikli olmalı.");
        // Bağlantısız eski projelerin kat numarası aşağıdan yukarı artar.
        foreach (var kat in p.Katlar) kat.TabanKotuM = null;
        if (servis.DegerlendirilmisDarbeBolmeleri(p).Single().KaynakMekan != alt)
            throw new InvalidOperationException("Eski M08 kat sırası korunmalı.");
    }

    private static BinaGeometri IkiKat()
    {
        var geo = new BinaGeometri();
        foreach (var ad in new[] { "Üst", "Alt" })
        {
            var kat = new BinaKat { Ad = ad, KatNo = geo.Katlar.Count + 1, KatYuksekligiM = 3 };
            kat.Odalar.Add(Oda(ad, 0, 5));
            geo.Katlar.Add(kat);
        }
        return geo;
    }

    private static BinaOda Oda(string ad, double x0, double x1) => new()
    {
        Ad = ad, AlanM2 = 4 * (x1 - x0),
        Poligon = [new(x0, 0), new(x1, 0), new(x1, 4), new(x0, 4)]
    };

    private static BinaAciklik Aciklik(string id, double x0, double y0, double x1, double y1) => new()
    {
        Id = id, Bas = new(x0, y0), Bit = new(x1, y1),
        GenislikM = 1, YukseklikM = 1.4, Tip = BinaAciklikTipi.Pencere
    };
}
