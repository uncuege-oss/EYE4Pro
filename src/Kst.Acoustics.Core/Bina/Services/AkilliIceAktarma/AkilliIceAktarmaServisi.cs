using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Common;
using Kst.Acoustics.Core.Common.Geometry;
using netDxf;

namespace Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;

public enum AkilliAdim { Donusturme, Ozet, Yorum, Model, Kontrol, GuvenlikAgi, Bitti }

public sealed record AkilliIlerleme(AkilliAdim Adim, string Mesaj);

public sealed class AkilliIceAktarmaSecenekleri
{
    /// Null ise yalnız önbellekteki yorum kullanılabilir; yoksa hata.
    public IYapayZekaSaglayicisi? Saglayici { get; init; }
    /// Önbellekteki yorum ve kontrol cevabı varsa çağrı yapılmaz.
    public bool OnbellegiKullan { get; init; } = true;
    public bool KontrolYap { get; init; } = true;
    public string Effort { get; init; } = "medium";
    public int YorumMaksCikis { get; init; } = 32000;
    public int KontrolMaksCikis { get; init; } = 16000;
    /// Faz 6 test koşucusu: kayıtlı (arşivdeki) yorum ve kontrol cevabı; verilirse önbellek ve çağrı yerine bunlar kullanılır.
    public string? KayitliYorum { get; init; }
    public string? KayitliKontrol { get; init; }
    /// Kayıtlı kontrol cevabının üretildiği kontrol paketi metni; verilirse ve bugünkü paket farklıysa kodlar eşlenir (KontrolKodEsleme).
    public string? KayitliKontrolPaketi { get; init; }
    /// Faz 6: verilirse yükleme arşive yazılır (plan §6).
    public AkilliArsiv? Arsiv { get; init; }
}

/// Yapılan (ya da önbellekten karşılanan) bir yapay zekâ çağrısının kaydı.
public sealed record AkilliCagriKaydi(string Asama, string Kaynak, string Model, long Giris, long Cikis, double Tutar, TimeSpan Sure, bool Onbellek);

public enum KontrolOgesiTuru { Uyari, KontrolMaddesi, Uygulandi, Reddedildi }

/// M50 kontrol listesindeki bir satır; tıklanınca katı seçip hedefi vurgulamak için model nesnelerine bağlıdır.
public sealed record AkilliKontrolOgesi(
    string BinaAdi, BinaKat Kat, KontrolOgesiTuru Tur, string Metin, BinaOda? Oda = null, BinaAciklik? Aciklik = null, Point2D? Konum = null)
{
    /// Faz 6: kullanıcı M50'de "Bakıldı" işaretledi. Kat notunda "[bakıldı] " önekiyle saklanır.
    public bool Bakildi { get; set; }
    public string NotMetni => (Bakildi ? BakildiOneki : "") + AkilliIceAktarmaServisi.OgeEtiketi(Tur) + ": " + Metin;
    public const string BakildiOneki = "[bakıldı] ";
}

public sealed record AkilliIceAktarmaSonucu(
    List<MotorBinasi> Binalar, List<AkilliKontrolOgesi> KontrolListesi, List<AkilliCagriKaydi> Cagrilar,
    List<string> Notlar, string? KontrolOzeti)
{
    public double ToplamTutar => Cagrilar.Where(c => !c.Onbellek).Sum(c => c.Tutar);
    /// Faz 6: kontrol sonrası modelin ölçütleri ve arşiv klasörü (arşive yazılmadıysa null).
    public AkilliOlcutler? Olcutler { get; init; }
    public string? ArsivKlasoru { get; init; }
    /// KONTROL çağrısına giden (ya da gidecek) paket metni; kontrol cevabının kodları buna bağlıdır.
    public string? PaketMetni { get; init; }
}

public sealed class AkilliIceAktarmaHatasi(string mesaj) : Exception(mesaj);

/// Ücretsiz ilk aşamanın çıktısı: dönüştürülmüş çizim, özet, önbellek durumu, tahmini çağrı büyüklüğü.
public sealed class AkilliIceAktarmaHazirligi
{
    public required string KaynakYolu { get; init; }
    public required string CizimOzeti { get; init; }
    public required DxfDocument Dxf { get; init; }
    public required string OzetJson { get; init; }
    public string? OnbellekYorumu { get; init; }
    public string? OnbellekKaynagi { get; init; }
    /// Kayıtlı yorum için kayıtlı KONTROL cevabı da var mı (varsa kontrol de ücretsizdir).
    public bool OnbellekKontrolu { get; init; }
    public TimeSpan Sure { get; init; }

    /// Faz 2 ölçümü: karakter/1,5 ≈ token (Claude; ChatGPT ve Gemini için kaba).
    public double YorumGirisTahmini => (CizimYorumuSozlesmesi.Talimat.Length + CizimYorumuSozlesmesi.Sema.Length +
                                        CizimYorumuSozlesmesi.KullaniciMesaji(OzetJson).Length) / 1.5;
    /// Faz 4 ölçümü (Yeşilova, 8 kat): ≈24–30 bin token. Kat sayısı bilinmeden üst tahmin.
    public const double KontrolGirisTahmini = 30000;

    /// Seçili sağlayıcıyla en kötü durum tutarı (çıkış üst sınırları dahil).
    public double EnFazlaTutar(IYapayZekaSaglayicisi s, AkilliIceAktarmaSecenekleri o)
    {
        bool yorumGerekli = !(o.OnbellegiKullan && OnbellekYorumu is not null);
        double t = 0;
        if (yorumGerekli) t += YapayZekaFiyat.Tutar(s, (long)YorumGirisTahmini, o.YorumMaksCikis);
        if (o.KontrolYap && !(o.OnbellegiKullan && OnbellekYorumu is not null && OnbellekKontrolu)) t += YapayZekaFiyat.Tutar(s, (long)KontrolGirisTahmini, o.KontrolMaksCikis);
        return t;
    }
}

/// <summary>
/// m50 akıllı içe aktarma Faz 5: DWG → bina geometrisi hattı (plan §3–§4). İki aşamalı:
/// <see cref="HazirlaAsync"/> ücretsizdir (dönüştürme + özet + önbellek); arayüz tutarı gösterip onay aldıktan sonra
/// <see cref="CalistirAsync"/> YORUM, model kurulumu, KONTROL ve güvenlik ağını çalıştırır.
/// </summary>
public static class AkilliIceAktarmaServisi
{
    public static async Task<AkilliIceAktarmaHazirligi> HazirlaAsync(string yol, YorumOnbellegi? onbellek = null,
        IProgress<AkilliIlerleme>? ilerleme = null, CancellationToken iptal = default)
    {
        var sure = Stopwatch.StartNew();
        ilerleme?.Report(new(AkilliAdim.Donusturme, "Çizim dönüştürülüyor…"));
        string cizim = await Task.Run(() => YorumOnbellegi.DosyaOzeti(yol), iptal);
        DxfDocument dxf;
        using (var cad = await MimariCadDosyasi.AcAsync(yol, iptal))
            dxf = await Task.Run(() => DxfKatPlaniParser.GeometriBelgesiniOku(cad.DxfYolu), iptal);
        iptal.ThrowIfCancellationRequested();

        ilerleme?.Report(new(AkilliAdim.Ozet, "Çizim özeti çıkarılıyor…"));
        string ozetJson = await Task.Run(() => CizimOzetiServisi.Json(CizimOzetiServisi.Olustur(dxf)), iptal);
        string? kayitli = onbellek?.YorumOku(cizim);
        if (kayitli is not null && !Gecerli(kayitli, ozetJson))
        {
            onbellek!.YorumSil(cizim);
            kayitli = null;
        }
        return new AkilliIceAktarmaHazirligi
        {
            KaynakYolu = yol, CizimOzeti = cizim, Dxf = dxf, OzetJson = ozetJson,
            OnbellekYorumu = kayitli, OnbellekKaynagi = kayitli is null ? null : onbellek!.YorumKaynagi(cizim),
            OnbellekKontrolu = kayitli is not null && onbellek!.KontrolOku(cizim, kayitli) is not null, Sure = sure.Elapsed,
        };
    }

    private static bool Gecerli(string yorumJson, string ozetJson)
    {
        try { return CizimYorumuDogrulayici.Denetle(CizimYorumuSozlesmesi.Oku(yorumJson), ozetJson).Gecerli; }
        catch (JsonException) { return false; }
    }

    public static async Task<AkilliIceAktarmaSonucu> CalistirAsync(AkilliIceAktarmaHazirligi h, AkilliIceAktarmaSecenekleri o,
        YorumOnbellegi? onbellek = null, IProgress<AkilliIlerleme>? ilerleme = null, CancellationToken iptal = default)
    {
        var cagrilar = new List<AkilliCagriKaydi>();
        var notlar = new List<string>();
        var s = o.Saglayici;
        var sure = Stopwatch.StartNew();
        string yorumKaynagi;

        // 1. YORUM
        string yorumJson;
        if (o.KayitliYorum is not null)
        {
            yorumJson = o.KayitliYorum;
            yorumKaynagi = "arşiv";
            cagrilar.Add(new("YORUM", "arşiv", "", 0, 0, 0, TimeSpan.Zero, true));
        }
        else if (o.OnbellegiKullan && h.OnbellekYorumu is not null)
        {
            yorumJson = h.OnbellekYorumu;
            yorumKaynagi = h.OnbellekKaynagi ?? "önbellek";
            cagrilar.Add(new("YORUM", h.OnbellekKaynagi ?? "önbellek", "", 0, 0, 0, TimeSpan.Zero, true));
        }
        else
        {
            if (s is null) throw new AkilliIceAktarmaHatasi("Yapay zekâ sağlayıcısı seçilmedi ve bu çizim için kayıtlı yorum yok.");
            ilerleme?.Report(new(AkilliAdim.Yorum, $"Yapay zekâ çizimi yorumluyor ({s.Ad})…"));
            var c = await s.CagirAsync(new YapayZekaIstegi(CizimYorumuSozlesmesi.Talimat, CizimYorumuSozlesmesi.Sema, "cizim_yorumu",
                CizimYorumuSozlesmesi.KullaniciMesaji(h.OzetJson), [], o.Effort, o.YorumMaksCikis), iptal);
            cagrilar.Add(Kayit("YORUM", s, c));
            if (!c.Tamam)
                throw new AkilliIceAktarmaHatasi(c.Reddedildi ? "Yapay zekâ isteği reddetti; yorum üretilmedi."
                    : $"Yorum çağrısı tamamlanmadı ({c.Durma}). Çıkış sınırı yetmemiş olabilir.");
            yorumJson = c.Metin;
            yorumKaynagi = $"{s.Ad} · {c.Model} · {TalimatSurumu.Yorum} · {DateTimeOffset.Now:yyyy-MM-dd HH:mm}";
        }
        var yorum = CizimYorumuSozlesmesi.Oku(yorumJson);
        var denetim = CizimYorumuDogrulayici.Denetle(yorum, h.OzetJson);
        if (!denetim.Gecerli)
            throw new AkilliIceAktarmaHatasi("Yapay zekâ yorumu bu çizime uymuyor: " + string.Join("; ", denetim.Hatalar.Take(5)));
        if (!cagrilar[0].Onbellek) onbellek?.YorumYaz(h.CizimOzeti, yorumJson, yorumKaynagi);
        notlar.AddRange(denetim.Uyarilar.Select(u => "Yorum uyarısı: " + u));
        iptal.ThrowIfCancellationRequested();

        // 2. Model
        ilerleme?.Report(new(AkilliAdim.Model, "Katlar, odalar ve açıklıklar kuruluyor…"));
        var sonuc = await Task.Run(() => CizimYorumuMotoru.Uygula(h.Dxf, yorum, h.KaynakYolu), iptal);
        notlar.AddRange(sonuc.Notlar);
        if (sonuc.Binalar.Count == 0 || sonuc.Binalar.All(b => b.Geometri.Katlar.Count == 0))
            throw new AkilliIceAktarmaHatasi("Yorumla hiç kat kurulamadı.");
        var paket = CizimKontrolPaketi.Olustur(sonuc);
        var liste = YerelUyarilar(paket);
        iptal.ThrowIfCancellationRequested();

        // 3. KONTROL + güvenlik ağı
        string? kontrolOzeti = null;
        string? kontrolJson = null, kontrolPaketi = null;
        string paketMetni = paket.Metin();
        if (o.KontrolYap)
        {
            kontrolJson = o.KayitliKontrol ?? (o.KayitliYorum is null && o.OnbellegiKullan ? onbellek?.KontrolOku(h.CizimOzeti, yorumJson) : null);
            if (kontrolJson is not null)
            {
                kontrolPaketi = o.KayitliKontrol is not null ? o.KayitliKontrolPaketi : onbellek?.KontrolPaketiOku(h.CizimOzeti, yorumJson);
                cagrilar.Add(new("KONTROL", o.KayitliKontrol is not null ? "arşiv" : "önbellek", "", 0, 0, 0, TimeSpan.Zero, true));
            }
            else if (s is not null)
            {
                ilerleme?.Report(new(AkilliAdim.Kontrol, $"Kat görüntüleri hazırlanıyor ve yapay zekâ modeli kontrol ediyor ({s.Ad})…"));
                var gorseller = await Task.Run(() => paket.Katlar.Select(k =>
                    new YapayZekaGorseli($"{k.Kod} · {(k.BinaAdi is "" ? "" : k.BinaAdi + " · ")}{k.Kat.Ad}", CizimKontrolGorseli.Ciz(k))).ToList(), iptal);
                var c = await s.CagirAsync(new YapayZekaIstegi(CizimKontroluSozlesmesi.Talimat, CizimKontroluSozlesmesi.Sema, "cizim_kontrolu",
                    CizimKontroluSozlesmesi.KullaniciMesaji(paketMetni), gorseller, o.Effort, o.KontrolMaksCikis), iptal);
                cagrilar.Add(Kayit("KONTROL", s, c));
                if (c.Tamam)
                {
                    kontrolJson = c.Metin;
                    kontrolPaketi = paketMetni;
                    onbellek?.KontrolYaz(h.CizimOzeti, yorumJson, c.Metin, $"{s.Ad} · {c.Model} · {TalimatSurumu.Kontrol} · {DateTimeOffset.Now:yyyy-MM-dd HH:mm}", paketMetni);
                }
                else notlar.Add(c.Reddedildi ? "Kontrol çağrısı reddedildi; model kontrolsüz açıldı."
                    : $"Kontrol çağrısı tamamlanmadı ({c.Durma}); model kontrolsüz açıldı.");
            }
            else notlar.Add("Kontrol çağrısı yapılmadı (sağlayıcı seçilmedi).");

            if (kontrolJson is not null)
            {
                ilerleme?.Report(new(AkilliAdim.GuvenlikAgi, "Düzeltmeler güvenlik ağından geçiriliyor…"));
                KontrolCevabi cevap;
                try { cevap = CizimKontroluSozlesmesi.Oku(kontrolJson); }
                catch (JsonException ex) { cevap = new KontrolCevabi { Duzeltmeler = [], KontrolListesi = [], Ozet = "" }; notlar.Add("Kontrol cevabı okunamadı: " + ex.Message); }
                if (kontrolPaketi is not null)
                {
                    // Kayıtlı cevap başka bir motor sürümünün paketine aitse kodlar (K/R/A/D) bugünkü pakete taşınır.
                    var esleme = KontrolKodEsleme.Esle(kontrolPaketi, paketMetni, cevap);
                    if (!esleme.Ayni)
                    {
                        cevap = esleme.Cevap;
                        notlar.Add($"Kayıtlı kontrol cevabı bugünkü modele eşlendi: {esleme.Eslenen} öneri/madde taşındı, {esleme.Dusen} karşılığı bulunamadığı için düştü.");
                    }
                }
                else
                    notlar.Add("Kayıtlı kontrol cevabının paketi bilinmiyor; kodlar olduğu gibi uygulandı.");
                var uygulama = await Task.Run(() => CizimKontrolUygulayici.Uygula(paket, cevap), iptal);
                kontrolOzeti = cevap.Ozet;
                liste.InsertRange(0, KontrolOgeleri(paket, cevap, uygulama));
                foreach (var m in uygulama.M08.Where(m => m.Sonra > 0))
                    notlar.Add($"M08 kuru çalıştırma {(m.Bina is "" ? "" : m.Bina + " ")}: {m.Sonra} açıklık bir duvara eşleşmedi.");
            }
        }
        else notlar.Add("Kontrol çağrısı kapalıydı.");

        // 4. Katlara not
        string ozetNot = "Akıllı içe aktarma " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + ": " +
                         string.Join("; ", cagrilar.Select(c => c.Onbellek ? $"{c.Asama} önbellekten" : $"{c.Asama} {c.Kaynak} {c.Model} ${c.Tutar:0.000}"));
        foreach (var k in paket.Katlar)
        {
            k.Kat.IceriAktarimNotlari.Insert(0, ozetNot);
            foreach (var oge in liste.Where(x => x.Kat == k.Kat))
                k.Kat.IceriAktarimNotlari.Add(oge.NotMetni);
        }
        // 5. Ölçütler ve arşiv (Faz 6, plan §6)
        var olcutler = await Task.Run(() => AkilliOlcum.Olc(sonuc.Binalar, liste, cagrilar.Where(c => !c.Onbellek).Sum(c => c.Tutar), h.Sure + sure.Elapsed), iptal);
        var cikti = new AkilliIceAktarmaSonucu(sonuc.Binalar, liste, cagrilar, notlar, kontrolOzeti) { Olcutler = olcutler, PaketMetni = paketMetni };
        string? arsiv = o.Arsiv?.Yaz(h, cikti, yorumJson, kontrolJson, kontrolPaketi, o, yorumKaynagi);
        ilerleme?.Report(new(AkilliAdim.Bitti, "Tamamlandı."));
        return cikti with { ArsivKlasoru = arsiv };
    }

    public static string OgeEtiketi(KontrolOgesiTuru t) => t switch
    {
        KontrolOgesiTuru.Uygulandi => "KONTROL uygulandı",
        KontrolOgesiTuru.Reddedildi => "KONTROL uygulanmadı",
        KontrolOgesiTuru.KontrolMaddesi => "KONTROL listesi",
        _ => "Uyarı",
    };

    private static AkilliCagriKaydi Kayit(string asama, IYapayZekaSaglayicisi s, YapayZekaCevabi c) =>
        new(asama, s.Ad, c.Model, c.Giris, c.Cikis, YapayZekaFiyat.Tutar(s, c.Giris, c.Cikis), c.Sure, false);

    // ── Kontrol listesi ─────────────────────────────────────────────────────

    /// Yapay zekâ olmadan da çıkan yerel şüpheli öğeler (plan §3: adı bulunamayan mahal, duvara oturmayan açıklık…).
    public static List<AkilliKontrolOgesi> YerelUyarilar(CizimKontrolPaketi paket)
    {
        var c = CultureInfo.GetCultureInfo("tr-TR");
        var liste = new List<AkilliKontrolOgesi>();
        foreach (var k in paket.Katlar)
        {
            var r = k.Rapor;
            foreach (var su in k.Kat.SuYuzeyleri)
                liste.Add(new(k.BinaAdi, k.Kat, KontrolOgesiTuru.Uyari,
                    $"{su.Ad} ({su.AlanM2:0.##} m²) mavi sınırla gösterildi. Ortak salonun içindeki su yüzeyini doğrulayın.",
                    Konum: PoligonYardimci.Centroid(su.Poligon)));
            foreach (var oda in k.Kat.Odalar.Where(o => o.Ad.EndsWith("(havuz gövdesi)", StringComparison.Ordinal)))
                liste.Add(new(k.BinaAdi, k.Kat, KontrolOgesiTuru.Uyari,
                    $"{oda.Ad} üst kat ve yerel sınırdan üretildi. Gövde kotunu ve yüksekliğini kontrol edin.", oda));
            if (k.Kat.IcBolmeKapilari.Count > 0)
                liste.Add(new(k.BinaAdi, k.Kat, KontrolOgesiTuru.Uyari,
                    $"{k.Kat.IcBolmeKapilari.Count} turuncu iç bölme kapısı bulundu. Bu kapılar akustik oda duvarına bağlı değildir.",
                    Konum: k.Kat.IcBolmeKapilari[0].Bas));
            foreach (var not in r.Notlar.Where(n => n.Contains("doğrama etiketi bir açıklıkla eşleşmedi") || n.Contains("Düşey sınır adayı")))
                liste.Add(new(k.BinaAdi, k.Kat, KontrolOgesiTuru.Uyari, not));
            foreach (var e in r.MahalEtiketleri.Where(e => e.OdaId is null))
                liste.Add(new(k.BinaAdi, k.Kat, KontrolOgesiTuru.Uyari,
                    $"'{e.Etiket}' mahal etiketi hiçbir odaya düşmedi" + (e.YaziliAlanM2 is { } a ? $" (yazılı {a.ToString("0.##", c)} m²)" : "") + "; oda eksik olabilir.",
                    Konum: e.Konum));
            foreach (var (_, oda) in k.Odalar)
            {
                var etiketler = r.MahalEtiketleri.Where(e => e.OdaId == oda.Id).ToList();
                double net = k.Kat.NetZeminAlaniM2(oda);
                if (etiketler.Count == 0 && oda.IcSinirlar.Count > 0)
                    liste.Add(new(k.BinaAdi, k.Kat, KontrolOgesiTuru.Uyari,
                        $"{oda.Ad} için ayrı mahal etiketi yok. İç sınırlar çıkarıldıktan sonra ölçülen alan {net:0.##} m². Kullanımı doğrulayın.", oda));
                else if (etiketler.Count == 0)
                    liste.Add(new(k.BinaAdi, k.Kat, KontrolOgesiTuru.Uyari, $"{oda.Ad} ({oda.AlanM2.ToString("0.#", c)} m²): içinde mahal etiketi yok; adı verilemedi.", oda));
                else if (etiketler.Where(e => net == oda.AlanM2 || !k.Kat.SuYuzeyleri.Any(s => s.Ad == e.Etiket))
                         .Select(e => e.Etiket).Distinct().Count() > 1)
                    liste.Add(new(k.BinaAdi, k.Kat, KontrolOgesiTuru.Uyari,
                        $"{oda.Ad}: içine birden çok mahal etiketi düşüyor ({string.Join("; ", etiketler.Select(e => e.Etiket).Distinct().Take(4))}); sınır birden çok hacmi kapsıyor olabilir.", oda));
                var ana = etiketler.FirstOrDefault(e => e.Etiket == oda.Ad);
                if (ana?.YaziliAlanM2 is { } y && Math.Abs(y - net) > Math.Max(1.0, y * 0.15))
                    liste.Add(new(k.BinaAdi, k.Kat, KontrolOgesiTuru.Uyari,
                        $"{oda.Ad}: net zemin alanı {net.ToString("0.##", c)} m², çizimde yazılı {y.ToString("0.##", c)} m².", oda));
            }
            foreach (var (_, d) in k.Adaylar)
                liste.Add(new(k.BinaAdi, k.Kat, KontrolOgesiTuru.Uyari,
                    $"{(d.Tip == BinaAciklikTipi.Kapi ? "Kapı" : "Pencere")} bloğu '{d.Blok}' duvara oturmadı (en yakın duvar {d.MesafeM.ToString("0.00", c)} m); elle yerleştirin.",
                    Konum: new Point2D((d.Bas.X + d.Bit.X) / 2, (d.Bas.Y + d.Bit.Y) / 2)));
        }
        return liste;
    }

    private static IEnumerable<AkilliKontrolOgesi> KontrolOgeleri(CizimKontrolPaketi paket, KontrolCevabi cevap, KontrolUygulamaSonucu u)
    {
        KontrolKati? Kat(string kod) => paket.Katlar.FirstOrDefault(k => k.Kod.Equals(kod.Trim(), StringComparison.OrdinalIgnoreCase));
        AkilliKontrolOgesi Oge(KontrolKati k, KontrolOgesiTuru tur, string hedef, string metin)
        {
            hedef = hedef.Trim();
            k.Odalar.TryGetValue(hedef, out var oda);
            k.Acikliklar.TryGetValue(hedef, out var ac);
            Point2D? konum = k.Adaylar.TryGetValue(hedef, out var d) ? new Point2D((d.Bas.X + d.Bit.X) / 2, (d.Bas.Y + d.Bit.Y) / 2) : null;
            if (oda is not null && !k.Kat.Odalar.Contains(oda)) oda = null;
            return new(k.BinaAdi, k.Kat, tur, metin, oda, ac, konum);
        }
        foreach (var s in u.Sonuclar)
            if (Kat(s.Oneri.Kat) is { } k)
                yield return Oge(k, s.Uygulandi ? KontrolOgesiTuru.Uygulandi : KontrolOgesiTuru.Reddedildi, s.Oneri.Hedef,
                    $"{s.Oneri.Islem} {s.Oneri.YeniDeger}".Trim() + $" — {s.Aciklama}. Gerekçe: {s.Oneri.Gerekce}");
        foreach (var m in cevap.KontrolListesi)
            if (Kat(m.Kat) is { } k)
                yield return Oge(k, KontrolOgesiTuru.KontrolMaddesi, m.Hedef, m.Metin);
    }
}
