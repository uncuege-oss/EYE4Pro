using Kst.Acoustics.Core.Bina.Services;
using netDxf;
using netDxf.Entities;
using netDxf.Units;

internal static class TestCases
{
    public static void Run()
    {
        string folder = Path.Combine(Path.GetTempPath(), "bina-auto-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var doc = new DxfDocument(); doc.DrawingVariables.InsUnits = DrawingUnits.Meters;
            void Floor(double x, string title, string room, double height)
            {
                doc.Entities.Add(new Polyline2D(new[] { new Vector2(x, 0), new Vector2(x + 10, 0), new Vector2(x + 10, 8), new Vector2(x, 8) }, true));
                doc.Entities.Add(new Text(title, new Vector2(x + 2, -1), .3));
                doc.Entities.Add(new Text(room, new Vector2(x + 5, 4), .3));
                doc.Entities.Add(new Text("KAT YÜKSEKLİĞİ=" + height.ToString(System.Globalization.CultureInfo.InvariantCulture) + " m", new Vector2(x + 2, 1), .3));
            }
            Floor(0, "ZEMİN KAT PLANI 1/50", "OKUMA SALONU", 3.4);
            Floor(40, "1. KAT PLANI 1/50", "TOPLANTI ODASI", 3.6);
            var path = Path.Combine(folder, "building.dxf"); doc.Save(path);
            var result = new DxfKatYukleyici().OtomatikYukle(path);
            Check(result.Katlar.Count == 2, "Two physical floors");
            Check(result.Katlar[0].Ad == "1. Kat" && result.Katlar[1].Ad == "Zemin Kat", "Top-to-bottom order");
            Check(result.Katlar[0].KatYuksekligiM == 3.6 && result.Katlar[1].KatYuksekligiM == 3.4, "Explicit storey heights");
            Check(result.Katlar[1].Odalar.Any(o => o.Ad == "OKUMA SALONU"), "Semantic room name");
            var geo = BinaGeometriServisi.YeniOlustur("Test");
            foreach (var kat in result.Katlar) geo.Katlar.Add(kat);
            var saved = Path.Combine(folder, "building.e4bina.json");
            BinaGeometriServisi.Kaydet(geo, saved);
            var restored = BinaGeometriServisi.Ac(saved);
            Check(restored.Katlar.Count == 2 && restored.Katlar[0].IceriAktarimNotlari.Count > 0, "Report and geometry round trip");
            Check(Bina3DGorunumServisi.YuzeyleriOlustur(restored).Count > 0, "3D generation after restore");
            using(var direct = MimariCadDosyasi.AcAsync(path).GetAwaiter().GetResult()) Check(direct.DxfYolu == path, "DXF bypasses converter");
            Check(File.Exists(path), "Source DXF remains after disposal");
            var single = new DxfDocument(); single.DrawingVariables.InsUnits = DrawingUnits.Meters;
            single.Entities.Add(new Polyline2D(new[] { new Vector2(0,0), new Vector2(8,0), new Vector2(8,6), new Vector2(0,6) }, true));
            single.Entities.Add(new Text("DEPO", new Vector2(4,3), .3));
            var singlePath = Path.Combine(folder,"single.dxf"); single.Save(singlePath);
            var unknown = new DxfKatYukleyici().OtomatikYukle(singlePath);
            Check(unknown.Katlar.Count == 1 && unknown.Notlar.Any(n => n.Contains("geçici")), "Unknown heights explicitly reported");
            KapiOlcegiTesti(folder);
        }
        finally { Directory.Delete(folder, true); }
    }
    private static void KapiOlcegiTesti(string folder)
    {
        var doc = new DxfDocument();
        doc.DrawingVariables.InsUnits = DrawingUnits.Millimeters;
        var etiket = new netDxf.Tables.Layer("KAPI_OLCULERI");
        for (int kat = 0; kat < 2; kat++)
        {
            double x = kat * 4000;
            doc.Entities.Add(new Polyline2D(new[] { new Vector2(x, 0), new Vector2(x + 1000, 0),
                new Vector2(x + 1000, 800), new Vector2(x, 800) }, true));
            doc.Entities.Add(new Text(kat == 0 ? "ZEMİN KAT PLANI" : "1. KAT PLANI", new Vector2(x + 500, 400), 20));
            for (int i = 1; i <= 3; i++)
            {
                var pos = new Vector2(x + 250 * i, 0);
                doc.Entities.Add(new Arc(pos, 84, 0, 90));
                doc.Entities.Add(new Text("K3 90/220", pos, 15) { Layer = etiket });
            }
        }
        var path = Path.Combine(folder, "scale.dxf");
        doc.Save(path);
        var parser = new DxfKatPlaniParser();
        var cizim = parser.KatmanliOku(path);
        var secim = cizim.Katmanlar.Where(k => k.VarsayilanAcik).Select(k => k.Ad).ToList();
        var ham = cizim.HamKatOlustur(secim);
        Check(Math.Abs(ham.DxfArclar[0].R - .84) < .001 && ham.UnitWarning != null, "Kapı ölçüleri santimetre ölçeğini doğrular");
        var loader = new DxfKatYukleyici();
        var katlar = loader.OtomatikYukle(ham).Katlar;
        Check(katlar.Select(k => k.Ad).SequenceEqual(new[] { "1. Kat", "Zemin Kat" }), "Ölçek düzeltildikten sonra iki gerçek kat ayrılır");
        Check(loader.OtomatikYukle(path).Katlar.Count == 2, "Dosya ve katman seçimi aynı katları üretir");
        var gizli = cizim.HamKatOlustur(secim.Where(ad => ad != etiket.Name));
        Check(Math.Abs(cizim.OtomatikMetreBirim - .01) < 1e-12 && gizli.UnitWarning == ham.UnitWarning &&
            Math.Abs(gizli.DxfArclar[0].R - .84) < .001, "Yüklemede belirlenen ölçek katman seçimiyle değişmez");
        var elle = cizim.HamKatOlustur(secim, .02);
        Check(Math.Abs(elle.DxfArclar[0].R - 1.68) < .001 &&
            elle.HamSegmentler[0].B.X == 2 * ham.HamSegmentler[0].B.X &&
            elle.HamTespitSegmentler[0].B.X == 2 * ham.HamTespitSegmentler[0].B.X &&
            elle.HamMetinler[0].Pos.X == 2 * ham.HamMetinler[0].Pos.X, "Elle ölçek tüm geometri ve etiketlere bir kez uygulanır");
        Check(Math.Abs(cizim.HamKatOlustur(secim).DxfArclar[0].R - .84) < .001, "Otomatik ölçeğe geri dönülebilir");
        var elleSonuc = loader.OtomatikYukle(elle);
        Check(elleSonuc.Katlar.Count == 2 && elleSonuc.Notlar.Count(n => n.Contains("Elle ayarlanan")) == 1,
            "Üret elle seçilen ölçeği kullanır ve raporda bir kez gösterir");
        doc.Entities.Add(new Arc(new Vector2(0, 0), 900, 0, 90));
        doc.Entities.Add(new Text("K3 90/220", Vector2.Zero, 15));
        doc.Save(path);
        Check(parser.HamVeriyiOku(path).UnitWarning == null, "Bildirilen milimetre ölçeğinde de kapı kanıtı varsa pafta büyütülmez");
    }

    private static void Check(bool condition, string name) { if (!condition) throw new Exception(name); Console.WriteLine("PASS " + name); }
}
