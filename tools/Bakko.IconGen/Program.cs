using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Gera o ícone do Bakko a partir do desenho vetorial em src\Bakko.App\Themes\Logo.xaml.
//
//   dotnet run --project tools\Bakko.IconGen
//
// Saída: src\Bakko.App\Assets\Bakko.ico (16 a 256 px) e Bakko-256.png.

internal static class Program
{
    private const string IconKey = "BakkoAppIcon";

    // Área do ícone (quadrado de fundo) no espaço de coordenadas do Logo.xaml.
    private const double OriginX = 5.3, OriginY = 0.8, Side = 64;

    private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

    [STAThread]
    private static int Main(string[] args)
    {
        var root = FindRepoRoot();
        var xamlPath = args.Length > 0 ? args[0] : Path.Combine(root, "src", "Bakko.App", "Themes", "Logo.xaml");
        var outDir = args.Length > 1 ? args[1] : Path.Combine(root, "src", "Bakko.App", "Assets");
        Directory.CreateDirectory(outDir);

        ResourceDictionary resources;
        using (var stream = File.OpenRead(xamlPath))
            resources = (ResourceDictionary)XamlReader.Load(stream);

        if (resources[IconKey] is not Drawing icon)
        {
            Console.Error.WriteLine($"Recurso '{IconKey}' não encontrado em {xamlPath}");
            return 1;
        }

        var frames = Sizes.Select(size => (size, png: RenderPng(icon, size))).ToList();
        WriteIco(Path.Combine(outDir, "Bakko.ico"), frames);
        File.WriteAllBytes(Path.Combine(outDir, "Bakko-256.png"), frames.Single(f => f.size == 256).png);

        Console.WriteLine($"Ícone gerado em {outDir} ({string.Join(", ", Sizes)} px)");
        return 0;
    }

    private static byte[] RenderPng(Drawing drawing, int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new TransformGroup
            {
                Children = { new TranslateTransform(-OriginX, -OriginY), new ScaleTransform(size / Side, size / Side) },
            });
            dc.DrawDrawing(drawing);
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    /// <summary>Formato ICO com imagens PNG embutidas (suportado desde o Windows Vista).</summary>
    private static void WriteIco(string path, IReadOnlyList<(int size, byte[] png)> frames)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write((short)0);            // reservado
        w.Write((short)1);            // tipo: ícone
        w.Write((short)frames.Count);

        var offset = 6 + 16 * frames.Count;
        foreach (var (size, png) in frames)
        {
            w.Write((byte)(size >= 256 ? 0 : size)); // largura (0 = 256)
            w.Write((byte)(size >= 256 ? 0 : size)); // altura
            w.Write((byte)0);                        // paleta
            w.Write((byte)0);                        // reservado
            w.Write((short)1);                       // planos
            w.Write((short)32);                      // bits por pixel
            w.Write(png.Length);
            w.Write(offset);
            offset += png.Length;
        }

        foreach (var (_, png) in frames)
            w.Write(png);
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Bakko.sln")))
                return dir.FullName;
        return Directory.GetCurrentDirectory();
    }
}
