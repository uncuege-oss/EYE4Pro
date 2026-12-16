using Kst.Acoustics.Core.Common.Geometry;

namespace Kst.Acoustics.Core.Bina.Models;

// m50 akıllı içe aktarma §4.4–4.5 (Faz 4): KONTROL çağrısının girdisi, cevabı ve uygulama sonucu.
// Model geometri çizmez; yalnız aşağıdaki güvenli işlemleri önerir. Öneriler KontrolUygulayici'dan geçer.

/// Duvara oturtulamayan kapı/pencere bloğu için gevşek toleransla (≤1,5 m) bulunan yerleşim önerisi.
/// Koordinatlar katın yerel (normalize edilmiş) çerçevesindedir.
public sealed record KontrolAdayi(BinaAciklikTipi Tip, Point2D Bas, Point2D Bit, double MesafeM, string Blok);

/// Kattaki bir mahal etiketi: çizimdeki konumu ve düştüğü oda (yoksa null).
public sealed record KontrolMahalEtiketi(string Etiket, double? YaziliAlanM2, Point2D Konum, string? OdaId);

/// KONTROL çağrısının yapılandırılmış cevabı.
public sealed record KontrolCevabi
{
    public required List<KontrolDuzeltmesi> Duzeltmeler { get; init; }
    public required List<KontrolMaddesi> KontrolListesi { get; init; }
    public required string Ozet { get; init; }
}

/// <param name="Islem">oda_adi · oda_degil · aciklik_tipi · aciklik_iptal · aday_ekle</param>
/// <param name="Kat">Paketteki kat kodu (K1…).</param>
/// <param name="Hedef">Oda (R…), açıklık (A…) ya da aday (D…) kodu.</param>
/// <param name="YeniDeger">oda_adi: çizimdeki mahal etiketi; aciklik_tipi: kapi/pencere; diğerleri: boş.</param>
public sealed record KontrolDuzeltmesi(string Islem, string Kat, string Hedef, string YeniDeger, string Guven, string Gerekce);

/// Uygulanmayan ama kullanıcının bakması gereken nokta.
public sealed record KontrolMaddesi(string Kat, string Hedef, string Metin);

/// Bir önerinin güvenlik ağından geçip geçmediği.
public sealed record KontrolSonucu(KontrolDuzeltmesi Oneri, bool Uygulandi, string Aciklama);
