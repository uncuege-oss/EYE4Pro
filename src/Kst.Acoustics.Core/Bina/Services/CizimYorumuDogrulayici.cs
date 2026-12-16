using System.Text.Json;
using Kst.Acoustics.Core.Bina.Models;

namespace Kst.Acoustics.Core.Bina.Services;

public sealed record YorumDenetimi(List<string> Hatalar, List<string> Uyarilar)
{
    public bool Gecerli => Hatalar.Count == 0;
}

/// <summary>
/// Claude'un yorumunu özetle karşılaştırır: yorumdaki her katman, blok, attribute etiketi ve C/F kimliği
/// özette gerçekten var mı? Uydurulmuş ad hata, tutarsız ama mümkün karar uyarıdır. Ücretsiz, yerel.
/// </summary>
public static class CizimYorumuDogrulayici
{
    public static YorumDenetimi Denetle(CizimYorumu yorum, string ozetJson)
    {
        using var belge = JsonDocument.Parse(ozetJson);
        var ad = OzetAdlari.Topla(belge.RootElement);
        var hatalar = new List<string>();
        var uyarilar = new List<string>();

        void Katman(string? deger, string yer)
        {
            if (!string.IsNullOrEmpty(deger) && !ad.Katmanlar.Contains(deger)) hatalar.Add($"{yer}: '{deger}' katmanı özette yok.");
        }
        void Blok(string? deger, string yer)
        {
            if (!string.IsNullOrEmpty(deger) && !ad.Bloklar.Contains(deger)) hatalar.Add($"{yer}: '{deger}' bloğu özette yok.");
        }
        void Etiket(string? deger, string yer)
        {
            if (string.IsNullOrEmpty(deger)) return;
            string yalin = deger.Split('#')[0];
            if (!ad.Attributeler.Contains(yalin)) hatalar.Add($"{yer}: '{deger}' attribute etiketi özette yok.");
        }

        if (ad.OnerilenBirim is { } oneri && oneri != yorum.Birim.Secim)
            uyarilar.Add($"Birim: yorum '{yorum.Birim.Secim}', yerel kanıt '{oneri}' diyor.");

        var kaynaklar = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in yorum.Paftalar)
        {
            if (!ad.Kimlikler.Contains(p.Kaynak)) hatalar.Add($"Pafta: '{p.Kaynak}' kimliği özette yok.");
            if (!kaynaklar.Add(p.Kaynak)) uyarilar.Add($"Pafta: '{p.Kaynak}' birden çok kez listelendi.");
        }
        var katPlanlari = yorum.Paftalar.Where(p => p.Tur == "kat_plani").ToList();
        if (katPlanlari.Count == 0) hatalar.Add("Paftalar: hiç kat planı seçilmedi.");
        foreach (var cift in katPlanlari.GroupBy(p => (p.Bina, p.KatSirasi)).Where(g => g.Count() > 1))
            uyarilar.Add($"Paftalar: {(cift.Key.Bina is "" ? "" : cift.Key.Bina + " ")}kat sırası {cift.Key.KatSirasi} için {cift.Count()} pafta var ({string.Join(", ", cift.Select(p => p.Kaynak))}).");

        foreach (var k in yorum.OdaKaynagi.Katmanlar) Katman(k, "OdaKaynagi");
        foreach (var k in yorum.OdaKaynagi.DuvarKatmanlari) Katman(k, "OdaKaynagi.DuvarKatmanlari");
        if (yorum.OdaKaynagi.Strateji is "duvar_boslugu" or "birlesik" && yorum.OdaKaynagi.DuvarKatmanlari.Count == 0)
            hatalar.Add("OdaKaynagi: duvar boşluğu stratejisi seçildi ama duvar katmanı yok.");
        if (yorum.OdaKaynagi.Strateji is "kapali_poligon_katmani" or "tarama_katmani" && yorum.OdaKaynagi.Katmanlar.Count == 0)
            hatalar.Add("OdaKaynagi: poligon/tarama stratejisi seçildi ama katman yok.");

        var ak = yorum.AdKaynagi;
        if (ak.Strateji == "blok_attribute")
        {
            if (string.IsNullOrEmpty(ak.Blok)) hatalar.Add("AdKaynagi: blok_attribute stratejisi seçildi ama blok yok.");
            Blok(ak.Blok, "AdKaynagi");
            Etiket(ak.AdEtiketi, "AdKaynagi.AdEtiketi");
            Etiket(ak.NoEtiketi, "AdKaynagi.NoEtiketi");
            Etiket(ak.AlanEtiketi, "AdKaynagi.AlanEtiketi");
        }
        foreach (var k in ak.MetinKatmanlari) Katman(k, "AdKaynagi.MetinKatmanlari");

        foreach (var b in yorum.Aciklik.Bloklar) Blok(b.Blok, "Aciklik");
        foreach (var k in yorum.Aciklik.YayKatmanlari) Katman(k, "Aciklik.YayKatmanlari");
        if (yorum.Aciklik.DogramaEtiketi is { } d)
        {
            if (d.Kaynak == "blok_attribute")
            {
                Blok(d.Blok, "DogramaEtiketi");
                Etiket(d.KodEtiketi, "DogramaEtiketi.KodEtiketi");
                Etiket(d.EnEtiketi, "DogramaEtiketi.EnEtiketi");
                Etiket(d.BoyEtiketi, "DogramaEtiketi.BoyEtiketi");
            }
            Katman(d.Katman, "DogramaEtiketi");
        }
        if (yorum.Aciklik.Bloklar.Count == 0 && yorum.Aciklik.YayKatmanlari.Count == 0)
            uyarilar.Add("Aciklik: ne kapı/pencere bloğu ne yay katmanı seçildi.");

        if (yorum.Kotlar.Strateji == "blok_attribute")
        {
            Blok(yorum.Kotlar.Blok, "Kotlar");
            Etiket(yorum.Kotlar.Etiket, "Kotlar.Etiket");
        }
        foreach (var k in yorum.Kotlar.MetinKatmanlari) Katman(k, "Kotlar.MetinKatmanlari");

        foreach (var k in yorum.Yoksay.Katmanlar) Katman(k, "Yoksay");
        foreach (var b in yorum.Yoksay.Bloklar) Blok(b, "Yoksay");
        foreach (var k in yorum.OdaKaynagi.Katmanlar.Intersect(yorum.Yoksay.Katmanlar))
            hatalar.Add($"'{k}' katmanı hem oda kaynağı hem yoksayılan olarak seçildi.");
        foreach (var b in yorum.Aciklik.Bloklar.Select(b => b.Blok).Intersect(yorum.Yoksay.Bloklar))
            hatalar.Add($"'{b}' bloğu hem açıklık hem yoksayılan olarak seçildi.");

        return new YorumDenetimi(hatalar, uyarilar);
    }

    private sealed record OzetAdlari(HashSet<string> Katmanlar, HashSet<string> Bloklar, HashSet<string> Attributeler,
        HashSet<string> Kimlikler, string? OnerilenBirim)
    {
        public static OzetAdlari Topla(JsonElement kok)
        {
            var katman = new HashSet<string>(StringComparer.Ordinal);
            var blok = new HashSet<string>(StringComparer.Ordinal);
            var attr = new HashSet<string>(StringComparer.Ordinal);
            var kimlik = new HashSet<string>(StringComparer.Ordinal);

            foreach (var k in Dizi(kok, "Katmanlar"))
            {
                Ekle(katman, k, "Ad");
                foreach (var b in Dizi(k, "Bloklar")) if (b.GetString() is { } s) blok.Add(BlokAdi(s));
            }
            foreach (var b in Dizi(kok, "Bloklar"))
            {
                Ekle(blok, b, "Ad");
                foreach (var k in Dizi(b, "Katmanlar")) if (k.GetString() is { } s) katman.Add(s);
                foreach (var a in Dizi(b, "Attributeler"))
                    if (a.GetString() is { } s && s.IndexOf(':') is > 0 and var i) attr.Add(s[..i].Trim());
            }
            foreach (var o in Dizi(kok, "OdaKatmanlari")) Ekle(katman, o, "Katman");
            foreach (var grup in new[] { "EtiketGruplari", "AciklikGruplari", "YayGruplari" })
                foreach (var g in Dizi(kok, grup))
                {
                    Ekle(katman, g, "Katman");
                    Ekle(blok, g, "Blok");
                    if (g.TryGetProperty("AttributeSirasi", out var sira) && sira.GetString() is { } s)
                        foreach (var p in s.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)) attr.Add(p);
                }
            foreach (var b in Dizi(kok, "Basliklar")) Ekle(katman, b, "Katman");
            foreach (var c in Dizi(kok, "Cerceveler")) { Ekle(kimlik, c, "Id"); Ekle(katman, c, "Katman"); }
            foreach (var f in Dizi(kok, "Kumeler")) Ekle(kimlik, f, "Id");

            string? oneri = null;
            if (kok.TryGetProperty("Birim", out var birim) && birim.TryGetProperty("OnerilenMetreBirim", out var mb) && mb.TryGetDouble(out var m))
                oneri = Math.Abs(m - 0.001) < 1e-9 ? "mm" : Math.Abs(m - 0.01) < 1e-9 ? "cm" : Math.Abs(m - 1) < 1e-9 ? "m" : null;
            return new OzetAdlari(katman, blok, attr, kimlik, oneri);
        }

        private static IEnumerable<JsonElement> Dizi(JsonElement e, string ad) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(ad, out var d) && d.ValueKind == JsonValueKind.Array
                ? d.EnumerateArray() : [];

        private static void Ekle(HashSet<string> kume, JsonElement e, string ad)
        {
            if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(ad, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s)
                kume.Add(s);
        }

        /// "AAkol ×489" → "AAkol"
        private static string BlokAdi(string s)
        {
            int i = s.LastIndexOf(" ×", StringComparison.Ordinal);
            return i > 0 ? s[..i] : s;
        }
    }
}
