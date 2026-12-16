using System.Security.Cryptography;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;
using netDxf;
using netDxf.Blocks;
using netDxf.Entities;
using netDxf.Tables;
using netDxf.Units;

// M50 akıllı içe aktarma Faz 1: çizim özeti (CizimOzetiServisi) regresyonları.
// Sentetik pafta: INSUNITS=mm bildirir, geometri cm çizilmiştir (Yeşilova durumu).
int passed = 0;
void Check(bool condition, string title) { if (!condition) throw new Exception("FAIL " + title); passed++; Console.WriteLine("PASS " + title); }
string folder = Path.Combine(Path.GetTempPath(), "bina-ozet-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    string path = Path.Combine(folder, "pafta.dxf");
    OrnekPaftaKaydet(path);
    byte[] onceki = SHA256.HashData(File.ReadAllBytes(path));

    var ozet = CizimOzetiServisi.Olustur(path);

    // Birim kanıtı
    Check(ozet.Birim.BildirilenBirim == "mm", "Bildirilen birim mm okunur");
    Check(Math.Abs(ozet.Birim.OnerilenMetreBirim - 0.01) < 1e-12, "Alan, kapı etiketi ve yazı yüksekliği cm ölçeğini seçer");
    var cm = ozet.Birim.Adaylar.Single(a => a.Birim == "cm");
    Check(cm.AlanEslesmesi == 3 && cm.EtiketliKapi == 1 && cm.YaziYuksekligiMakul, "cm adayının alan, etiketli kapı ve yazı kanıtları sayılır");
    Check(ozet.Birim.Adaylar.Single(a => a.Birim == "ft").KapiYayi == 0, "Tefriş katmanındaki küçük yaylar ft kapı kanıtı sayılmaz");

    // Oda adayları
    var odaKatmani = ozet.OdaKatmanlari.Single(k => k.Katman == "00-NET ALAN");
    Check(odaKatmani.Sayi == 3 && odaKatmani.Etiketli == 3 && odaKatmani.Adaylar.Count == 3, "Etiketli net alan katmanının adayları listelenir");
    var ofis = odaKatmani.Adaylar.Single(o => o.Merkez[0] < 500);
    var mahalEtiketleri = ozet.EtiketGruplari.Where(g => g.Tur == "mahal").SelectMany(g => g.Ogeler).ToList();
    var ofisEtiketi = mahalEtiketleri.Single(e => e.Deger.StartsWith("OFİS", StringComparison.Ordinal));
    Check(ofis.Etiketler.Contains(ofisEtiketi.Id), "Oda adayı içindeki mahal etiketinin kimliğini taşır");
    Check(ozet.OdaKatmanlari.Where(k => k.Katman == "TEFRIS").All(k => k.Adaylar.Count == 0), "Etiketsiz tefriş poligonları yalnız özetlenir");

    // Etiketler
    var mahalGrubu = ozet.EtiketGruplari.Single(g => g.Tur == "mahal");
    Check(mahalGrubu.AttributeSirasi == "AD | ALAN | NO" && ofisEtiketi.Deger == "OFİS | 20.00 m² | 001", "Attribute sırası grupta, değerler satırda");
    Check(!ozet.Etiketler.Any(e => !e.Deger.Contains('|') && e.Deger == "OFİS"), "Attribute değeri ayrıca metin etiketi olarak tekrarlanmaz");
    Check(ozet.Etiketler.Any(e => e.Tur == "kot" && e.Deger == "±0.00"), "%%P kodu ± olarak okunur ve kot sınıflanır");
    Check(ozet.Etiketler.Any(e => e.Tur == "dograma" && e.Deger == "K1 90/210"), "Kapı etiketi doğrama sınıfına girer");

    // Açıklıklar ve yaylar
    var kapi = ozet.AciklikGruplari.Single(g => g.Blok == "KAPI90");
    Check(kapi.Neden == "kapı yayı" && kapi.Ogeler.Count == 1 && Math.Abs(kapi.Ogeler[0].GenislikM - 0.9) < 0.02, "Kapı bloğu açıklık adayı olur");
    Check(ozet.YayAdaylari.Count() == 1 && ozet.YayAdaylari.Single().YaricapM == 0.8, "Yalnız blok dışındaki serbest kapı yayı listelenir");

    // Çerçeveler ve kümeler
    Check(ozet.Cerceveler.Count == 2 && ozet.Cerceveler.All(c => c.Katman == "PAFTA"), "Bitişik pafta çerçeveleri ayrı listelenir");
    var zeminCerceve = ozet.Cerceveler.Single(c => c.MahalEtiketi == 2);
    Check(zeminCerceve.Basliklar?.Any(b => b.StartsWith("ZEMİN KAT PLANI")) == true && zeminCerceve.Kotlar?.Contains("±0.00") == true,
        "Çerçeve içeriği başlık, kot ve mahal sayısı verir");
    var katlar = ozet.Kumeler.Where(k => k.TahminiKatAdi is not null).Select(k => k.TahminiKatAdi).ToList();
    Check(katlar.Contains("Zemin Kat") && katlar.Contains("1. Kat"), "Çerçeveler kümelemeden çıkarılınca iki kat ayrı küme olur");

    // JSON ve sınırlar
    string json = CizimOzetiServisi.Json(ozet);
    Check(json.Contains($"[\"{ofis.Id}\",19.6,") && json.Contains("\"OFİS | 20.00 m² | 001\""), "Satırlar dizi, Türkçe karakterler kaçışsız yazılır");
    Check(json == CizimOzetiServisi.Json(CizimOzetiServisi.Olustur(path)), "Aynı çizim aynı özeti üretir");
    var kisitli = CizimOzetiServisi.Olustur(path, new CizimOzetiAyarlari { MaksEtiket = 3 });
    Check(kisitli.Etiketler.Count() == 3 && kisitli.Kesintiler.Any(k => k.StartsWith("Etiket sınırı")), "Etiket sınırı kesinti notu bırakır");
    Check(SHA256.HashData(File.ReadAllBytes(path)).SequenceEqual(onceki), "Kaynak DXF değişmez");

    Console.WriteLine($"BinaOzet.Regression: {passed}/{passed} geçti");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine($"BinaOzet.Regression: {passed} geçti, 1 hata");
    return 1;
}
finally
{
    try { Directory.Delete(folder, true); } catch { }
}

static void OrnekPaftaKaydet(string path)
{
    var doc = new DxfDocument();
    doc.DrawingVariables.InsUnits = DrawingUnits.Millimeters; // gerçekte cm
    Layer L(string ad) => new(ad);
    var duvar = L("DUVAR"); var netAlan = L("00-NET ALAN"); var yazi = L("TEXT"); var kapiK = L("KAPI");
    var tefris = L("TEFRIS"); var pafta = L("PAFTA"); var kot = L("KOT");

    var mahal = new Block("MAHAL");
    mahal.AttributeDefinitions.Add(new AttributeDefinition("AD") { Position = new Vector3(0, 20, 0), Height = 15 });
    mahal.AttributeDefinitions.Add(new AttributeDefinition("ALAN") { Position = new Vector3(0, 0, 0), Height = 15 });
    mahal.AttributeDefinitions.Add(new AttributeDefinition("NO") { Position = new Vector3(0, -20, 0), Height = 15 });
    var kapi = new Block("KAPI90");
    kapi.Entities.Add(new Arc(new Vector2(0, 0), 90, 0, 90));
    kapi.Entities.Add(new Line(new Vector2(0, 0), new Vector2(0, 90)));
    kapi.Entities.Add(new Line(new Vector2(0, 0), new Vector2(90, 0)));
    var sandalye = new Block("SANDALYE");
    sandalye.Entities.Add(new Arc(new Vector2(0, 0), 2.5, 0, 90));
    sandalye.Entities.Add(new Polyline2D(new[] { new Vector2(-20, -20), new Vector2(20, -20), new Vector2(20, 20), new Vector2(-20, 20) }, true));

    Polyline2D Kutu(double x0, double y0, double x1, double y1, Layer layer)
        => new(new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) }, true) { Layer = layer };
    void Duvarlar(double ox)
    {
        foreach (var (a, b) in new[] { ((-20.0, -20.0), (1020.0, -20.0)), ((1020.0, -20.0), (1020.0, 420.0)),
                     ((1020.0, 420.0), (-20.0, 420.0)), ((-20.0, 420.0), (-20.0, -20.0)),
                     ((0.0, 0.0), (1000.0, 0.0)), ((1000.0, 0.0), (1000.0, 400.0)), ((1000.0, 400.0), (0.0, 400.0)), ((0.0, 400.0), (0.0, 0.0)),
                     ((490.0, 0.0), (490.0, 400.0)), ((510.0, 0.0), (510.0, 400.0)) })
            doc.Entities.Add(new Line(new Vector2(ox + a.Item1, a.Item2), new Vector2(ox + b.Item1, b.Item2)) { Layer = duvar });
    }
    void Mahal(double x, double y, string ad, string alan, string no)
    {
        var ins = new Insert(mahal, new Vector2(x, y)) { Layer = yazi };
        ins.Attributes.AttributeWithTag("AD").Value = ad;
        ins.Attributes.AttributeWithTag("ALAN").Value = alan;
        ins.Attributes.AttributeWithTag("NO").Value = no;
        ins.TransformAttributes();
        doc.Entities.Add(ins);
    }

    // Zemin kat: x 0..1000, iki oda + kapı + kot; 1. kat: x 3000..4000, bir oda.
    Duvarlar(0); Duvarlar(3000);
    doc.Entities.Add(Kutu(0, 0, 490, 400, netAlan));        // 19,6 m² → yazılı 20.00 ile %5 içinde
    doc.Entities.Add(Kutu(510, 0, 1000, 400, netAlan));
    doc.Entities.Add(Kutu(3000, 0, 4000, 400, netAlan));
    Mahal(200, 200, "OFİS", "20.00 m²", "001");
    Mahal(700, 200, "DEPO", "19.60 m²", "002");
    Mahal(3400, 200, "SALON", "40.00 m²", "101");
    doc.Entities.Add(new Insert(kapi, new Vector2(500, 100)) { Layer = kapiK, Rotation = 90 });
    doc.Entities.Add(new Text("K1 90/210", new Vector2(530, 140), 15) { Layer = yazi });
    doc.Entities.Add(new Text("%%P0.00", new Vector2(300, 350), 15) { Layer = kot });
    doc.Entities.Add(new Arc(new Vector2(3500, 0), 80, 0, 90) { Layer = kapiK });     // serbest kapı yayı
    for (int i = 0; i < 60; i++)                                                       // tefriş: ft'de 0,76 m görünür
        doc.Entities.Add(new Insert(sandalye, new Vector2(3100 + i % 10 * 60, 100 + i / 10 * 45)) { Layer = tefris });
    doc.Entities.Add(new Text("ZEMİN KAT PLANI 1/50", new Vector2(300, -120), 25) { Layer = yazi });
    doc.Entities.Add(new Text("1. KAT PLANI 1/50", new Vector2(3300, -120), 25) { Layer = yazi });
    for (int i = 0; i < 10; i++) doc.Entities.Add(new Text("NOT " + i, new Vector2(1200, 50 * i), 15) { Layer = yazi });

    // Bitişik iki pafta çerçevesi: ortak kenar bütün çizimi tek kümeye bağlamamalı.
    doc.Entities.Add(Kutu(-500, -500, 2500, 2000, pafta));
    doc.Entities.Add(Kutu(2500, -500, 5500, 2000, pafta));
    doc.Save(path);
}
