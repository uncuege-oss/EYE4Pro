using System.Globalization;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;

/// <summary>
/// m50 akıllı içe aktarma Faz 6 (plan §6 "fark = hata ölçüsü"): üretilen model ile kullanıcının düzeltip kaydettiği
/// model arasındaki fark. Her silinen/eklenen oda, değişen ad, taşınan/eklenen/silinen açıklık bir hata sayılır.
/// Eşleştirme önce kimlikle (aynı yüklemenin düzeltmesi kimlikleri korur), sonra geometriyle yapılır (yeniden üretilen
/// modelin kimlikleri yenidir). İptal edilmiş açıklık silinmiş sayılır; komşu yüz yansımaları sayılmaz.
/// </summary>
public sealed class BinaFarki
{
    public int SilinenKat { get; private set; }
    public int EklenenKat { get; private set; }
    public int SilinenOda { get; private set; }
    public int EklenenOda { get; private set; }
    public int AdiDegisenOda { get; private set; }
    public int SiniriDegisenOda { get; private set; }
    public int SilinenAciklik { get; private set; }
    public int EklenenAciklik { get; private set; }
    public int TasinanAciklik { get; private set; }
    public int TipiDegisenAciklik { get; private set; }
    /// Karşılaştırılan (düzeltilmiş modeldeki) oda ve açıklık sayısı; oran hesabı için.
    public int DuzeltilmisOda { get; private set; }
    public int DuzeltilmisAciklik { get; private set; }
    public List<string> Ayrinti { get; } = [];

    /// Kullanıcının yaptığı (ya da yapması gereken) düzeltme sayısı. Kat farkı içindeki oda/açıklıklar ayrıca sayılır.
    public int Toplam => SilinenKat + EklenenKat + SilinenOda + EklenenOda + AdiDegisenOda + SiniriDegisenOda +
                         SilinenAciklik + EklenenAciklik + TasinanAciklik + TipiDegisenAciklik;

    public string Ozet() =>
        $"fark {Toplam}: oda −{SilinenOda} +{EklenenOda}, ad {AdiDegisenOda}, sınır {SiniriDegisenOda}; " +
        $"açıklık −{SilinenAciklik} +{EklenenAciklik}, taşınan {TasinanAciklik}, tip {TipiDegisenAciklik}" +
        (SilinenKat + EklenenKat > 0 ? $"; kat −{SilinenKat} +{EklenenKat}" : "");

    private const double OdaEslesmeM = 0.5;
    private const double AciklikEslesmeM = 0.4;
    private const double TasimaEsigiM = 0.05;

    public static BinaFarki Hesapla(BinaGeometri uretilen, BinaGeometri duzeltilmis)
    {
        var f = new BinaFarki();
        var c = CultureInfo.GetCultureInfo("tr-TR");
        var kalanU = uretilen.Katlar.ToList();
        var ciftler = new List<(BinaKat U, BinaKat D)>();
        foreach (var d in duzeltilmis.Katlar)
        {
            var u = kalanU.FirstOrDefault(k => k.Id == d.Id)
                    ?? kalanU.FirstOrDefault(k => Ayni(k.Ad, d.Ad))
                    ?? kalanU.FirstOrDefault(k => k.TabanKotuM is { } a && d.TabanKotuM is { } b && Math.Abs(a - b) < 0.05);
            if (u is null) { f.EklenenKat++; f.Ayrinti.Add($"Kat eklendi: {d.Ad}"); f.SaySadeceDuzeltilmis(d); continue; }
            kalanU.Remove(u);
            ciftler.Add((u, d));
        }
        foreach (var u in kalanU) { f.SilinenKat++; f.Ayrinti.Add($"Kat silindi: {u.Ad}"); }
        foreach (var (u, d) in ciftler) f.KatFarki(u, d, c);
        return f;
    }

    private void SaySadeceDuzeltilmis(BinaKat d)
    {
        DuzeltilmisOda += d.Odalar.Count;
        DuzeltilmisAciklik += d.Acikliklar.Count(AkilliOlcum.Asil);
    }

    private void KatFarki(BinaKat u, BinaKat d, CultureInfo c)
    {
        SaySadeceDuzeltilmis(d);
        string kat = d.Ad;

        // Odalar
        var kalan = u.Odalar.ToList();
        var eslesen = new List<(BinaOda U, BinaOda D)>();
        var eslesmeyenD = new List<BinaOda>();
        foreach (var od in d.Odalar)
        {
            var ou = kalan.FirstOrDefault(o => o.Id == od.Id);
            if (ou is null) eslesmeyenD.Add(od);
            else { kalan.Remove(ou); eslesen.Add((ou, od)); }
        }
        foreach (var od in eslesmeyenD)
        {
            var ou = OdaBul(od, kalan);
            if (ou is null) { EklenenOda++; Ayrinti.Add($"{kat}: oda eklendi '{od.Ad}' ({od.AlanM2.ToString("0.#", c)} m²)"); continue; }
            kalan.Remove(ou);
            eslesen.Add((ou, od));
        }
        foreach (var ou in kalan) { SilinenOda++; Ayrinti.Add($"{kat}: oda silindi '{ou.Ad}' ({ou.AlanM2.ToString("0.#", c)} m²)"); }
        foreach (var (ou, od) in eslesen)
        {
            if (!Ayni(ou.Ad, od.Ad)) { AdiDegisenOda++; Ayrinti.Add($"{kat}: oda adı '{ou.Ad}' → '{od.Ad}'"); }
            double au = Alan(ou), ad = Alan(od);
            if (Math.Abs(au - ad) > Math.Max(0.05, ad * 0.01) || Uzaklik(Merkez(ou), Merkez(od)) > TasimaEsigiM)
            {
                SiniriDegisenOda++;
                Ayrinti.Add($"{kat}: '{od.Ad}' sınırı değişti ({au.ToString("0.#", c)} → {ad.ToString("0.#", c)} m²)");
            }
        }

        // Açıklıklar (iptal edilen silinmiş sayılır)
        var kalanA = u.Acikliklar.Where(AkilliOlcum.Asil).ToList();
        foreach (var dA in d.Acikliklar.Where(AkilliOlcum.Asil))
        {
            var uA = kalanA.FirstOrDefault(a => a.Id == dA.Id) ?? AciklikBul(dA, kalanA);
            if (uA is null) { EklenenAciklik++; Ayrinti.Add($"{kat}: {TipAdi(dA.Tip)} eklendi ({dA.GenislikM.ToString("0.00", c)} m)"); continue; }
            kalanA.Remove(uA);
            if (uA.Tip != dA.Tip) { TipiDegisenAciklik++; Ayrinti.Add($"{kat}: {TipAdi(uA.Tip)} → {TipAdi(dA.Tip)} ({uA.Kaynak ?? "kaynak yok"})"); }
            if (Uzaklik(Orta(uA), Orta(dA)) > TasimaEsigiM || Math.Abs(uA.GenislikM - dA.GenislikM) > TasimaEsigiM)
            {
                TasinanAciklik++;
                Ayrinti.Add($"{kat}: {TipAdi(dA.Tip)} taşındı/boyutu değişti ({Uzaklik(Orta(uA), Orta(dA)).ToString("0.00", c)} m, " +
                            $"{uA.GenislikM.ToString("0.00", c)} → {dA.GenislikM.ToString("0.00", c)} m)");
            }
        }
        foreach (var uA in kalanA) { SilinenAciklik++; Ayrinti.Add($"{kat}: {TipAdi(uA.Tip)} silindi ({uA.Kaynak ?? uA.GenislikM.ToString("0.00", c) + " m"})"); }
    }

    /// Geometrik eşleşme: merkezler karşılıklı olarak birbirinin poligonunda; yoksa en yakın merkez (≤0,5 m) ve benzer alan.
    private static BinaOda? OdaBul(BinaOda d, List<BinaOda> adaylar)
    {
        if (d.Poligon.Count < 3) return null;
        var md = Merkez(d);
        double ad = Alan(d);
        var karsilikli = adaylar.Where(u => u.Poligon.Count >= 3 && PoligonYardimci.IsPointInside(md, u.Poligon) && PoligonYardimci.IsPointInside(Merkez(u), d.Poligon))
            .OrderBy(u => Math.Abs(Math.Log(Math.Max(Alan(u), 1e-6) / Math.Max(ad, 1e-6)))).FirstOrDefault();
        if (karsilikli is not null) return karsilikli;
        return adaylar.Where(u => u.Poligon.Count >= 3 && Uzaklik(Merkez(u), md) <= OdaEslesmeM)
            .Where(u => Alan(u) / Math.Max(ad, 1e-6) is > 0.8 and < 1.25)
            .OrderBy(u => Uzaklik(Merkez(u), md)).FirstOrDefault();
    }

    private static BinaAciklik? AciklikBul(BinaAciklik d, List<BinaAciklik> adaylar)
    {
        var o = Orta(d);
        var yd = Yon(d);
        return adaylar.Where(a => Uzaklik(Orta(a), o) <= AciklikEslesmeM && Math.Abs(Capraz(Yon(a), yd)) < 0.2)
            .OrderBy(a => Uzaklik(Orta(a), o)).FirstOrDefault();
    }

    private static bool Ayni(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
    private static string TipAdi(BinaAciklikTipi t) => t == BinaAciklikTipi.Kapi ? "kapı" : "pencere";
    private static double Alan(BinaOda o) => o.Poligon.Count >= 3 ? Math.Abs(PoligonYardimci.Alan(o.Poligon)) : o.AlanM2;
    private static Point2D Merkez(BinaOda o) => o.Poligon.Count >= 3 ? PoligonYardimci.Centroid(o.Poligon) : new Point2D(0, 0);
    private static Point2D Orta(BinaAciklik a) => new((a.Bas.X + a.Bit.X) / 2, (a.Bas.Y + a.Bit.Y) / 2);
    private static double Uzaklik(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    private static (double X, double Y) Yon(BinaAciklik a)
    {
        double dx = a.Bit.X - a.Bas.X, dy = a.Bit.Y - a.Bas.Y, l = Math.Sqrt(dx * dx + dy * dy);
        return l < 1e-9 ? (1, 0) : (dx / l, dy / l);
    }
    private static double Capraz((double X, double Y) a, (double X, double Y) b) => a.X * b.Y - a.Y * b.X;
}
