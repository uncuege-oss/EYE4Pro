using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kst.Acoustics.App.Bina.ViewModels;
using Kst.Acoustics.App.Bina.Views;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;
using Kst.Acoustics.Core.Common.Geometry;

internal static class OdaBolmeTests
{
    public static void Dogrula(Action<bool, string> check, string? berecikDosyasi)
    {
        Point2D[] u = [new(0,0), new(6,0), new(6,6), new(4,6), new(4,2), new(2,2), new(2,6), new(0,6)];
        foreach (var sinir in new[] { u, u.Reverse().ToArray() })
        {
            var servis = OdaBolmeServisi.Hazirla(sinir)!;
            var s = servis.Bol(new(1,4), new(1,0));
            check(s is { Bas: { X: 0 }, Bit: { X: 2 } } && Math.Min(s.BirinciAlan, s.IkinciAlan) == 4 &&
                s.BirinciAlan + s.IkinciAlan == 28, "İçbükey odanın yalnız seçilen kolu iki geçerli parçaya ayrıldı");
            check(servis.Bol(new(3,4), new(1,0)) is null && servis.Bol(new(0,0), new(1,0)) is null,
                "Boşluktan veya duvar boyunca geçen çizgi onaylanamadı");
        }
        Point2D Dondur(Point2D p) => new(12 + .8*p.X - .6*p.Y, -4 + .6*p.X + .8*p.Y);
        var donuk = OdaBolmeServisi.Hazirla(new Point2D[] {new(0,0),new(4,0),new(4,2),new(0,2)}.Select(Dondur).ToList())!;
        var ortadan = donuk.Bol(Dondur(new(2,1)), new(.8,.6));
        var koseden = donuk.Bol(Dondur(new(0,0)), new(2,4));
        check(ortadan is not null && Math.Abs(ortadan.BirinciAlan - 4) < 1e-9 &&
            koseden is not null && Math.Abs(koseden.BirinciAlan + koseden.IkinciAlan - 8) < 1e-9,
            "Döndürülmüş odada hem içeriden hem mevcut köşeden bölünebildi");
        check(OdaBolmeServisi.Hazirla([new(0,0),new(4,3),new(4,0),new(0,3)]) is null,
            "Kendini kesen sınır düzenlenmeden bölme başlatılmadı");

        var geo = BinaGeometriServisi.YeniOlustur();
        var kat = new BinaKat { BloklariGoster = true };
        var oda = new BinaOda { Ad = "ÇAY OCAĞI", Poligon = [new(0,0), new(4,0), new(4,1.35), new(4,1.35),
            new(4,2), new(0,2)], AlanM2 = 8, TabanKotuOverrideM = .2, YukseklikOverrideM = 3.1,
            KaynakMahalAdlari = ["ÇAY OCAĞI"] };
        kat.Odalar.Add(oda);
        kat.Odalar.Add(new BinaOda { Ad = "ÇAY OCAĞI 2", Poligon = [new(4,0),new(5,0),new(5,2),new(4,2)] });
        kat.Acikliklar.Add(new BinaAciklik { Bas = new(0,.1), Bit = new(0,.9), ManuelEklendi = true });
        geo.Katlar.Add(kat);
        var ust = new BinaKat();
        ust.Odalar.Add(new BinaOda { Ad = "Üst", Poligon = oda.Poligon.ToList() });
        geo.Katlar.Add(ust);
        geo.DuseyBirlesimleri.Add(new() { Uyeler = [new() { KatId = kat.Id, OdaId = oda.Id, TavanAcik = true, DosemeAcik = false },
            new() { KatId = ust.Id, OdaId = ust.Odalar[0].Id, TavanAcik = false, DosemeAcik = true }] });
        PlandaDogrula(check, geo, oda);

        if (berecikDosyasi is not null)
        {
            var gercek = BinaGeometriServisi.Ac(berecikDosyasi);
            PlandaDogrula(check, gercek, gercek.Katlar[0].Odalar.Single(o => o.Ad == "ÇAY OCAĞI"));
        }
    }

    private static void PlandaDogrula(Action<bool, string> check, BinaGeometri geo, BinaOda oda)
    {
        var window = new BinaGeometriWindow { Width = 1000, Height = 640 };
        var vm = (BinaGeometriViewModel)window.DataContext!;
        vm.Geo = geo; vm.SeciliOdaId = oda.Id;
        var kat = vm.SeciliKat!;
        int odaSayisi = kat.Odalar.Count;
        var eski = oda.Poligon.ToArray();
        var kimlikler = kat.Odalar.Select(o => o.Id).ToHashSet();
        var adlar = kat.Odalar.Select(o => o.Ad).ToHashSet();
        var acikliklar = kat.Acikliklar.Select(a => (a.Id, a.Bas, a.Bit)).ToArray();
        var birlesim = BinaDuseyBirlesimServisi.BirlesimBul(geo, oda.Id);
        int uyeSayisi = birlesim?.Uyeler.Count ?? 0;
        double sag = eski.Max(p => p.X), sol = eski.Min(p => p.X), ust = eski.Max(p => p.Y);
        var bas = new Point2D(sag, ust - .65);
        window.Show(); Pump();
        try
        {
            var canvas = window.FindControl<BinaGeometriCanvas>("PlanCanvas")!;
            var bol = window.FindControl<Button>("OdaBolBtn")!;
            var olcu = window.FindControl<TextBox>("BolmeMesafeText")!;
            var dosya = window.FindControl<Button>("DosyaBtn")!;
            using var resim = new RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height));
            resim.Render(window);
            Point P(Point2D p)
            {
                double w = canvas.Bounds.Width, h = canvas.Bounds.Height;
                canvas.TryGetWorldPoint(default, out double x0, out double y0);
                canvas.TryGetWorldPoint(new(w,h), out double x1, out double y1);
                return canvas.TranslatePoint(new((p.X-x0)*w/(x1-x0),(p.Y-y0)*h/(y1-y0)), window)!.Value;
            }
            void Tikla(Point p) { window.MouseDown(p, MouseButton.Left); window.MouseUp(p, MouseButton.Left); Pump(); }
            void Dugme(Button b) => Tikla(b.TranslatePoint(new(b.Bounds.Width/2, b.Bounds.Height/2), window)!.Value);
            void Tus(PhysicalKey k, RawInputModifiers m = RawInputModifiers.None)
            { window.KeyPressQwerty(k,m); window.KeyReleaseQwerty(k,m); Pump(); }
            double alan = PoligonYardimci.Alan(eski);
            check(canvas.TranslatePoint(default, window)!.Value.Y <= 45 && bol.IsEffectivelyVisible &&
                window.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("planTool") && b.IsEffectivelyVisible)
                .All(b => b.TranslatePoint(default, window)!.Value.X + b.Bounds.Width <= window.Bounds.Width &&
                          !string.IsNullOrEmpty(AutomationProperties.GetName(b)) && ToolTip.GetTip(b) is not null),
                "1000 px genişlikte plan araçları tek satırda, adları ve ipuçları erişilebilir");
            Dugme(dosya);
            var menu = (MenuFlyout)dosya.Flyout!;
            check(menu.IsOpen && menu.Items.OfType<MenuItem>().Select(i => i.Header as string)
                .SequenceEqual(new[] { "Yeni", "Aç…", "Kaydet", "Farklı Kaydet…", "Yapay Zekâ Ayarları…" }), "Dosya menüsü proje komutlarını ve yapay zekâ ayarını açtı");
            menu.Hide(); Pump();

            // Küçük odada duvar üzerindeki hassas hedefi normal tekerlek etkileşimiyle yakınlaştır.
            var merkez = P(bas);
            for (int i=0; i<9; i++) window.MouseWheel(merkez, new Vector(0,1));
            Pump();
            Dugme(bol); Tikla(P(bas));
            var liste = window.FindControl<ListBox>("OdaList")!;
            liste.SelectedItem = kat.Odalar.First(o => o != oda); Pump();
            check(!olcu.IsEffectivelyVisible && !vm.IsDirty && kat.Odalar.Count == odaSayisi,
                "Seçilen oda değişince önceki odanın bölme taslağı kapandı");
            liste.SelectedItem = oda; Pump();
            Dugme(bol); Tikla(P(bas));
            check(olcu.IsEffectivelyVisible && !vm.IsDirty && !vm.GeriAlinabilir,
                "İlk duvar tıklaması ölçü alanını açtı ve geometriyi korudu");
            olcu.Focus(); olcu.Text = "999999"; Pump();
            var yon = new Point2D(sag - .3, ust - .574);
            Tikla(P(yon));
            check(kat.Odalar.Count == odaSayisi && !vm.IsDirty, "Duvar boyunu aşan ölçüyle bölme onaylanmadı");
            olcu.Focus(); Tus(PhysicalKey.Escape);
            check(!olcu.IsEffectivelyVisible && !vm.GeriAlinabilir, "Ölçü kutusunda Esc tüm taslağı geri alma adımı oluşturmadan kapattı");

            Dugme(bol); Tikla(P(bas));
            olcu.Focus(); olcu.Text = "57,4 cm"; Tus(PhysicalKey.Enter);
            window.MouseMove(P(yon)); Pump();
            check(vm.DurumMesaji.Contains("m²") && vm.DurumMesaji.Contains('+') && !vm.IsDirty,
                "İkinci tıktan önce iki alan önizlemede hesaplandı");
            resim.Render(window);
            string dizin = Path.GetFullPath("outputs/drawing-review-tests");
            Directory.CreateDirectory(dizin);
            resim.Save(Path.Combine(dizin, geo.DosyaYolu is null ? "bolme-onizleme.png" : "berecik-bolme-onizleme.png"));
            Tikla(P(yon));
            var yeni = kat.Odalar.Single(o => !kimlikler.Contains(o.Id));
            check(kat.Odalar.Count == odaSayisi+1 && vm.SeciliOda == oda && !adlar.Contains(yeni.Ad) &&
                Math.Abs(oda.AlanM2 + yeni.AlanM2 - alan) < 1e-8 &&
                Math.Abs(yeni.AlanM2 - (sag - sol) * .574) < 1e-8,
                $"57,4 cm ölçüyle {oda.Ad} iki odaya bölündü, toplam {alan:N4} m² korundu");
            check(oda.TabanKotuOverrideM == yeni.TabanKotuOverrideM && oda.YukseklikOverrideM == yeni.YukseklikOverrideM &&
                oda.KaynakMahalAdlari.SequenceEqual(yeni.KaynakMahalAdlari) &&
                kat.Acikliklar.Select(a => (a.Id, a.Bas, a.Bit)).SequenceEqual(acikliklar) &&
                (birlesim is null || (birlesim.Uyeler.Count == uyeSayisi + 1 && birlesim.Uyeler.Any(u => u.OdaId == yeni.Id && u.TavanAcik))),
                "Oda özellikleri, mevcut açıklıklar ve düşey birleşim üyelikleri korundu");
            Tus(PhysicalKey.Z, RawInputModifiers.Control);
            check(kat.Odalar.Count == odaSayisi && vm.SeciliOda!.Poligon.SequenceEqual(eski) && !vm.GeriAlinabilir &&
                (BinaDuseyBirlesimServisi.BirlesimBul(geo, oda.Id)?.Uyeler.Count ?? 0) == uyeSayisi,
                "Tek Ctrl+Z iki odayı özgün odaya döndürdü");
            Tus(PhysicalKey.Z, RawInputModifiers.Control | RawInputModifiers.Shift);
            check(kat.Odalar.Any(o => o.Id == yeni.Id), "Yineleme yeni odanın kimliğini geri getirdi");
            var yol = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".e4bina");
            try
            {
                geo.DosyaYolu = yol;
                Dugme(dosya);
                var kaydet = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "Kaydet"));
                var popup = TopLevel.GetTopLevel(kaydet)!;
                var p = kaydet.TranslatePoint(new(kaydet.Bounds.Width/2, kaydet.Bounds.Height/2), popup)!.Value;
                popup.MouseDown(p, MouseButton.Left); popup.MouseUp(p, MouseButton.Left); Pump();
                var kayit = BinaGeometriServisi.Ac(yol).Katlar.Single(k => k.Id == kat.Id);
                check(!vm.IsDirty && kayit.Odalar.Single(o => o.Id == yeni.Id).Poligon.SequenceEqual(yeni.Poligon),
                    "Dosya menüsünden kaydedilen oda .e4bina dosyasından aynı sınır ve kimlikle açıldı");
            }
            finally { File.Delete(yol); }
        }
        finally { vm.TemizIsaretle(); window.Close(); Pump(); }
    }

    private static void Pump() => Dispatcher.UIThread.RunJobs();
}
