using System;
using System.Collections.Generic;
using System.Linq;
using Kst.Acoustics.Core.BuildingAcoustics.Models;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.BuildingAcoustics.Calculation;

public sealed record KatlarArasiDarbeYolu(
    Kat KaynakKat,
    Mekan KaynakMekan,
    Kat AliciKat,
    Mekan AliciMekan,
    YapiElemani Doseme,
    double OrtusenAlan);

public sealed class KatlarArasiDarbeYoluServisi
{
    /// P1 düzeltmesi (Faz 3) — eskiden yalnız en fazla örtüşen TEK alt mekanı döndürüyordu.
    /// Bir üst oda iki (veya daha fazla) alt odaya taşıyorsa (ör. koridor üstündeki büyük
    /// salon iki küçük alt odaya bölünmüşse) ikinci/üçüncü alıcı tamamen atlanıyordu.
    /// Artık eşik üstü kalan TÜM alt mekanlar dönüyor (en büyük örtüşme önce).
    public IReadOnlyList<KatlarArasiDarbeYolu> BulAltMekanlar(
        IReadOnlyList<Kat> katlar,
        Kat kaynakKat,
        Mekan kaynakMekan,
        double minimumOrtakAlanM2 = 0.5)
    {
        if (kaynakMekan.Sinif == MekanSinifi.HesapDisi ||
            kaynakMekan.ZeminYapiElemani?.Tip != YapiElemaniTipi.Doseme || kaynakMekan.Poligon.Count < 3)
            return Array.Empty<KatlarArasiDarbeYolu>();

        var aliciKat = KomsuKat(katlar, kaynakKat, asagi: true);

        if (aliciKat == null)
            return Array.Empty<KatlarArasiDarbeYolu>();

        var kaynakPoly = OffsetPoligon(kaynakMekan.Poligon, kaynakKat.OriginOffset);

        var sonuclar = new List<KatlarArasiDarbeYolu>();
        foreach (var aday in aliciKat.Mekanlar)
        {
            // Balkon/açık teras gibi Hesap Dışı alıcılar yönetmelik darbe
            // değerlendirmesine ve bina performans sınıfına katılmaz.
            if (aday.Sinif == MekanSinifi.HesapDisi || aday.Poligon.Count < 3)
                continue;

            var adayPoly = OffsetPoligon(aday.Poligon, aliciKat.OriginOffset);
            var alan = OrtusenAlan(kaynakPoly, adayPoly);
            if (alan >= minimumOrtakAlanM2)
            {
                sonuclar.Add(new KatlarArasiDarbeYolu(
                    kaynakKat, kaynakMekan, aliciKat, aday, kaynakMekan.ZeminYapiElemani, alan));
            }
        }

        return sonuclar.OrderByDescending(y => y.OrtusenAlan).ToList();
    }

    /// Geriye dönük uyum — yalnız en fazla örtüşen (varsa) tek alt mekanı döner.
    public KatlarArasiDarbeYolu? BulAltMekan(
        IReadOnlyList<Kat> katlar,
        Kat kaynakKat,
        Mekan kaynakMekan,
        double minimumOrtakAlanM2 = 0.5)
        => BulAltMekanlar(katlar, kaynakKat, kaynakMekan, minimumOrtakAlanM2).FirstOrDefault();

    internal static Kat? KomsuKat(IReadOnlyList<Kat> katlar, Kat kaynak, bool asagi)
    {
        // Eski ve henüz M50'ye bağlanmamış belgelerde KatNo aşağıdan yukarı artar.
        if (kaynak.TabanKotuM is not { } z)
            return katlar.Where(k => k.TabanKotuM == null && (asagi ? k.KatNo < kaynak.KatNo : k.KatNo > kaynak.KatNo))
                .OrderBy(k => Math.Abs((long)k.KatNo - kaynak.KatNo)).FirstOrDefault();
        return katlar.Where(k => k.TabanKotuM is { } h && (asagi ? h < z : h > z))
            .OrderBy(k => Math.Abs(k.TabanKotuM!.Value - z)).FirstOrDefault();
    }

    /// Darbe yolu için DETERMİNİSTİK sentetik bölme kimliği. Darbe değerlendirmesi geçici
    /// (mekan.Bolmeler'de yaşamayan) Bolme nesneleri üzerinden yapılır; "Rapora Dahil"
    /// filtresi ve rapor yeniden üretimi arasında aynı yolun aynı Id'yi alması için Id
    /// kaynak+alıcı mekan Guid'lerinden türetilir (rastgele Guid.NewGuid yerine).
    public static Guid DarbeYoluId(Guid kaynakMekanId, Guid aliciMekanId)
    {
        var a = kaynakMekanId.ToByteArray();
        var b = aliciMekanId.ToByteArray();
        var c = new byte[16];
        for (int i = 0; i < 16; i++)
            c[i] = (byte)(a[i] ^ b[(i + 7) % 16] ^ 0x5A);
        return new Guid(c);
    }

    /// Projedeki tüm katlar arası darbe yollarını bulup her biri için HESAPLANMIŞ
    /// (ApparentLnw/ApparentLnTw dolu) sentetik döşeme bölmesi üretir. ViewModel'in
    /// Hesapla() akışıyla aynı mantık — rapor servisleri projeden bağımsız olarak
    /// aynı darbe satırlarını üretebilsin diye Core'da paylaşılır. Aktif düşey
    /// birleşimle bağlı (patlatılmış) mekan çiftleri değerlendirilmez.
    public IReadOnlyList<Bolme> DegerlendirilmisDarbeBolmeleri(BinaProje proje)
    {
        var darbeServisi = new DarbeSesiHesapServisi();
        var sonuclar = new List<Bolme>();

        foreach (var yol in KapaliDosemeYollari(proje))
        {
            var bolme = DosemeBolmesi(yol, hava: false, ters: false);
            bolme.ApparentLnw = darbeServisi.HesaplaApparentLnw(bolme);
            bolme.ApparentLnTw = darbeServisi.HesaplaApparentLnTw(bolme);
            darbeServisi.HesaplaOktavApparentLn(bolme);
            sonuclar.Add(bolme);
        }
        return sonuclar;
    }

    /// Ara döşemede hava iki yönde geçer. Her yönün alıcı hacmi, sınıfı ve sonucu ayrıdır.
    public IReadOnlyList<Bolme> DegerlendirilmisHavaBolmeleri(BinaProje proje)
    {
        var hava = new HavaSesiHesapServisi();
        var sonuclar = new List<Bolme>();
        foreach (var yol in KapaliDosemeYollari(proje))
        foreach (bool ters in new[] { false, true })
        {
            var bolme = DosemeBolmesi(yol, hava: true, ters);
            hava.HesaplaUcuncuOktavApparentR(bolme);
            hava.HesaplaDntw(bolme);
            hava.HesaplaOktavApparentR(bolme);
            sonuclar.Add(bolme);
        }
        return sonuclar;
    }

    private IEnumerable<KatlarArasiDarbeYolu> KapaliDosemeYollari(BinaProje proje)
    {
        foreach (var kat in proje.Katlar)
        foreach (var mekan in kat.Mekanlar)
        foreach (var yol in BulAltMekanlar(proje.Katlar, kat, mekan))
            if (!DuseyMekanBirlesimServisi.AyniBirlesimdeAcik(proje,
                    yol.AliciKat.KatNo, yol.AliciMekan.Id, yol.KaynakKat.KatNo, yol.KaynakMekan.Id))
                yield return yol;
    }

    private static Bolme DosemeBolmesi(KatlarArasiDarbeYolu yol, bool hava, bool ters)
    {
        var kaynak = ters ? yol.AliciMekan : yol.KaynakMekan;
        var alici = ters ? yol.KaynakMekan : yol.AliciMekan;
        var id = DarbeYoluId(kaynak.Id, alici.Id);
        if (hava) id = DarbeYoluId(id, YatayHavaKimlikAlani);
        return new Bolme
        {
            Id = id, Ad = $"Döşeme ({kaynak.Ad} → {alici.Ad})", Alan = yol.OrtusenAlan,
            YapiElemani = yol.Doseme, KaynakMekan = kaynak, AliciMekan = alici,
            YatayHavaYolu = hava, YatayDosemeSahibi = yol.KaynakMekan,
            KaynakKatOfset = (ters ? yol.AliciKat : yol.KaynakKat).OriginOffset,
            AliciKatOfset = (ters ? yol.KaynakKat : yol.AliciKat).OriginOffset
        };
    }

    private static readonly Guid YatayHavaKimlikAlani = new("b312479f-73f5-4aad-88ef-846bb778c172");

    private static List<Point2D> OffsetPoligon(List<Point2D> poligon, Point2D offset) =>
        poligon.Select(p => new Point2D(p.X + offset.X, p.Y + offset.Y)).ToList();

    /// P1 düzeltmesi (Faz 3) — eskiden dikdörtgen bounding-box kesişimi kullanılıyordu; L, U,
    /// eğik veya konkav odalarda gerçekte çakışmayan mekanlar arasında yanlışlıkla darbe yolu
    /// üretilebiliyordu. Artık gerçek poligon kesişimi (Clipper2) kullanılıyor.
    private static double OrtusenAlan(IReadOnlyList<Point2D> a, IReadOnlyList<Point2D> b)
    {
        var kesisim = ClipperAdaptor.Kesisim(new[] { a }, new[] { b });
        return ClipperAdaptor.NetAlan(kesisim);
    }
}
