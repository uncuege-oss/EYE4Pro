using Avalonia;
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

internal static class DikKoseTests
{
    public static void Dogrula(Action<bool, string> check, string? berecikProjesi)
    {
        // Ekran örneğine yakın, 31,9 cm uzunluğunda bir pah.
        Point2D[] sinir = [new(0,4), new(0,.109), new(.3,0), new(5,0), new(5,4)];
        Point2D Dondur(Point2D p) => new(12 + .8 * p.X - .6 * p.Y, -6 + .6 * p.X + .8 * p.Y);
        var donuk = sinir.Select(Dondur).Reverse().ToArray();
        var sonuc = OdaDikKoseServisi.KoseyiBul(donuk, 2, out _);
        check(sonuc is { } q && double.Hypot(q.X - 12, q.Y + 6) < 1e-9,
            "Döndürülmüş ve ters sıralı planda iki gerçek duvarın kesişimi bulundu");
        var egimli = sinir.ToArray();
        egimli[3] = new(5, .03);
        var dik = OdaDikKoseServisi.KoseyiBul(egimli, 1, out _);
        check(dik is { } k && Math.Abs((egimli[0].X-k.X)*(egimli[3].X-k.X) +
            (egimli[0].Y-k.Y)*(egimli[3].Y-k.Y)) < 1e-9, "Küçük CAD sapmasında sonuç tam 90°");
        Point2D[] paralel = [new(0,0), new(2,0), new(2,2), new(0,2)];
        check(OdaDikKoseServisi.KoseyiBul(paralel, 0, out _) == null, "Paralel duvarlar reddedildi");
        Point2D[] girinti = [new(0,4), new(0,1), new(1,0), new(4,0), new(4,5), new(-2,5),
            new(-2,.2), new(.25,.2), new(.25,.4), new(-1,.4), new(-1,4)];
        check(OdaDikKoseServisi.KoseyiBul(girinti, 1, out _) == null, "Mahal sınırını kesen uzantı reddedildi");

        var window = new BinaGeometriWindow();
        var vm = (BinaGeometriViewModel)window.DataContext!;
        var geo = BinaGeometriServisi.YeniOlustur();
        var kat = new BinaKat { BloklariGoster = true };
        // Tıklanacak pah, listenin son köşesini ilkine bağlar.
        var halka = sinir.Skip(2).Concat(sinir.Take(2)).ToList();
        var oda = new BinaOda { Ad = "Test", Poligon = halka.ToList(), AlanM2 = PoligonYardimci.Alan(halka) };
        kat.Odalar.Add(oda); geo.Katlar.Add(kat); vm.Geo = geo;
        window.Show(); Pump();
        try
        {
            var canvas = window.GetVisualDescendants().OfType<BinaGeometriCanvas>().Single();
            using var render = new RenderTargetBitmap(new PixelSize((int)canvas.Bounds.Width, (int)canvas.Bounds.Height));
            render.Render(canvas);
            var tik = Ekran(canvas, new(.15,.0545));
            var hedef = Ekran(canvas, new(0,0));
            bool KoseIsaretli()
            {
                var renk = Piksel(canvas, render, hedef);
                return renk.Green > 180 && renk.Red < 90 && renk.Blue < 170;
            }
            MenuItem KenarMenusu() => MenuAc(window, canvas, tik).Single(m => Equals(m.Header, "Dik köşeye çevir"));

            var komut = KenarMenusu();
            check(komut.IsEnabled && vm.SeciliOda == oda, "Sağ tık doğru mahalin kenar menüsünü açtı");
            MenuyeGit(komut);
            check(KoseIsaretli() && !vm.IsDirty && !vm.GeriAlinabilir, "Üzerine gelince yeni köşe gösterildi, geometri değişmedi");
            canvas.ContextMenu!.Close(); Pump();
            check(!KoseIsaretli() && oda.Poligon.SequenceEqual(halka), "Menü iptal edilince önizleme temizlendi");

            MenuyeGit(KenarMenusu(), tikla: true);
            check(oda.Poligon.Count == 4 && oda.Poligon.Contains(new Point2D(0,0)) && oda.AlanM2 == 20 && vm.IsDirty,
                "Komut kapanış kenarını tek dik köşeye çevirdi ve alanı güncelledi");
            vm.GeriAl();
            check(vm.SeciliOda!.Poligon.SequenceEqual(halka) && vm.SeciliOda.Id == oda.Id && !vm.GeriAlinabilir,
                "Tek geri alma eski sınırı ve mahal kimliğini geri getirdi");
            vm.IleriAl();
            check(vm.SeciliOda!.Poligon.Count == 4 && vm.SeciliOda.AlanM2 == 20, "İleri al dik köşeyi yeniden uyguladı");

            vm.GeriAl(); Pump();
            // İki uç birbirinin yakalama alanına gelene kadar aynı pahı uzaklaştır.
            var pencereTik = canvas.TranslatePoint(tik, window)!.Value;
            for (int i = 0; i < 35 && Point.Distance(Ekran(canvas, halka[0]), Ekran(canvas, halka[^1])) > 14; i++)
                window.MouseWheel(pencereTik, new Vector(0, -1));
            Pump();
            var a = Ekran(canvas, halka[^1]);
            var b = Ekran(canvas, halka[0]);
            var ucaYakin = new Point((a.X + 3*b.X)/4, (a.Y + 3*b.Y)/4);
            var secenekler = MenuAc(window, canvas, ucaYakin);
            check(secenekler.Select(s => s.Header).SequenceEqual(new[] { "Noktayı sil", "Dik köşeye çevir" }) &&
                secenekler.All(s => s.IsEnabled), "Kısa pahın üstünde iki komut da erişilebilir, silme ilk sırada");
            MenuyeGit(secenekler[0]);
            check(Kirmizi(Piksel(canvas, render, b)), "Silme önizlemesi en yakın ucu işaretledi");
            MenuyeGit(secenekler[1]);
            hedef = Ekran(canvas, new(0,0));
            check(KoseIsaretli() && !Kirmizi(Piksel(canvas, render, b)), "Komut değişince nokta vurgusu yerini dik köşe önizlemesine bıraktı");
            MenuyeGit(secenekler[0], tikla: true);
            check(vm.SeciliOda!.Poligon.SequenceEqual(halka.Skip(1)), "Kısa kenarın yalnız seçilen ucu silindi");
            vm.GeriAl(); Pump();
            MenuyeGit(MenuAc(window, canvas, ucaYakin)[1], tikla: true);
            check(vm.SeciliOda!.Poligon.Count == 4 && vm.SeciliOda.AlanM2 == 20 &&
                vm.SeciliOda.Poligon.Contains(new Point2D(0,0)), "Aynı konumdan kısa pah dik köşeye çevrilebildi");
        }
        finally { vm.TemizIsaretle(); window.Close(); Pump(); }

        var ornek = BinaGeometriServisi.YeniOlustur();
        var kat2 = new BinaKat { BloklariGoster = true };
        ornek.Katlar.Add(kat2);
        var orta = new Point2D(2, 1.35);
        // Ardışık eş koordinatlar, kapanış kenarında da tek tutamaçtır.
        var cay = new BinaOda { Ad = "Çay ocağı", Poligon = [orta, new(2,2), new(0,2), new(0,0), new(2,0), orta] };
        cay.AlanM2 = PoligonYardimci.Alan(cay.Poligon);
        kat2.Odalar.Add(new BinaOda { Poligon = [new(2,0), new(4,0), new(4,2), new(2,2)] });
        kat2.Odalar.Add(cay);
        CiftNoktayiDogrula(check, ornek, cay, orta);
        var ucgen = new BinaOda { Poligon = [new(0,0), new(0,0), new(2,0), new(0,2)] };
        check(ucgen.NoktaSilinmisSinir(0) is null, "Tekrarlı koordinat üçgenin üçüncü köşesini silmeye izin vermedi");
        if (berecikProjesi is not null)
        {
            var berecik = BinaGeometriServisi.Ac(berecikProjesi);
            var cayOcagi = berecik.Katlar.First().Odalar.Single(o => o.Ad == "ÇAY OCAĞI");
            // Düzenlenip yeniden kaydedilen Berecik projelerinde bu tutamaç silinmiş olabilir.
            if (cayOcagi.Poligon.GroupBy(p => p).FirstOrDefault(g => g.Count() == 2) is { } ciftNokta)
                CiftNoktayiDogrula(check, berecik, cayOcagi, ciftNokta.Key);
        }
    }

    private static void CiftNoktayiDogrula(Action<bool, string> check, BinaGeometri geo, BinaOda oda, Point2D orta)
    {
        var window = new BinaGeometriWindow();
        var vm = (BinaGeometriViewModel)window.DataContext!;
        vm.Geo = geo;
        vm.SeciliOdaId = oda.Id;
        var eski = oda.Poligon.ToArray();
        var kalan = eski.Where(p => p != orta).ToArray();
        double eskiAlan = oda.AlanM2;
        window.Show(); Pump();
        try
        {
            var canvas = window.GetVisualDescendants().OfType<BinaGeometriCanvas>().Single();
            using var render = new RenderTargetBitmap(new PixelSize((int)canvas.Bounds.Width, (int)canvas.Bounds.Height));
            render.Render(canvas);
            var hedef = Ekran(canvas, orta);
            MenuItem SilMenusu() => MenuAc(window, canvas, hedef + new Vector(6, 0))[0];
            var sil = SilMenusu();
            check(Equals(sil.Header, "Noktayı sil") && sil.IsEnabled && vm.SeciliOda == oda &&
                !vm.IsDirty && !vm.GeriAlinabilir && oda.Poligon.SequenceEqual(eski),
                $"{oda.Ad} orta noktasına yakın sağ tık silme menüsünü açtı");
            MenuyeGit(sil);
            check(Kirmizi(Piksel(canvas, render, hedef)), "Silinecek nokta vurgulandı");
            canvas.ContextMenu!.Close(); Pump();
            check(!Kirmizi(Piksel(canvas, render, hedef)) && !vm.GeriAlinabilir, "Menüyü kapatınca vurgu ve geometri doğrulandı");

            var pencereHedef = canvas.TranslatePoint(hedef, window)!.Value;
            for (int i = 0; i < 5; i++) window.MouseWheel(pencereHedef, new Vector(0, 1));
            Pump();
            hedef = Ekran(canvas, orta);
            MenuyeGit(SilMenusu(), tikla: true);
            check(oda.Poligon.SequenceEqual(kalan) && Math.Abs(oda.AlanM2 - eskiAlan) < 1e-8 &&
                vm.SeciliOda == oda && vm.IsDirty, $"{oda.Ad} düz duvarındaki iki kayıt tek işlemle kalktı, alan korundu");
            window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
            window.KeyReleaseQwerty(PhysicalKey.Z, RawInputModifiers.Control); Pump();
            check(vm.SeciliOda!.Poligon.SequenceEqual(eski) && !vm.GeriAlinabilir, "Ctrl+Z iki özgün koordinatı bir adımda geri getirdi");
            window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control | RawInputModifiers.Shift);
            window.KeyReleaseQwerty(PhysicalKey.Z, RawInputModifiers.Control | RawInputModifiers.Shift); Pump();
            check(vm.SeciliOda!.Poligon.SequenceEqual(kalan), "İleri al duvarı yeniden tek kenara indirdi");
        }
        finally { vm.TemizIsaretle(); window.Close(); Pump(); }
    }

    private static Point Ekran(BinaGeometriCanvas canvas, Point2D p)
    {
        double w = canvas.Bounds.Width, h = canvas.Bounds.Height;
        canvas.TryGetWorldPoint(default, out var x0, out var y0);
        canvas.TryGetWorldPoint(new Point(w, h), out var x1, out var y1);
        return new Point((p.X - x0) * w / (x1 - x0), (p.Y - y0) * h / (y1 - y0));
    }

    private static MenuItem[] MenuAc(Window window, BinaGeometriCanvas canvas, Point nokta)
    {
        var p = canvas.TranslatePoint(nokta, window)!.Value;
        window.MouseDown(p, MouseButton.Right); window.MouseUp(p, MouseButton.Right); Pump();
        return canvas.ContextMenu!.Items.OfType<MenuItem>().ToArray();
    }

    private static void MenuyeGit(MenuItem item, bool tikla = false)
    {
        var popup = TopLevel.GetTopLevel(item)!;
        var p = item.TranslatePoint(new Point(item.Bounds.Width/2, item.Bounds.Height/2), popup)!.Value;
        popup.MouseMove(p); Pump();
        if (!tikla) return;
        popup.MouseDown(p, MouseButton.Left); popup.MouseUp(p, MouseButton.Left); Pump();
    }

    private static SkiaSharp.SKColor Piksel(BinaGeometriCanvas canvas, RenderTargetBitmap render, Point p)
    {
        render.Render(canvas);
        using var stream = new MemoryStream();
        render.Save(stream); stream.Position = 0;
        using var bmp = SkiaSharp.SKBitmap.Decode(stream);
        return bmp.GetPixel((int)p.X, (int)p.Y);
    }

    private static bool Kirmizi(SkiaSharp.SKColor renk) => renk.Red > 200 && renk.Green < 120 && renk.Blue < 140;
    private static void Pump() => Dispatcher.UIThread.RunJobs();
}
