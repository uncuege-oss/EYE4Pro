using System.Diagnostics;
using Kst.Acoustics.Core.Bina.Services;

/// <summary>
/// M50 akıllı içe aktarma Faz 1: DWG/DXF için çizim özetini üretir ve boyutunu raporlar.
/// Kullanım: --cizim-ozeti &lt;dosya.dwg|dxf&gt; [--cikti ozet.json] [--girintili]
/// </summary>
internal static class CizimOzetiKomutu
{
    public static async Task<int> CalistirAsync(string[] args)
    {
        var yol = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) && !Onceki(args, a, "--cikti"));
        if (yol is null)
        {
            Console.Error.WriteLine("Kullanım: dotnet run --project src/Kst.Acoustics.ImportPreview -- --cizim-ozeti <dosya.dwg|dxf> [--cikti ozet.json] [--girintili]");
            return 64;
        }
        yol = Path.GetFullPath(yol);
        int ciktiIndex = Array.IndexOf(args, "--cikti");
        string cikti = ciktiIndex >= 0 && ciktiIndex + 1 < args.Length
            ? Path.GetFullPath(args[ciktiIndex + 1])
            : Path.Combine(Environment.CurrentDirectory, Path.GetFileNameWithoutExtension(yol) + ".cizim-ozeti.json");
        try
        {
            var sure = Stopwatch.StartNew();
            using var cad = await MimariCadDosyasi.AcAsync(yol);
            var donusum = sure.Elapsed; sure.Restart();
            var ozet = CizimOzetiServisi.Olustur(cad.DxfYolu);
            var ozetSuresi = sure.Elapsed;
            string json = CizimOzetiServisi.Json(ozet, args.Contains("--girintili"));
            await File.WriteAllTextAsync(cikti, json);
            string sikistirilmis = args.Contains("--girintili") ? CizimOzetiServisi.Json(ozet) : json;

            Console.WriteLine($"Dönüşüm: {donusum.TotalSeconds:F1} sn   Özet: {ozetSuresi.TotalSeconds:F1} sn");
            Console.WriteLine($"Birim: bildirilen {ozet.Birim.BildirilenBirim}, önerilen 1 birim = {ozet.Birim.OnerilenMetreBirim} m");
            Console.WriteLine($"  {ozet.Birim.Gerekce}");
            foreach (var a in ozet.Birim.Adaylar)
                Console.WriteLine($"    {a.Birim,-4} alan={a.AlanEslesmesi,4} etiketliKapı={a.EtiketliKapi,4} kapıYayı={a.KapiYayi,5} duvar={a.DuvarCifti,5} yazı={(a.YaziYuksekligiMakul ? "+" : "-")} puan={a.Puan}");
            Console.WriteLine($"Nesne: üst düzey {ozet.Genel.UstDuzeyNesne}, açılmış {ozet.Genel.AcilmisNesne}; katman {ozet.Katmanlar.Count}, blok {ozet.Bloklar.Count}");
            Console.WriteLine($"Çerçeve {ozet.Cerceveler.Count} | küme {ozet.Kumeler.Count} | başlık {ozet.Basliklar.Count} | oda adayı {ozet.OdaAdaylari.Count()} | etiket {ozet.Etiketler.Count()} | açıklık {ozet.AciklikAdaylari.Count()} | yay {ozet.YayAdaylari.Count()}");
            foreach (var tur in ozet.Etiketler.GroupBy(e => e.Tur).OrderByDescending(g => g.Count()))
                Console.Write($"  {tur.Key}={tur.Count()}");
            Console.WriteLine();
            foreach (var k in ozet.OdaKatmanlari.Take(8))
                Console.WriteLine($"  oda katmanı {k.Katman,-24} {k.Kaynak,-8} sayı={k.Sayi,4} etiketli={k.Etiketli,4} listelenen={k.Adaylar.Count}");
            foreach (var c in ozet.Cerceveler.Where(c => c.OdaAdayi + c.MahalEtiketi + c.AciklikAdayi > 0).Take(12))
                Console.WriteLine($"  {c.Id} {c.Katman,-18} {c.AlanM2,8:F0} m²  oda={c.OdaAdayi} mahal={c.MahalEtiketi} ad={c.AdEtiketi} doğrama={c.DogramaEtiketi} açıklık={c.AciklikAdayi}  {string.Join(" ; ", c.Basliklar ?? [])}");
            foreach (var f in ozet.Kumeler.Take(12))
                Console.WriteLine($"  {f.Id} {f.GenislikM,5:F0}×{f.DerinlikM,-4:F0} m kat={f.TahminiKatAdi ?? "-",-12} oda={f.OdaAdayi} mahal={f.MahalEtiketi} ad={f.AdEtiketi} doğrama={f.DogramaEtiketi} açıklık={f.AciklikAdayi}  {string.Join(" ; ", (f.Basliklar ?? []).Take(2))}");
            foreach (var k in ozet.Kesintiler) Console.WriteLine($"  KESİNTİ: {k}");
            Console.WriteLine($"JSON: {cikti}");
            Console.WriteLine($"Boyut: {sikistirilmis.Length / 1024.0:F0} KB sıkıştırılmış metin, ≈{sikistirilmis.Length / 1.5 / 1000:F0} bin token (tahmin: karakter/1,5; Faz 2 ölçümü)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"HATA ({ex.GetType().Name}): {ex.Message}");
            return 2;
        }
    }

    private static bool Onceki(string[] args, string deger, string bayrak)
    {
        int i = Array.IndexOf(args, deger);
        return i > 0 && args[i - 1] == bayrak;
    }
}
