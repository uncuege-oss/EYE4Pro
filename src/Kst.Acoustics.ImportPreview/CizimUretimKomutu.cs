using System.Diagnostics;
using System.Globalization;
using System.Text;
using Kst.Acoustics.Core.Bina.Services;
using Kst.Acoustics.Core.BuildingAcoustics.Geometry;
using Kst.Acoustics.Core.BuildingAcoustics.Models;

/// <summary>
/// M50 akıllı içe aktarma Faz 3: kayıtlı YORUM'u uygulayıp bina geometrisini kurar. API'ye çıkmaz.
/// <code>
/// --uret &lt;dwg|dxf&gt; --yorum-dosyasi x.yorum.json [--cikti-klasoru klasör] [--tani]
/// </code>
/// Her yapı için ayrı `.e4bina` yazar, kat raporunu ve M08 kuru çalıştırmasını (`BinaGeometriMekanAdapteri`
/// boş bir projeye uygulanır, diske yazılmaz) `&lt;ad&gt;.uretim-rapor.txt` dosyasına döker.
/// </summary>
internal static class CizimUretimKomutu
{
    public static async Task<int> CalistirAsync(string[] args)
    {
        string? Deger(string bayrak) { int i = Array.IndexOf(args, bayrak); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        var degerli = new[] { "--yorum-dosyasi", "--cikti-klasoru" };
        var yol = args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || !degerli.Contains(args[i - 1])))
            .FirstOrDefault();
        var yorumYolu = Deger("--yorum-dosyasi");
        if (yol is null || yorumYolu is null)
        {
            Console.Error.WriteLine("Kullanım: --uret <dosya.dwg|dxf> --yorum-dosyasi x.yorum.json [--cikti-klasoru klasör]");
            return 64;
        }
        yol = Path.GetFullPath(yol);
        string klasor = Path.GetFullPath(Deger("--cikti-klasoru") ?? Environment.CurrentDirectory);
        Directory.CreateDirectory(klasor);
        string ad = Path.GetFileNameWithoutExtension(yol);
        var rapor = new StringBuilder();
        void Yaz(string satir = "") { rapor.AppendLine(satir); Console.WriteLine(satir); }

        try
        {
            var yorum = CizimYorumuSozlesmesi.Oku(await File.ReadAllTextAsync(yorumYolu));
            var sure = Stopwatch.StartNew();
            using var cad = await MimariCadDosyasi.AcAsync(yol);
            var donusum = sure.Elapsed;
            var sonuc = CizimYorumuMotoru.Uygula(cad.DxfYolu, yorum);
            var motor = sure.Elapsed - donusum;

            Yaz($"Çizim: {yol}");
            Yaz($"Yorum: {Path.GetFullPath(yorumYolu)}");
            Yaz($"Süre: dönüştürme {donusum.TotalSeconds:F1} sn, motor {motor.TotalSeconds:F1} sn; birim {sonuc.MetreBirim} m/birim");
            var denetim = CizimYorumuDogrulayici.Denetle(yorum, CizimOzetiServisi.Json(sonuc.Ozet));
            foreach (var h in denetim.Hatalar) Yaz($"  HATA: {h}");
            foreach (var u in denetim.Uyarilar) Yaz($"  UYARI: {u}");
            if (!denetim.Gecerli)
            {
                Yaz("Yorum bu çizime uymuyor; geometri yazılmadı.");
                await File.WriteAllTextAsync(Path.Combine(klasor, ad + ".uretim-rapor.txt"), rapor.ToString());
                return 4;
            }
            foreach (var n in sonuc.Notlar) Yaz($"  NOT: {n}");

            foreach (var bina in sonuc.Binalar)
            {
                string binaAdi = bina.Ad is "" ? ad : bina.Ad;
                Yaz();
                Yaz($"== {binaAdi} ({bina.Katlar.Count} kat)");
                Yaz($"  {"Kat",-22} {"Pafta",-5} {"Kot",6} {"H",5} {"Yöntem",-13} {"Oda",4} {"Tmm",3} {"Adlı",4} {"Metin",5} {"Mahal",5} {"Düşmeyen",8} {"AlanΔ",5} {"Kapı",4} {"Pnc",4} {"Yay",4} {"BlokX",5} {"YayX",4} {"Etiket",9}");
                foreach (var k in bina.Katlar)
                    Yaz($"  {Kisalt(k.KatAdi, 22),-22} {k.Kaynak,-5} {Kot(k.TabanKotuM),6} {k.KatYuksekligiM,5:0.00} {k.OdaYontemi,-13} {k.Oda,4} {k.TamamlananOda,3} {k.AdliOda,4} {k.MetinAdliOda,5} {k.MahalEtiketi,5} {k.YerlesmeyenMahalEtiketi,8} {k.AlanFarkli,5} {k.Kapi,4} {k.Pencere,4} {k.YayKapisi,4} {k.YerlesmeyenAciklik,5} {k.YerlesmeyenYay,4} {k.EslesenDogramaEtiketi,4}/{k.DogramaEtiketi,-4}");
                Yaz("  (Tmm: duvar boşluğundan tamamlanan mahal odası; Yay: serbest yaydan kapı; BlokX: duvara oturmayan kapı/pencere bloğu; YayX: duvara oturmayan serbest yay, çoğu oda içi kabin kapısı)");
                Yaz($"  Toplam: {bina.Katlar.Sum(k => k.Oda)} oda, {bina.Katlar.Sum(k => k.AdliOda)} mahal adlı, {bina.Katlar.Sum(k => k.Kapi)} kapı, {bina.Katlar.Sum(k => k.Pencere)} pencere " +
                    $"(+{bina.Katlar.Sum(k => k.Yansima)} komşu yüz yansıması); oturtulamayan {bina.Katlar.Sum(k => k.YerlesmeyenAciklik)} açıklık; " +
                    $"doğrama etiketi {bina.Katlar.Sum(k => k.EslesenDogramaEtiketi)}/{bina.Katlar.Sum(k => k.DogramaEtiketi)} eşleşti");
                foreach (var k in bina.Katlar)
                    foreach (var n in k.Notlar) Yaz($"  {k.KatAdi}: {n}");
                if (args.Contains("--tani"))
                    foreach (var k in bina.Katlar)
                        foreach (var n in k.Tani) Yaz($"    TANI {k.KatAdi}: {n}");

                // M08 kuru çalıştırma: yeni boş projeye uygulanır, bölmeler üretilir, açıklık eşleşmesi sayılır.
                var proje = new BinaProje();
                var m08 = BinaGeometriMekanAdapteri.Uygula(proje, bina.Geometri);
                int bolme = proje.Katlar.Sum(k => k.Mekanlar.Sum(m => m.Bolmeler.Count));
                int komsu = proje.Katlar.Sum(k => k.Mekanlar.Sum(m => m.Bolmeler.Count(b => b.AliciMekan is not null)));
                Yaz($"  M08 kuru çalıştırma: {proje.Katlar.Sum(k => k.Mekanlar.Count)} mekan, {bolme} bölme ({komsu} iç, {bolme - komsu} dış cephe); " +
                    $"açıklık {m08.AtananAciklik} atandı, {m08.EslesmeyenAciklik} eşleşmedi");
                foreach (var u in m08.Uyarilar) Yaz($"    M08: {u}");
                if (args.Contains("--tani"))
                {
                    var atanan = proje.Katlar.SelectMany(k => k.Mekanlar).SelectMany(m => m.Bolmeler).SelectMany(b => b.Acikliklar)
                        .Select(a => a.AciklikId).OfType<string>().ToHashSet();
                    foreach (var kat in bina.Geometri.Katlar)
                        foreach (var a in kat.Acikliklar.Where(a => !a.IptalEdildi && !atanan.Contains(a.Id)))
                        {
                            var orta = new Kst.Acoustics.Core.Common.Geometry.Point2D((a.Bas.X + a.Bit.X) / 2, (a.Bas.Y + a.Bit.Y) / 2);
                            var enYakin = kat.Odalar.Select(o => (o.Ad, D: Enumerable.Range(0, o.Poligon.Count).Min(i =>
                                Kst.Acoustics.Core.Common.Geometry.PoligonYardimci.SegmentMesafesi(orta, o.Poligon[i], o.Poligon[(i + 1) % o.Poligon.Count]))))
                                .OrderBy(x => x.D).Take(2).Select(x => $"{x.Ad} {x.D:0.000} m");
                            Yaz($"    TANI M08 {kat.Ad}: {a.Tip} {a.Kaynak} @{orta.X:0.00},{orta.Y:0.00} w {a.GenislikM:0.00}: en yakın oda kenarı {string.Join("; ", enYakin)}");
                        }
                }

                string dosya = Path.Combine(klasor, bina.Ad is "" ? $"{ad}.e4bina" : $"{ad}.{DosyaAdi(bina.Ad)}.e4bina");
                bina.Geometri.BinaAdi = binaAdi;
                Kst.Acoustics.Core.Bina.Services.BinaGeometriServisi.Kaydet(bina.Geometri, dosya);
                Yaz($"  Yazıldı: {dosya}");
            }
            string raporYolu = Path.Combine(klasor, ad + ".uretim-rapor.txt");
            await File.WriteAllTextAsync(raporYolu, rapor.ToString());
            Console.WriteLine($"Rapor: {raporYolu}");
            return 0;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"HATA ({ex.GetType().Name}): {ex.Message}");
            return 2;
        }
    }

    private static string Kot(double? m) => m?.ToString("+0.00;-0.00;±0.00", CultureInfo.InvariantCulture) ?? "?";

    private static string Kisalt(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    private static string DosyaAdi(string s)
    {
        var gecersiz = Path.GetInvalidFileNameChars();
        return new string(s.Select(c => gecersiz.Contains(c) || char.IsWhiteSpace(c) ? '-' : c).ToArray()).ToLowerInvariant();
    }
}
