using System.Text.Json;
using Kst.Acoustics.Core.Common;

namespace Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;

/// Bir arşiv kaydı için yapı başına: yeni koşunun düzeltilmiş modele farkı ve referanstaki fark.
public sealed record TestFarki(string Bina, int? ReferansFark, int YeniFark, string Ozet);

/// Bir test koşusunun referansı (`referans.json`): kabul edilmiş ölçütler ve düzeltilmiş modele farklar.
public sealed record AkilliTestReferansi
{
    public DateTimeOffset Tarih { get; init; }
    public string YorumTalimati { get; init; } = "";
    public string KontrolTalimati { get; init; } = "";
    public string Kaynak { get; init; } = "";
    public AkilliOlcutler Olcutler { get; init; } = new();
    public Dictionary<string, int> Farklar { get; init; } = [];
}

public sealed class AkilliTestSonucu
{
    public required string KayitKlasoru { get; init; }
    public required AkilliArsivKaydi Kayit { get; init; }
    public required AkilliIceAktarmaSonucu Sonuc { get; init; }
    /// Karşılaştırılan referans (referans.json; yoksa arşivlendiği andaki ölçütler).
    public required AkilliOlcutler Referans { get; init; }
    public required string ReferansKaynagi { get; init; }
    public List<OlcutFarki> Olcutler { get; init; } = [];
    public List<TestFarki> Farklar { get; init; } = [];

    public bool Kotulesti => Olcutler.Any(o => o.Kotulesti) || Farklar.Any(f => f.ReferansFark is { } r && f.YeniFark > r);
    public bool Iyilesti => !Kotulesti && (Olcutler.Any(o => o.Iyilesti) || Farklar.Any(f => f.ReferansFark is { } r && f.YeniFark < r));
}

/// <summary>
/// m50 akıllı içe aktarma Faz 6 (plan §6 test koşucusu): arşivdeki her kayıt üzerinde hattı yeniden çalıştırıp
/// ölçütleri referansla karşılaştırır.
/// <list type="bullet">
/// <item><b>Kuru (ücretsiz):</b> kayıtlı yorum ve kontrol cevabı bugünkü motor ve güvenlik ağıyla yeniden uygulanır.
/// Strateji motoru ya da güvenlik ağı değişikliği böyle ölçülür.</item>
/// <item><b>Çağrılı (ücretli):</b> YORUM (ve istenirse KONTROL) bugünkü talimatla yeniden çağrılır. Karşılaştırma aynı
/// koşuda kayıtlı yorumla yapılan kuru ölçüme göredir; talimat değişikliği böyle ölçülür.</item>
/// </list>
/// Çizim yeniden dönüştürülür (motor DXF ister); kaynak çizim kullanıcının diskinde durmalıdır. Kaydedilmiş düzeltme
/// varsa yeni modelin ona farkı da hata ölçüsü olarak raporlanır.
/// </summary>
public static class AkilliTestKosucusu
{
    public const string ReferansDosyasi = "referans.json";

    public static AkilliTestReferansi? ReferansOku(string kayitKlasoru)
    {
        string yol = Path.Combine(kayitKlasoru, ReferansDosyasi);
        try { return File.Exists(yol) ? JsonSerializer.Deserialize<AkilliTestReferansi>(File.ReadAllText(yol), AkilliArsiv.Json) : null; }
        catch (JsonException) { return null; }
    }

    /// Koşunun sonucunu bu kaydın yeni referansı yapar (değişiklik kabul edildi).
    public static void ReferansYaz(AkilliTestSonucu t, string kaynak) =>
        GuvenliDosyaYazmaServisi.Yaz(Path.Combine(t.KayitKlasoru, ReferansDosyasi), JsonSerializer.Serialize(new AkilliTestReferansi
        {
            Tarih = DateTimeOffset.Now, YorumTalimati = TalimatSurumu.Yorum, KontrolTalimati = TalimatSurumu.Kontrol, Kaynak = kaynak,
            Olcutler = t.Sonuc.Olcutler ?? new(), Farklar = t.Farklar.ToDictionary(f => f.Bina, f => f.YeniFark),
        }, AkilliArsiv.Json));

    /// Kuru koşu: kayıtlı yorum + kayıtlı kontrol, bugünkü kod. API'ye çıkmaz.
    public static Task<AkilliTestSonucu> KuruKosAsync(string kayitKlasoru, CancellationToken iptal = default) =>
        KosAsync(kayitKlasoru, null, false, iptal);

    /// <summary>
    /// Kayıt üzerinde bir koşu. <paramref name="saglayici"/> verilirse YORUM yeniden çağrılır (ÜCRETLİ); kontrol
    /// <paramref name="kontrolCagir"/> ise yeniden çağrılır, değilse yapılmaz (eski kontrol cevabı eski yorumun oda kodlarına bağlıdır).
    /// Çağrılı koşuda referans, aynı kontrol ayarıyla kayıtlı yorumdan yapılan kuru ölçümdür.
    /// </summary>
    public static async Task<AkilliTestSonucu> KosAsync(string kayitKlasoru, IYapayZekaSaglayicisi? saglayici, bool kontrolCagir,
        CancellationToken iptal = default, string effort = "medium")
    {
        var kayit = AkilliArsiv.Oku(kayitKlasoru);
        if (!File.Exists(kayit.KaynakYolu))
            throw new AkilliIceAktarmaHatasi($"Kaynak çizim bulunamadı: {kayit.KaynakYolu}");
        string kayitliYorum = await File.ReadAllTextAsync(Path.Combine(kayitKlasoru, "yorum.json"), iptal);
        string kontrolYolu = Path.Combine(kayitKlasoru, "kontrol.json");
        string? kayitliKontrol = File.Exists(kontrolYolu) ? await File.ReadAllTextAsync(kontrolYolu, iptal) : null;
        string paketYolu = Path.Combine(kayitKlasoru, AkilliArsiv.KontrolPaketiDosyasi);
        string? kontrolPaketi = File.Exists(paketYolu) ? await File.ReadAllTextAsync(paketYolu, iptal) : null;

        var h = await AkilliIceAktarmaServisi.HazirlaAsync(kayit.KaynakYolu, onbellek: null, iptal: iptal);
        if (h.CizimOzeti != kayit.CizimOzeti)
            throw new AkilliIceAktarmaHatasi("Kaynak çizim arşivlendikten sonra değişmiş; kayıt bu çizimle karşılaştırılamaz.");

        AkilliIceAktarmaSonucu sonuc;
        AkilliOlcutler referans;
        string referansKaynagi;
        Dictionary<string, int>? referansFark;
        if (saglayici is null)
        {
            sonuc = await AkilliIceAktarmaServisi.CalistirAsync(h, new AkilliIceAktarmaSecenekleri
            {
                KayitliYorum = kayitliYorum, KayitliKontrol = kayitliKontrol, KayitliKontrolPaketi = kontrolPaketi, KontrolYap = kayitliKontrol is not null, OnbellegiKullan = false,
            }, iptal: iptal);
            var r = ReferansOku(kayitKlasoru);
            referans = r?.Olcutler ?? kayit.Olcutler;
            referansKaynagi = r is null ? $"arşivlendiği an ({kayit.Tarih:yyyy-MM-dd HH:mm})" : $"referans.json ({r.Tarih:yyyy-MM-dd HH:mm}, {r.Kaynak})";
            referansFark = r?.Farklar ?? kayit.Binalar.Where(b => b.FarkToplami is not null).ToDictionary(b => b.Ad, b => b.FarkToplami!.Value);
        }
        else
        {
            var kuru = await AkilliIceAktarmaServisi.CalistirAsync(h, new AkilliIceAktarmaSecenekleri
            {
                KayitliYorum = kayitliYorum, KayitliKontrol = kontrolCagir ? kayitliKontrol : null, KayitliKontrolPaketi = kontrolPaketi, KontrolYap = kontrolCagir && kayitliKontrol is not null,
                OnbellegiKullan = false,
            }, iptal: iptal);
            sonuc = await AkilliIceAktarmaServisi.CalistirAsync(h, new AkilliIceAktarmaSecenekleri
            {
                Saglayici = saglayici, OnbellegiKullan = false, KontrolYap = kontrolCagir, Effort = effort,
            }, iptal: iptal);
            referans = kuru.Olcutler ?? new();
            referansKaynagi = "kayıtlı yorumla kuru koşu" + (kontrolCagir ? " (kayıtlı kontrolle)" : " (kontrolsüz)");
            referansFark = Farklar(kayitKlasoru, kayit, kuru).ToDictionary(f => f.Bina, f => f.YeniFark);
        }

        var farklar = Farklar(kayitKlasoru, kayit, sonuc)
            .Select(f => f with { ReferansFark = referansFark is not null && referansFark.TryGetValue(f.Bina, out var v) ? v : null }).ToList();
        return new AkilliTestSonucu
        {
            KayitKlasoru = kayitKlasoru, Kayit = kayit, Sonuc = sonuc, Referans = referans, ReferansKaynagi = referansKaynagi,
            Olcutler = AkilliOlcum.Karsilastir(referans, sonuc.Olcutler ?? new()), Farklar = farklar,
        };
    }

    /// Yeni modelin, kullanıcının kaydettiği düzeltilmiş modele farkı (yapı adıyla eşleşir).
    private static IEnumerable<TestFarki> Farklar(string klasor, AkilliArsivKaydi kayit, AkilliIceAktarmaSonucu sonuc)
    {
        foreach (var b in kayit.Binalar.Where(b => b.DuzeltilmisDosya is not null))
        {
            var yeni = sonuc.Binalar.FirstOrDefault(x => string.Equals(x.Ad, b.Ad, StringComparison.OrdinalIgnoreCase));
            string yol = Path.Combine(klasor, b.DuzeltilmisDosya!);
            if (yeni is null || !File.Exists(yol)) continue;
            var fark = BinaFarki.Hesapla(yeni.Geometri, BinaGeometriServisi.Ac(yol));
            yield return new TestFarki(b.Ad, null, fark.Toplam, fark.Ozet());
        }
    }
}
