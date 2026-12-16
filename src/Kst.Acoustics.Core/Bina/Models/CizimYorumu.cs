namespace Kst.Acoustics.Core.Bina.Models;

/// <summary>
/// m50 akıllı içe aktarma §4.2: Claude'un YORUM çağrısının yapılandırılmış cevabı.
/// Geometri içermez; motorun bu çizimde hangi kaynakları kullanacağını seçer.
/// Alan adları <see cref="Kst.Acoustics.Core.Bina.Services.CizimYorumuSozlesmesi.Sema"/> ile birebir aynıdır.
/// </summary>
public sealed record CizimYorumu
{
    public required YorumBirim Birim { get; init; }
    public required List<YorumPafta> Paftalar { get; init; }
    public required YorumOdaKaynagi OdaKaynagi { get; init; }
    public required YorumAdKaynagi AdKaynagi { get; init; }
    public required YorumAciklik Aciklik { get; init; }
    public required YorumKotlar Kotlar { get; init; }
    public required YorumYoksay Yoksay { get; init; }
    public required List<YorumNotu> Notlar { get; init; }
}

public sealed record YorumBirim(string Secim, string Guven, string Gerekce);

public sealed record YorumPafta(string Kaynak, string Tur, string KatAdi, int KatSirasi, double? TabanKotuM,
    string Bina, string Guven, string Gerekce);

public sealed record YorumOdaKaynagi(string Strateji, List<string> Katmanlar, List<string> DuvarKatmanlari,
    string Guven, string Gerekce);

public sealed record YorumAdKaynagi(string Strateji, string Blok, string AdEtiketi, string NoEtiketi,
    string AlanEtiketi, List<string> MetinKatmanlari, string Guven, string Gerekce);

public sealed record YorumAciklikBlogu(string Blok, string Tip);

public sealed record YorumDogramaEtiketi(string Kaynak, string Blok, string Katman, string KodEtiketi,
    string EnEtiketi, string BoyEtiketi);

public sealed record YorumAciklik(List<YorumAciklikBlogu> Bloklar, List<string> YayKatmanlari,
    YorumDogramaEtiketi? DogramaEtiketi, string Guven, string Gerekce);

public sealed record YorumKotlar(string Strateji, string Blok, string Etiket, List<string> MetinKatmanlari, string Gerekce);

public sealed record YorumYoksay(List<string> Katmanlar, List<string> Bloklar);

public sealed record YorumNotu(string Tur, string Metin);
