namespace Kst.Acoustics.Core.Bina.Services.AkilliIceAktarma;

/// Bir çağrıyla gidecek görüntü (PNG) ve hemen önüne konacak kısa başlık (ör. "K3 · Bodrum Kat").
public sealed record YapayZekaGorseli(string Baslik, byte[] Png);

/// Sağlayıcıdan bağımsız istek: sistem talimatı, katı JSON şeması, kullanıcı mesajı, isteğe bağlı görüntüler.
public sealed record YapayZekaIstegi(
    string Talimat, string Sema, string SemaAdi, string Mesaj,
    IReadOnlyList<YapayZekaGorseli> Gorseller, string Effort, int MaksCikis);

/// Sağlayıcıdan bağımsız sonuç. <paramref name="Tamam"/> yalnız eksiksiz biten, reddedilmemiş çağrıda doğrudur.
public sealed record YapayZekaCevabi(
    string Metin, bool Tamam, string Durma, string Model, long Giris, long Cikis, TimeSpan Sure, string Ayrinti, bool Reddedildi);

/// <summary>
/// m50 akıllı içe aktarma Faz 5: Core'un yapay zekâ sağlayıcısına bakışı. SDK'lar (Anthropic, OpenAI)
/// Core'a girmez; uygulaması <c>Kst.Acoustics.YapayZeka</c> projesindedir.
/// </summary>
public interface IYapayZekaSaglayicisi
{
    /// "claude" / "chatgpt".
    string Kod { get; }
    string Ad { get; }
    string Model { get; }
    /// Liste fiyatı, USD / milyon token.
    double GirisFiyati { get; }
    double CikisFiyati { get; }

    Task<YapayZekaCevabi> CagirAsync(YapayZekaIstegi istek, CancellationToken iptal = default);
}

public static class YapayZekaFiyat
{
    public static double Tutar(IYapayZekaSaglayicisi s, long giris, long cikis) =>
        (giris * s.GirisFiyati + cikis * s.CikisFiyati) / 1e6;
}
