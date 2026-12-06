using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kst.Acoustics.App.Bina.Views;
using Kst.Acoustics.Core.Bina.Models;
using Kst.Acoustics.Core.Bina.Services;
using Kst.Acoustics.Core.Common.Geometry;

internal static class Program
{
    private static int _passed;
    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (args.Contains("--native"))
                return AppBuilder.Configure<NativePreviewApp>().UsePlatformDetect().WithInterFont()
                    .StartWithClassicDesktopLifetime(args);
            AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                .UseSkia().WithInterFont().SetupWithoutStarting();
            DikKoseTests.Dogrula(Check, args.ElementAtOrDefault(1));
            OdaBolmeTests.Dogrula(Check, args.ElementAtOrDefault(1));
            OrtusenMahalleriDogrula();
            var empty = new MimariIceriAktarimRaporuWindow("Not yok", null);
            empty.Show(); Pump();
            Check(!Button(empty, "Çizimi incele").IsEnabled, "No drawing disables inspect with an explanation");
            empty.Close(); Pump();
            var snapshot = new BinaKat {
                DxfFilePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".dxf"),
                HamSegmentler = new() { (new Point2D(0, 0), new Point2D(8, 0)),
                    (new Point2D(8, 0), new Point2D(8, 6)) },
                HamMetinler = new() { (new Point2D(2, 2), "KAYNAK ÇİZİM") },
                KaynakKatmanlari = new() { "DUVAR", "YAZI" }
            };
            Check(!File.Exists(snapshot.DxfFilePath) && snapshot.Odalar.Count == 0, "Fixture has no source file or generated rooms");
            Review(snapshot, "synthetic");
            var savedFloor = new BinaKat { Ad = "Kaydedilmiş kat", DxfFilePath = "missing-source.dwg",
                DxfSegmentler = new() { new BinaDxfSegment { A = new Point2D(0, 0), B = new Point2D(4, 4) } } };
            Review(savedFloor, "saved-floor");
            Check(savedFloor.HamSegmentler.Count == 0, "Saved floor preview does not mutate floor data");
            if (args.Length > 0)
            {
                var drawing = new DxfKatPlaniParser().KatmanliOku(args[0]);
                var real = drawing.HamKatOlustur(drawing.Katmanlar.Where(k => k.VarsayilanAcik).Select(k => k.Ad));
                OlcegiDogrula(drawing);
                real.DxfFilePath = "berecik.dwg";
                Review(real, "berecik");
                Console.WriteLine($"REAL: {real.HamSegmentler.Count} segments, {real.HamMetinler.Count} texts");
            }
            Console.WriteLine($"{_passed}/{_passed} passed");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void OrtusenMahalleriDogrula()
    {
        var bina = BinaGeometriServisi.YeniOlustur();
        var kat = new BinaKat { BloklariGoster = true };
        bina.Katlar.Add(kat);
        kat.Odalar.Add(new BinaOda { Poligon = [new(0,0), new(8,0), new(8,4), new(4,4), new(4,10), new(0,10)] });
        kat.Odalar.Add(new BinaOda { Poligon = [new(2,2), new(2,8), new(10,8), new(10,2)] });
        kat.Odalar.Add(new BinaOda { Poligon = [new(2.5,3), new(3.5,3), new(3.5,4), new(2.5,4)] });
        kat.Odalar.Add(new BinaOda { Poligon = [new(10,2), new(12,2), new(12,8), new(10,8)] });
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".e4bina");
        try
        {
            BinaGeometriServisi.Kaydet(bina, path);
            kat = BinaGeometriServisi.Ac(path).Katlar.Single();
        }
        finally { File.Delete(path); }

        var canvas = new BinaGeometriCanvas { Width = 300, Height = 260, Kat = kat, CetvelGoster = false };
        canvas.Measure(new Size(300, 260));
        canvas.Arrange(new Rect(0, 0, 300, 260));
        SkiaSharp.SKBitmap Ciz()
        {
            using var render = new RenderTargetBitmap(new PixelSize(300, 260));
            render.Render(canvas);
            using var stream = new MemoryStream();
            render.Save(stream);
            stream.Position = 0;
            return SkiaSharp.SKBitmap.Decode(stream);
        }
        static bool Turuncu(SkiaSharp.SKBitmap bitmap, double x, double y)
        {
            var renk = bitmap.GetPixel((int)(30 + x * 20), (int)(230 - y * 20));
            return renk.Red > 150 && renk.Green > 75 && renk.Blue < 100;
        }
        using var ilk = Ciz();
        Check(Turuncu(ilk, 3, 7) && Turuncu(ilk, 3, 3.5), "Kayıttan açılan kısmi ve üçlü çakışmalar renklendi");
        Check(!Turuncu(ilk, 6, 6) && !Turuncu(ilk, 1, 1) && !Turuncu(ilk, 10, 5),
            "İçbükey boşluk, tek mahal ve ortak duvar çakışma olarak boyanmadı");
        for (int i = 0; i < kat.Odalar[1].Poligon.Count; i++)
        {
            var p = kat.Odalar[1].Poligon[i];
            kat.Odalar[1].Poligon[i] = new Point2D(p.X + 8, p.Y);
        }
        using var sonra = Ciz();
        Check(!Turuncu(sonra, 3, 7) && Turuncu(sonra, 3, 3.5), "Köşeler taşındığında örtüşme güncellendi");
    }

    private static void OlcegiDogrula(MimariKatmanliCizim drawing)
    {
        var owner = new Window();
        owner.Show();
        var dialog = new MimariKatmanSecimWindow(drawing);
        var result = dialog.ShowDialog<BinaKat?>(owner);
        void HazirBekle()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!Button(dialog, "Üret").IsEnabled && watch.ElapsedMilliseconds < 10000)
            {
                using var tick = new CancellationTokenSource(25);
                Dispatcher.UIThread.MainLoop(tick.Token);
            }
            Check(Button(dialog, "Üret").IsEnabled, "Katman önizlemesi üretime hazır");
        }
        void Tikla(string ad) => Button(dialog, ad).RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        HazirBekle();
        var canvas = dialog.GetVisualDescendants().OfType<MimariKatmanOnizlemeCanvas>().Single();
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)canvas.Bounds.Width, (int)canvas.Bounds.Height));
        bitmap.Render(canvas);
        double? measured = null;
        canvas.CetvelDegisti += m => measured = m;
        var centre = canvas.TranslatePoint(new Point(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2), dialog)!.Value;
        Tikla("Cetvel");
        foreach (double dx in new[] { 0d, 80d })
        {
            var point = new Point(centre.X + dx, centre.Y);
            dialog.MouseDown(point, MouseButton.Left); dialog.MouseUp(point, MouseButton.Left); Pump();
        }
        Check(measured is > 0, "Cetvel iki ekran noktasından metre cinsinden uzunluk ölçtü");
        var field = dialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText == "Gerçek uzunluk (m)");
        field.Text = (measured!.Value * 2).ToString("R", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
        Pump(); Tikla("Ölçeği uygula"); HazirBekle();
        Tikla("Üret"); Pump();
        var kat = result.GetAwaiter().GetResult()!;
        var baslangic = drawing.HamKatOlustur(kat.KaynakKatmanlari!);
        var i = baslangic.HamSegmentler.FindIndex(s => s.A != s.B);
        static double Uzunluk((Point2D A, Point2D B) s) => double.Hypot(s.A.X - s.B.X, s.A.Y - s.B.Y);
        Check(i >= 0 && Math.Abs(Uzunluk(kat.HamSegmentler[i]) / Uzunluk(baslangic.HamSegmentler[i]) - 2) < .000001,
            "Üret cetvelle düzeltilmiş ölçeği aktardı");
        owner.Close(); Pump();
    }

    private static void Review(BinaKat drawing, string name)
    {
        var report = new MimariIceriAktarimRaporuWindow("Güvenilir kat planı ayrılamadı.", drawing);
        report.Show(); Pump();
        for (int i = 0; i < 2; i++)
        {
            Button(report, "Çizimi incele").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Pump();
            var viewer = report.OwnedWindows.OfType<MimariCizimIncelemeWindow>().Single();
            Check(viewer.IsVisible && report.IsVisible, name + ": inspect opens a drawing window and keeps the report");
            var canvas = viewer.GetVisualDescendants().OfType<MimariKatmanOnizlemeCanvas>().Single();
            Check(canvas.Bounds.Width > 100 && canvas.Bounds.Height > 100, name + ": visible drawing viewport");
            if (i == 0)
            {
                using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(viewer.Bounds.Width),
                    (int)Math.Ceiling(viewer.Bounds.Height)));
                bitmap.Render(viewer);
                var output = Path.GetFullPath("outputs/drawing-review-tests");
                Directory.CreateDirectory(output);
                bitmap.Save(Path.Combine(output, name + ".png"));
                Button(viewer, "Ekrana sığdır").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                Pump();
            }
            Button(viewer, "Rapora dön").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Pump();
            Check(!viewer.IsVisible && report.IsVisible && Button(report, "Çizimi incele").IsEnabled,
                name + ": return restores report and supports repeated inspection");
        }
        Button(report, "Kapat").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Pump();
        Check(!report.IsVisible, name + ": close has a separate action");
    }

    private static Button Button(Window window, string text) => window.GetVisualDescendants().OfType<Button>()
        .Single(b => b.Content as string == text);
    private static void Pump() => Dispatcher.UIThread.RunJobs();
    private static void Check(bool condition, string title)
    {
        if (!condition) throw new Exception(title);
        _passed++; Console.WriteLine("PASS " + title);
    }
    private sealed class TestApp : Application
    {
        public override void Initialize()
        {
            Styles.Add(new FluentTheme());
            RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        }
    }
}
