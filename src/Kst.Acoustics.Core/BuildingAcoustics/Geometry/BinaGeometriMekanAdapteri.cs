using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.BuildingAcoustics.Models;
using Kst.Acoustics.Core.BuildingAcoustics.Parsers;
using Kst.Acoustics.Core.Common.Geometry;
using CizimKontrolPaketi = Kst.Acoustics.Core.Bina.Services.CizimKontrolPaketi;

namespace Kst.Acoustics.Core.BuildingAcoustics.Geometry;

public sealed record M08ImportSonucu(
    int YeniKat, int GuncellenenKat, int KorunanEskiKat, List<string> Uyarilar)
{
    public int KorunanAtamaliMekan { get; init; }
    public int SilinenAtamaliMekan { get; init; }
    public int AtananAciklik { get; init; }
    public int EslesmeyenAciklik { get; init; }
}

/// <summary>
/// M50 → M08 köprüsü (4.1): BinaGeometri'yi BinaProje'nin Kat/Mekan modeline uygular
/// ve her güncellenen katta <see cref="OdaTespitServisi.KomsuluklariTespitEt"/> koşarak
/// bölmeleri yeniden üretir.
///
/// "Mekan akustik alanlara inceltilir": adapter yalnız GEOMETRİ alanlarını yazar
/// (Ad, Poligon, Alan, Yükseklik). Akustik alanlar (Sinif, KaynakDerecesi, AliciSinifi,
/// RT60, EmilimAlani, BagimsizBolumId, zemin/tavan atamaları) Id eşleşen mekanlarda
/// AYNEN korunur; bölme YapiElemani/Acikliklar aktarımını KomsuluklariTespitEt'in
/// geometrik durum-koruması yapar.
///
/// Id kararlılığı: Mekan.Id, BinaOda.Id'den deterministik üretilir (Guid ise doğrudan,
/// değilse MD5 tabanlı kararlı Guid) — geometri yeniden yüklendiğinde eşleşme bozulmaz.
/// M50 kat ve oda kimlikleri sıralama ve yeniden numaralandırma sırasında değişmez.
/// </summary>
public static class BinaGeometriMekanAdapteri
{
    public static M08ImportSonucu Uygula(BinaProje proje, BinaGeometri geo, string? dosyaYolu = null)
    {
        var uyarilar = new List<string>();
        int yeni = 0, guncellenen = 0, korunan = 0;
        int atananAciklik = 0, eslesmeyenAciklik = 0;
        EskiBaglantilariTamamla(proje);
        var eskiKatlar = proje.Katlar.ToList();
        var eskiOdalar = eskiKatlar.SelectMany(k => k.Mekanlar).ToDictionary(m => m.Id);
        var atamaliIdler = eskiOdalar.Values.Where(AkustikVerisiVar).Select(m => m.Id).ToHashSet();
        var aciklikMalzemeleri = eskiOdalar.Values.SelectMany(m => m.Bolmeler)
            .SelectMany(b => b.Acikliklar).Where(a => a.AciklikId != null && a.YapiElemani != null)
            .GroupBy(a => a.AciklikId!).ToDictionary(g => g.Key, g => g.First().YapiElemani!);

        // 4.3 — Bağlantı bilgisi: yol + revizyon damgası + gömülü kopya
        if (dosyaYolu is not null) proje.BinaGeometriYolu = dosyaYolu;
        proje.BinaGeometriRevizyon = geo.GeometriRevizyon;
        proje.BinaGeometriKopya = geo;

        var katKotlari = M50KatKotlari(geo);
        var kullanilanNolar = geo.Katlar.Select(k => k.KatNo).ToHashSet();
        var gelenOdaIdleri = geo.Katlar.SelectMany(k => k.Odalar).Select(o => OdaIdToGuid(o.Id)).ToHashSet();
        var aktarilanKatlar = new List<Kat>();
        var odaServisi = new OdaTespitServisi();

        foreach (var geoKat in geo.Katlar)
        {
            var hedef = eskiKatlar.FirstOrDefault(k => k.GeometriKatId == geoKat.Id)
                     ?? eskiKatlar.FirstOrDefault(k => k.GeometriKatId == null && k.KatNo == geoKat.KatNo);
            if (hedef is null)
            {
                hedef = new Kat { KatNo = geoKat.KatNo };
                yeni++;
            }
            else
            {
                guncellenen++;
            }

            eskiKatlar.Remove(hedef);
            aktarilanKatlar.Add(hedef);
            KatiGuncelle(hedef, geoKat, eskiOdalar, katKotlari[geoKat.Id]);

            // Bölme üretimi — komşuluklar geometriden yeniden tespit edilir;
            // önceki YapiElemani/Acikliklar geometrik yakınlıkla korunur.
            odaServisi.KomsuluklariTespitEt(hedef.Mekanlar);

            // 4.2 — Açıklıklar M50'den yeniden yerleştirilir; M08'in sahiplendiği
            // tek veri olan AciklikId → YapiElemani eşlemesi korunur.
            var adet = AcikliklariEsitle(hedef, geoKat, aciklikMalzemeleri);
            atananAciklik += adet;
            eslesmeyenAciklik += geoKat.Acikliklar.Count(a => !a.IptalEdildi) - adet;
        }

        foreach (var eski in eskiKatlar)
        {
            foreach (var tasinan in eski.Mekanlar.Where(m => gelenOdaIdleri.Contains(m.Id)).ToList())
                eski.Mekanlar.Remove(tasinan);
            if (!eski.Mekanlar.Any(AkustikVerisiVar)) continue;
            if (!kullanilanNolar.Add(eski.KatNo))
            {
                eski.KatNo = kullanilanNolar.Max() + 1;
                kullanilanNolar.Add(eski.KatNo);
            }
            aktarilanKatlar.Add(eski);
            korunan++;
            uyarilar.Add($"'{eski.Ad}' katı yeni geometride yok; akustik ataması taşıdığı için korundu.");
        }
        proje.Katlar = aktarilanKatlar;
        var mevcutIdler = aktarilanKatlar.SelectMany(k => k.Mekanlar).Select(m => m.Id).ToHashSet();
        if (eslesmeyenAciklik > 0)
            uyarilar.Add($"{eslesmeyenAciklik} açıklık bir duvarla eşleştirilemedi.");

        // 4.4 — Patlatma M50 modeline bağlanır: geometrideki düşey birleşimler
        // M08 modeline indirgenir. Merge kuralı: M50'dekiler eklenir/güncellenir
        // (Id eşleşmesi); M08'de yerel oluşturulmuş kayıtlara dokunulmaz.
        var gelenBirlesimIdleri = geo.DuseyBirlesimleri.Select(b => OdaIdToGuid(b.Id)).ToHashSet();
        proje.DuseyMekanBirlesimleri.RemoveAll(b => b.M50denGeldi && !gelenBirlesimIdleri.Contains(b.Id));
        var odaKatlari = aktarilanKatlar.SelectMany(k => k.Mekanlar.Select(m => (m.Id, k.KatNo)))
            .ToDictionary(x => x.Id, x => x.KatNo);
        foreach (var yerel in proje.DuseyMekanBirlesimleri.Where(b => !b.M50denGeldi))
            foreach (var uye in yerel.Uyeler)
                if (odaKatlari.TryGetValue(uye.MekanId, out var katNo)) uye.KatNo = katNo;
        foreach (var b in geo.DuseyBirlesimleri)
        {
            var id = OdaIdToGuid(b.Id);
            var hedefBirlesim = proje.DuseyMekanBirlesimleri.FirstOrDefault(x => x.Id == id);
            if (hedefBirlesim is null)
            {
                hedefBirlesim = new DuseyMekanBirlesimi { Id = id };
                proje.DuseyMekanBirlesimleri.Add(hedefBirlesim);
            }
            hedefBirlesim.AktifMi = b.AktifMi;
            hedefBirlesim.M50denGeldi = true;
            hedefBirlesim.UstKatNo = b.UstKatNo;
            hedefBirlesim.AltKatNo = b.AltKatNo;
            hedefBirlesim.Uyeler = b.Uyeler.Select(u => new DuseyMekanBirlesimUyesi
            {
                KatNo = u.KatNo,
                MekanId = OdaIdToGuid(u.OdaId),
                TavanAcik = u.TavanAcik,
                DosemeAcik = u.DosemeAcik
            }).ToList();
        }

        return new M08ImportSonucu(yeni, guncellenen, korunan, uyarilar)
        {
            KorunanAtamaliMekan = atamaliIdler.Count(mevcutIdler.Contains),
            SilinenAtamaliMekan = atamaliIdler.Count(id => !mevcutIdler.Contains(id)),
            AtananAciklik = atananAciklik, EslesmeyenAciklik = eslesmeyenAciklik
        };
    }

    public static bool AkustikVerisiVar(Mekan m) =>
        m.BagimsizBolumId != null || !string.IsNullOrWhiteSpace(m.KaynakDerecesi) || !string.IsNullOrWhiteSpace(m.AliciSinifi) ||
        (!string.IsNullOrWhiteSpace(m.KullanimTipi) && m.KullanimTipi != m.Ad) ||
        m.Sinif != Mekan.TureteMekanSinifi(m.KullanimTipi) || m.EmilimAlani > 0 || m.RT60 > 0 ||
        m.TesisatSurekliDb > 0 || m.TesisatKesikliDb > 0 || m.ZeminYapiElemani != null ||
        m.TavanYapiElemani != null || m.Bolmeler.Any(b => b.YapiElemani != null || b.Menfezler.Count > 0 ||
            b.Junctions.Count > 0 || b.Acikliklar.Any(a => a.YapiElemani != null));

    private static Dictionary<string, double> M50KatKotlari(BinaGeometri geo)
    {
        var kotlar = new Dictionary<string, double>();
        double z = 0;
        foreach (var kat in geo.Katlar.Reverse())
        {
            if (kat.TabanKotuM is { } kot && double.IsFinite(kot)) z = kot;
            kotlar.Add(kat.Id, z);
            z += kat.KatYuksekligiM;
        }
        return kotlar;
    }

    internal static void EskiBaglantilariTamamla(BinaProje proje)
    {
        if (proje.BinaGeometriKopya is not { } eski) return;
        var kotlar = M50KatKotlari(eski);
        foreach (var kat in proje.Katlar.Where(k => k.GeometriKatId == null))
        {
            var kaynak = eski.Katlar.FirstOrDefault(k => k.KatNo == kat.KatNo);
            if (kaynak == null) continue;
            kat.GeometriKatId = kaynak.Id;
            kat.TabanKotuM = kotlar[kaynak.Id];
            var odalar = kaynak.Odalar.ToDictionary(o => OdaIdToGuid(o.Id));
            foreach (var mekan in kat.Mekanlar)
                if (odalar.TryGetValue(mekan.Id, out var oda)) mekan.TabanKotuOverrideM = oda.TabanKotuOverrideM;
        }
        var m50Idleri = eski.DuseyBirlesimleri.Select(b => OdaIdToGuid(b.Id)).ToHashSet();
        foreach (var b in proje.DuseyMekanBirlesimleri)
            if (m50Idleri.Contains(b.Id)) b.M50denGeldi = true;
    }

    private static void KatiGuncelle(Kat hedef, BinaKat kaynak, Dictionary<Guid, Mekan> eskiler, double kot)
    {
        hedef.GeometriKatId = kaynak.Id;
        hedef.KatNo = kaynak.KatNo;
        hedef.TabanKotuM = kot;
        hedef.Ad = kaynak.Ad;
        hedef.KatYuksekligi = kaynak.KatYuksekligiM;
        hedef.DxfFilePath = kaynak.DxfFilePath;
        hedef.DxfGoster = kaynak.DxfGoster;
        hedef.BloklariGoster = kaynak.BloklariGoster;
        hedef.OriginOffset = new Point2D(kaynak.OriginOffset.X, kaynak.OriginOffset.Y);

        // DXF arka planı görüntü/snap için taşınır
        hedef.RawDxfSegments = kaynak.DxfSegmentler
            .Select(s => (s.A, s.B))
            .ToList();
        hedef.RawDxfArcs = kaynak.DxfArclar
            .Select(a => (a.Merkez, a.R, a.BasAciDeg, a.BitAciDeg))
            .ToList();

        // Mekanlar: kararlı Id eşleşmesiyle birleştir — akustik alanlar korunur.
        var yeniListe = new List<Mekan>();
        foreach (var oda in kaynak.Odalar)
        {
            var id = OdaIdToGuid(oda.Id);
            if (!eskiler.TryGetValue(id, out var mekan))
            {
                mekan = new Mekan
                {
                    Id = id,
                    KullanimTipi = oda.Ad // sınıf otomatik türetilsin
                };
            }

            // Yalnız geometri alanları güncellenir
            BolmeKoordinatlariniHizala(mekan, oda.Poligon);
            mekan.Ad = oda.Ad;
            mekan.Poligon = oda.Poligon.Select(p => new Point2D(p.X, p.Y)).ToList();
            mekan.IcSinirlar = oda.IcSinirlar.Select(h => h.ToList()).ToList();
            mekan.Alan = oda.AlanM2;
            mekan.Yukseklik = oda.YukseklikOverrideM ?? kaynak.KatYuksekligiM;
            mekan.TabanKotuOverrideM = oda.TabanKotuOverrideM;

            yeniListe.Add(mekan);
        }

        hedef.Mekanlar.Clear();
        foreach (var m in yeniListe) hedef.Mekanlar.Add(m);
    }

    // Kaydedilmiş M08 katı açılırken yerel orijin sıfırlanabilir. Eşleşen oda yalnız
    // ötelendiyse duvar atamalarını da yeni koordinat sisteminde topolojiye ver.
    private static void BolmeKoordinatlariniHizala(Mekan mekan, IReadOnlyList<Point2D> yeni)
    {
        if (yeni.Count == 0 || mekan.Poligon.Count != yeni.Count) return;
        var eski = mekan.Poligon;
        double dx = yeni[0].X - eski[0].X, dy = yeni[0].Y - eski[0].Y;
        if (Math.Abs(dx) < 1e-9 && Math.Abs(dy) < 1e-9) return;
        Point2D Otele(Point2D p) => new(p.X + dx, p.Y + dy);
        for (int i = 1; i < yeni.Count; i++)
            if (KareMesafe(Otele(eski[i]), yeni[i]) > 1e-10) return;
        foreach (var b in mekan.Bolmeler)
        {
            b.Baslangic = Otele(b.Baslangic);
            b.Bitis = Otele(b.Bitis);
            foreach (var a in b.Acikliklar)
            {
                a.Baslangic = Otele(a.Baslangic);
                a.Bitis = Otele(a.Bitis);
            }
        }
    }

    /// 4.2 — M50 açıklıklarını katın bölmelerine yerleştirir.
    /// Boyutlar (Genislik/Yukseklik/Esik) M50 geometrisinden okunur; M08'in
    /// sahiplendiği tek veri AciklikId → YapiElemani eşlemesidir ve yeniden
    /// uygulamada korunur. Elle eklenmiş (AciklikId'siz) açıklıklara dokunulmaz.
    private static int AcikliklariEsitle(Kat hedef, BinaKat kaynak, Dictionary<string, YapiElemani> atamalar)
    {
        var duvarlar = hedef.Mekanlar.SelectMany(m => m.Bolmeler).Where(b => b.HasGeometry).ToList();
        foreach (var b in duvarlar) b.Acikliklar.RemoveAll(a => a.GeometridenGelir);
        int eslesen = 0;
        // Önce asıl açıklığı işle. M50'nin karşı yüzde çizdiği yansıma, M08'in
        // aynı ortak bölmeye zaten aktardığı kapıyı ikinci kez delmemeli.
        var aktif = kaynak.Acikliklar.Where(a => !a.IptalEdildi)
            .OrderBy(CizimKontrolPaketi.Yansima);
        foreach (var a in aktif)
        {
            // Ortak bölme duvar eksenine taşınır (OdaTespitServisi: 0,80 m'ye kadar kalınlık → yüzden 0,40 m);
            // oda yüzüne çizilmiş açıklık kalın iç duvarda yalnız ikinci, komşulu bölmelerle sınırlı geçişte bulunur.
            var yuz = EnYakinDuvar(a, duvarlar, 0.20)
                   ?? EnYakinDuvar(a, duvarlar.Where(b => b.AliciMekan is not null), 0.45);
            if (yuz == null) continue;
            eslesen++;
            var yuzler = new List<Bolme> { yuz };
            if (yuz.AliciMekan is { } komsu)
            {
                // Aynı fiziksel açıklık, kalın duvarın karşı oda yüzünde de havayı geçirir.
                var karsi = EnYakinDuvar(a, komsu.Bolmeler.Where(b => b.AliciMekan == yuz.KaynakMekan), 1.0);
                if (karsi != null) yuzler.Add(karsi);
            }
            foreach (var hedefBolme in yuzler)
            {
                var bas = PoligonYardimci.SegmentProje(a.Bas, hedefBolme.Baslangic, hedefBolme.Bitis);
                var bit = PoligonYardimci.SegmentProje(a.Bit, hedefBolme.Baslangic, hedefBolme.Bitis);
                var orta = OrtaNokta(bas, bit);
                double yukseklik = a.YukseklikM > 0 ? a.YukseklikM
                    : BinaAciklik.VarsayilanYukseklik(a.Tip);
                var tip = a.Tip == BinaAciklikTipi.Kapi ? BolmeAcikligiTipi.Kapi : BolmeAcikligiTipi.Pencere;
                if (CizimKontrolPaketi.Yansima(a))
                {
                    var mevcut = hedefBolme.Acikliklar.FirstOrDefault(x => x.GeometridenGelir &&
                        x.Tip == tip && Math.Abs(x.Genislik-a.GenislikM) < .02 &&
                        Math.Abs(x.Yukseklik-yukseklik) < .02 &&
                        Math.Abs(x.EsikYuksekligiM-a.EsikYuksekligiM) < .02 &&
                        KareMesafe(OrtaNokta(x.Baslangic,x.Bitis),orta) < .02*.02);
                    if (mevcut != null)
                    {
                        mevcut.YapiElemani ??= atamalar.GetValueOrDefault(a.Id);
                        continue;
                    }
                }

                // Terfi: aynı konumda elle eklenmiş (AciklikId'siz) açıklık varsa
                // çift kayıt oluşturma — elle kaydı düşür, malzemesini devral.
                // (Eski M08 projesinin ilk round-trip'inde elle açıklıklar M50
                // kimliği kazanır; hesaplardaki açıklık alanı değişmemiş olur.)
                var elleEski = hedefBolme.Acikliklar.FirstOrDefault(x =>
                    !x.GeometridenGelir &&
                    KareMesafe(OrtaNokta(x.Baslangic, x.Bitis), orta) <= 0.10 * 0.10);
                YapiElemani? devralinan = null;
                if (elleEski is not null)
                {
                    devralinan = elleEski.YapiElemani;
                    hedefBolme.Acikliklar.Remove(elleEski);
                }

                hedefBolme.Acikliklar.Add(new BolmeAcikligi
                {
                    AciklikId = a.Id,
                    Tip = tip,
                    Baslangic = bas,
                    Bitis = bit,
                    Genislik = a.GenislikM,
                    Yukseklik = yukseklik,
                    EsikYuksekligiM = a.EsikYuksekligiM,
                    EsikYuksekligiBelirtildi = a.EsikYuksekligiBelirtildi,
                    YapiElemani = atamalar.GetValueOrDefault(a.Id) ?? devralinan
                });
            }
        }
        return eslesen;
    }

    private static Bolme? EnYakinDuvar(BinaAciklik a, IEnumerable<Bolme> adaylar, double tolerans)
    {
        var orta = OrtaNokta(a.Bas, a.Bit);
        double ax = a.Bit.X - a.Bas.X, ay = a.Bit.Y - a.Bas.Y;
        double boy = Math.Sqrt(ax * ax + ay * ay);
        if (boy <= 1e-6) return null;
        Bolme? secilen = null;
        double enYakin = double.PositiveInfinity;
        foreach (var b in adaylar)
        {
            double dx = b.Bitis.X - b.Baslangic.X, dy = b.Bitis.Y - b.Baslangic.Y;
            double uzunluk = Math.Sqrt(dx * dx + dy * dy);
            if (uzunluk <= 1e-6 || Math.Abs(ax * dy - ay * dx) > 0.15 * boy * uzunluk) continue;
            double merkez = ((orta.X - b.Baslangic.X) * dx + (orta.Y - b.Baslangic.Y) * dy) / uzunluk;
            if (merkez < 0 || merkez > uzunluk) continue;
            double mesafe = PoligonYardimci.SegmentMesafesi(orta, b.Baslangic, b.Bitis);
            if (mesafe > tolerans || mesafe >= enYakin) continue;
            secilen = b;
            enYakin = mesafe;
        }
        return secilen;
    }

    private static Point2D OrtaNokta(Point2D a, Point2D b) =>
        new((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5);

    private static double KareMesafe(Point2D a, Point2D b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return dx * dx + dy * dy;
    }

    /// BinaOda.Id (string) → kararlı Mekan Guid'i. Guid biçimindeyse doğrudan
    /// parse edilir; değilse MD5 özetinden deterministik Guid üretilir.
    public static Guid OdaIdToGuid(string odaId)
    {
        if (Guid.TryParse(odaId, out var g)) return g;
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(odaId));
        return new Guid(hash);
    }
}
