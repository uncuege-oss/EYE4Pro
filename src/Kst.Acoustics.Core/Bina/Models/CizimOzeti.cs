using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kst.Acoustics.Core.Bina.Models;

/// <summary>
/// Bir mimari DXF'in yapay zekâ yorumuna gönderilecek, sınırlı boyutlu özeti (m50 akıllı içe aktarma §4.1).
/// Koordinatlar ham çizim birimindedir; <c>M</c>/<c>M2</c> ile biten ölçüler
/// <see cref="BirimKaniti.OnerilenMetreBirim"/> ile metreye çevrilmiştir. Aday satırları JSON'da
/// <see cref="Sutunlar"/> sırasındaki dizilerdir; kimlikler (P/E/A/Y/C) yorum yanıtında kullanılır.
/// </summary>
public sealed class CizimOzeti
{
    public int SemaSurum { get; init; } = 1;
    public string Aciklama { get; init; } =
        "Koordinat ve uzunluklar ham çizim birimindedir; M veya M2 ile biten değerler önerilen ölçekle metreye çevrilmiştir. " +
        "Kimlikler: P=kapalı poligon (oda adayı), E=etiket, A=açıklık adayı blok, Y=serbest kapı yayı, C=büyük dikdörtgen çerçeve, F=mekânsal küme. " +
        "Aday satırları Sutunlar alanındaki sırayla dizi olarak yazılmıştır. Kesilen listeler Kesintiler alanında belirtilir.";
    public Dictionary<string, string[]> Sutunlar { get; init; } = new()
    {
        ["Oda"] = ["id", "alanM2", "merkezX", "merkezY", "genislikM", "derinlikM", "koseSayisi", "icindekiEtiketler"],
        ["Etiket"] = ["id", "x", "y", "deger"],
        ["Aciklik"] = ["id", "merkezX", "merkezY", "donusDeg", "genislikM", "derinlikM", "aynali"],
        ["Yay"] = ["id", "merkezX", "merkezY", "yaricapM", "basDeg", "bitDeg"]
    };
    public required CizimGenelBilgi Genel { get; init; }
    public required BirimKaniti Birim { get; init; }
    public List<CerceveOzeti> Cerceveler { get; init; } = new();
    public List<PaftaOzeti> Kumeler { get; init; } = new();
    public List<BaslikMetni> Basliklar { get; init; } = new();
    public List<KatmanOzeti> Katmanlar { get; init; } = new();
    public List<BlokOzeti> Bloklar { get; init; } = new();
    public List<OdaKatmani> OdaKatmanlari { get; init; } = new();
    public List<EtiketGrubu> EtiketGruplari { get; init; } = new();
    public List<AciklikGrubu> AciklikGruplari { get; init; } = new();
    public List<YayGrubu> YayGruplari { get; init; } = new();
    public List<string> Kesintiler { get; init; } = new();

    [JsonIgnore] public IEnumerable<OdaAdayi> OdaAdaylari => OdaKatmanlari.SelectMany(k => k.Adaylar);
    [JsonIgnore] public IEnumerable<EtiketAdayi> Etiketler => EtiketGruplari.SelectMany(g => g.Ogeler);
    [JsonIgnore] public IEnumerable<AciklikAdayi> AciklikAdaylari => AciklikGruplari.SelectMany(g => g.Ogeler);
    [JsonIgnore] public IEnumerable<YayAdayi> YayAdaylari => YayGruplari.SelectMany(g => g.Ogeler);
}

public sealed class CizimGenelBilgi
{
    public required string BildirilenBirim { get; init; }
    public int KatmanSayisi { get; init; }
    public int BlokTanimSayisi { get; init; }
    public int UstDuzeyNesne { get; init; }
    public int AcilmisNesne { get; init; }
    /// <summary>[minX, minY, maxX, maxY], ham birim.</summary>
    public double[] Sinirlar { get; init; } = [];
}

public sealed class BirimKaniti
{
    public required string BildirilenBirim { get; init; }
    public double BildirilenMetreBirim { get; init; }
    public double OnerilenMetreBirim { get; init; }
    public required string Gerekce { get; init; }
    /// <summary>Medyan metin yüksekliği, ham birim.</summary>
    public double MedyanYaziYuksekligi { get; init; }
    public List<BirimAdayi> Adaylar { get; init; } = new();
}

public sealed class BirimAdayi
{
    public required string Birim { get; init; }
    public double MetreBirim { get; init; }
    /// <summary>Kapalı poligon alanı ile içindeki yazılı alanın %5 içinde tuttuğu eşleşme sayısı.</summary>
    public int AlanEslesmesi { get; init; }
    /// <summary>Bu ölçekte 0,6–1,3 m kanat yarıçapına düşen 90° yay sayısı (tefriş katmanları hariç).</summary>
    public int KapiYayi { get; init; }
    /// <summary>Yazılı genişliği (ör. K3 90/220) yakındaki bir kapı yayıyla bu ölçekte tutan etiket sayısı.</summary>
    public int EtiketliKapi { get; init; }
    /// <summary>Bu ölçekte 8–60 cm aralığına düşen uzun paralel çizgi çifti (duvar kalınlığı) sayısı.</summary>
    public int DuvarCifti { get; init; }
    /// <summary>Medyan yazı yüksekliğinin bu ölçekte plan yazısı için makul (8–80 cm) olup olmadığı.</summary>
    public bool YaziYuksekligiMakul { get; init; }
    public double Puan { get; init; }
}

/// <summary>Pafta çerçevesi, kat alanı sınırı gibi büyük dikdörtgen kapalı poligon ve içeriği.</summary>
public sealed class CerceveOzeti
{
    public required string Id { get; init; }
    public required string Katman { get; init; }
    public double AlanM2 { get; init; }
    public double[] Sinirlar { get; init; } = [];
    public List<string>? Basliklar { get; init; }
    public int OdaAdayi { get; init; }
    public int MahalEtiketi { get; init; }
    public int AdEtiketi { get; init; }
    public int DogramaEtiketi { get; init; }
    public int AciklikAdayi { get; init; }
    public List<string>? Kotlar { get; init; }
    public List<string>? Ornekler { get; init; }
}

/// <summary>Çerçeveler dışarıda bırakılarak çizgi yoğunluğundan bulunan mekânsal küme.</summary>
public sealed class PaftaOzeti
{
    public required string Id { get; init; }
    public double[] Sinirlar { get; init; } = [];
    public double GenislikM { get; init; }
    public double DerinlikM { get; init; }
    public int SegmentSayisi { get; init; }
    public string? TahminiKatAdi { get; init; }
    public double? TahminiSira { get; init; }
    public bool PlanDisiBaslik { get; init; }
    public List<string>? Basliklar { get; init; }
    public int OdaAdayi { get; init; }
    public int MahalEtiketi { get; init; }
    public int AdEtiketi { get; init; }
    public int DogramaEtiketi { get; init; }
    public int AciklikAdayi { get; init; }
    public List<string>? Kotlar { get; init; }
    public List<string>? Ornekler { get; init; }
}

public sealed class BaslikMetni
{
    public required string Metin { get; init; }
    public int Adet { get; init; }
    /// <summary>İlk konumlar, ham birim: [[x, y], ...].</summary>
    public List<double[]> Konumlar { get; init; } = new();
    public required string Katman { get; init; }
    public bool Olcekli { get; init; }
    public bool PlanDisi { get; init; }
}

public sealed class KatmanOzeti
{
    public required string Ad { get; init; }
    public bool Acik { get; init; }
    public int Nesne { get; init; }
    public Dictionary<string, int> Tipler { get; init; } = new();
    public int KapaliPoligon { get; init; }
    public int Metin { get; init; }
    public List<string>? MetinOrnekleri { get; init; }
    public List<string>? Bloklar { get; init; }
    public int Yay90 { get; init; }
    public string? TaramaDeseni { get; init; }
    /// <summary>Paralel çizgi aralığı (cm) ve çift sayısı; duvar kalınlığı ipucu.</summary>
    public List<int[]>? ParalelAralikCm { get; init; }
}

public sealed class BlokOzeti
{
    public required string Ad { get; init; }
    public int Adet { get; init; }
    public List<string> Katmanlar { get; init; } = new();
    public double[] BoyutM { get; init; } = [];
    public int Cizgi { get; init; }
    public int Yay90 { get; init; }
    public List<string>? Attributeler { get; init; }
    public List<string>? Ozellik { get; init; }
}

/// <summary>Bir katmandaki oda adayı poligonların özeti; adaylar yalnız etiket taşıyan katmanlar için listelenir.</summary>
public sealed class OdaKatmani
{
    public required string Katman { get; init; }
    public required string Kaynak { get; init; }
    public int Sayi { get; init; }
    /// <summary>İçinde mahal/alan/ad etiketi bulunan poligon sayısı.</summary>
    public int Etiketli { get; init; }
    /// <summary>[min, medyan, max] m².</summary>
    public double[] AlanM2 { get; init; } = [];
    public List<OdaAdayi> Adaylar { get; init; } = new();
}

[JsonConverter(typeof(DiziDonusturucu<OdaAdayi>))]
public sealed class OdaAdayi : IDiziOgesi
{
    public required string Id { get; init; }
    public double AlanM2 { get; init; }
    public double[] Merkez { get; init; } = [];
    public double GenislikM { get; init; }
    public double DerinlikM { get; init; }
    public int KoseSayisi { get; init; }
    public List<string> Etiketler { get; init; } = new();
    public object?[] Dizi() => [Id, AlanM2, Merkez[0], Merkez[1], GenislikM, DerinlikM, KoseSayisi,
        Etiketler.Count == 0 ? null : string.Join(" ", Etiketler)];
}

public sealed class EtiketGrubu
{
    public required string Tur { get; init; }
    public required string Katman { get; init; }
    public string? Blok { get; init; }
    /// <summary>Attribute'lu bloklarda değerlerin sırası; değerler " | " ile ayrılır.</summary>
    public string? AttributeSirasi { get; init; }
    public List<EtiketAdayi> Ogeler { get; init; } = new();
}

[JsonConverter(typeof(DiziDonusturucu<EtiketAdayi>))]
public sealed class EtiketAdayi : IDiziOgesi
{
    public required string Id { get; init; }
    public required string Tur { get; init; }
    public double[] Konum { get; init; } = [];
    public required string Deger { get; init; }
    public object?[] Dizi() => [Id, Konum[0], Konum[1], Deger];
}

public sealed class AciklikGrubu
{
    public required string Blok { get; init; }
    public required string Katman { get; init; }
    public required string Neden { get; init; }
    public List<AciklikAdayi> Ogeler { get; init; } = new();
}

[JsonConverter(typeof(DiziDonusturucu<AciklikAdayi>))]
public sealed class AciklikAdayi : IDiziOgesi
{
    public required string Id { get; init; }
    public double[] Konum { get; init; } = [];
    public double Donus { get; init; }
    public double GenislikM { get; init; }
    public double DerinlikM { get; init; }
    public bool Aynali { get; init; }
    public object?[] Dizi() => [Id, Konum[0], Konum[1], Donus, GenislikM, DerinlikM, Aynali ? 1 : 0];
}

public sealed class YayGrubu
{
    public required string Katman { get; init; }
    public string? Blok { get; init; }
    public List<YayAdayi> Ogeler { get; init; } = new();
}

[JsonConverter(typeof(DiziDonusturucu<YayAdayi>))]
public sealed class YayAdayi : IDiziOgesi
{
    public required string Id { get; init; }
    public double[] Merkez { get; init; } = [];
    public double YaricapM { get; init; }
    public double[] AciDeg { get; init; } = [];
    public object?[] Dizi() => [Id, Merkez[0], Merkez[1], YaricapM, AciDeg[0], AciDeg[1]];
}

public interface IDiziOgesi
{
    object?[] Dizi();
}

/// <summary>Aday satırlarını anahtar tekrarı olmadan dizi olarak yazar. Özet yalnız yazılır, geri okunmaz.</summary>
public sealed class DiziDonusturucu<T> : JsonConverter<T> where T : IDiziOgesi
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => throw new NotSupportedException("Çizim özeti satırları geri okunmaz.");

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        => JsonSerializer.Serialize(writer, value.Dizi(), options);
}
