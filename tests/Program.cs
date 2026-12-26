using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using System.Xml.Linq;
using MooZip;

internal static class Program
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }

    static void Reject<T>(Action action, string label) where T : Exception
    {
        try { action(); }
        catch (T) { Console.WriteLine("PASS " + label); return; }
        throw new Exception(label);
    }

    [STAThread]
    static void Main()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var root = Directory.CreateTempSubdirectory("MooZip.Tests-").FullName;
        Console.WriteLine(root);
        try { Run(root); }
        finally
        {
            foreach (string path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                File.SetAttributes(path, FileAttributes.Normal);
            Directory.Delete(root, recursive: true);
        }
    }

    static void Run(string root)
    {
        var sources = Directory.CreateDirectory(Path.Combine(root, "원본")).FullName;
        foreach (string folder in new[] { "A", "B" })
        {
            string dir = Directory.CreateDirectory(Path.Combine(sources, folder)).FullName;
            File.WriteAllText(Path.Combine(dir, "봄 자료.TXT"), folder);
        }
        File.WriteAllText(Path.Combine(sources, "안내.pdf.exe"), "blocked");
        string cache = Path.Combine(root, "temp");
        var launches = new List<ProcessStartInfo>();
        var opener = new TemporaryOpen(cache, launches.Add);
        Catalog? catalog = null;
        foreach (string ext in new[] { "7z", "tar", "zip" })
        {
            string path = Path.Combine(root, "샘플." + ext);
            if (ext == "tar") TarFile.CreateFromDirectory(sources, path, false);
            else ArchiveService.Create(path, Directory.GetDirectories(sources).Concat(Directory.GetFiles(sources)), ext == "7z",
                CompressionLevel.Optimal, false, null, default);
            var before = File.ReadAllBytes(path);
            catalog = ArchiveService.Read(path, null, default);
            foreach (string branch in new[] { "B", "A" })
            {
                var member = catalog.Members.Single(m => m.Path == branch + "/봄 자료.TXT");
                opener.Open(catalog, member, null, null, default);
                var info = launches.Last();
                Check(info is { UseShellExecute: true, Verb: "open", Arguments: "" } &&
                      Path.GetFileName(info.FileName) == member.Name && File.ReadAllText(info.FileName) == branch &&
                      new FileInfo(info.FileName).IsReadOnly && Directory.GetFiles(info.WorkingDirectory).Length == 2,
                      $"{ext} {branch} opens only the requested file");
            }
            Check(File.ReadAllBytes(path).SequenceEqual(before), ext + " original untouched");
            string output = Directory.CreateDirectory(Path.Combine(root, ext)).FullName;
            ArchiveService.Process(catalog, output, false, ["A"], null, null, default);
            Check(File.Exists(Path.Combine(output, "A", "봄 자료.TXT")) && !Directory.Exists(Path.Combine(output, "B")),
                ext + " normal selection");
            ArchiveService.Process(catalog, null, false, null, null, null, default);
        }

        var cat = catalog!;
        var safe = cat.Members.Single(m => m.Path == "B/봄 자료.TXT");
        var blocked = cat.Members.Single(m => m.Name.EndsWith(".exe"));
        foreach (var member in new[] { blocked, cat.Members.First(m => m.Folder), safe with { Path = "../bad.lnk" },
                 safe with { Path = "bad.cmd" }, safe with { Path = "bad.ps1" }, safe with { Path = "spoof\u202etxt.jpg" } })
            Reject<InvalidDataException>(() => opener.Open(cat, member, null, null, default), "blocked " + member.Kind);
        int count = launches.Count;
        Reject<OperationCanceledException>(() => opener.Open(cat, safe, null, null, new CancellationToken(true)), "cancel");
        Reject<IOException>(() => opener.Open(cat with { Length = 0 }, safe, null, null, default), "source changed");
        Reject<IOException>(() => new TemporaryOpen(cache, _ => throw new IOException()).Open(cat, safe, null, null, default), "missing viewer");
        Check(launches.Count == count && Directory.GetDirectories(cache).Length == count, "failures leave no copies");

        const string zone = "[ZoneTransfer]\r\nZoneId=3\r\n";
        File.WriteAllText(cat.FileName + ":Zone.Identifier", zone);
        cat = ArchiveService.Read(cat.FileName, null, default);
        opener.Open(cat, safe, null, null, default);
        Check(File.ReadAllText(launches.Last().FileName + ":Zone.Identifier") == zone, "download zone retained");
        string first = launches.First().FileName;
        string saved = Path.Combine(launches.First().WorkingDirectory, "다른 이름.txt");
        File.WriteAllText(saved, "preserve");
        File.SetLastWriteTimeUtc(Path.Combine(launches.First().WorkingDirectory, ".moozip-open"), DateTime.UtcNow.AddDays(-2));
        using (File.OpenRead(first))
        {
            opener.Cleanup();
            Check(File.Exists(first), "busy viewer copy retained");
        }
        opener.Cleanup();
        Check(!File.Exists(first) && File.Exists(saved) && File.Exists(launches.Last().FileName), "cleanup targets only expired copy");
        string badZip = Path.Combine(root, "bad.zip");
        using (var zip = ZipFile.Open(badZip, ZipArchiveMode.Create))
        {
            using var data = zip.CreateEntry("test.txt", CompressionLevel.NoCompression).Open();
            data.Write("damaged"u8);
        }
        var bytes = File.ReadAllBytes(badZip);
        bytes[bytes.AsSpan().IndexOf("damaged"u8)] ^= 1;
        File.WriteAllBytes(badZip, bytes);
        var bad = ArchiveService.Read(badZip, null, default);
        int copies = Directory.GetDirectories(cache).Length;
        count = launches.Count;
        Reject<InvalidDataException>(() => opener.Open(bad, bad.Members.Single(), null, null, default), "CRC failure");
        Check(launches.Count == count && Directory.GetDirectories(cache).Length == copies, "no corrupt copy launched or left behind");
        TestBatch(root);
        TestWindow(root, cat, safe, opener, launches);
    }

    static void TestBatch(string root)
    {
        Check(ArchiveService.IsArchivePath("a.zip") && ArchiveService.IsArchivePath("b.7Z") &&
              ArchiveService.IsArchivePath("c.rar") && ArchiveService.IsArchivePath("d.Tar") &&
              !ArchiveService.IsArchivePath("e.txt") && !ArchiveService.IsArchivePath("f"),
              "IsArchivePath filters supported extensions");

        var batchRoot = Directory.CreateDirectory(Path.Combine(root, "batch")).FullName;
        var singleFile = Path.Combine(batchRoot, "메모.txt");
        File.WriteAllText(singleFile, "memo");
        var dotFolder = Directory.CreateDirectory(Path.Combine(batchRoot, "My.Folder")).FullName;
        File.WriteAllText(Path.Combine(dotFolder, "inside.txt"), "dot");
        var regularFolder = Directory.CreateDirectory(Path.Combine(batchRoot, "자료폴더")).FullName;
        var nestedFile = Path.Combine(regularFolder, "하위.txt");
        File.WriteAllText(nestedFile, "nested");

        Reject<IOException>(() => ArchiveService.CreateEach([], null, false, CompressionLevel.Optimal, null, default), "CreateEach rejects empty");
        Reject<OperationCanceledException>(() => ArchiveService.CreateEach([singleFile], null, false, CompressionLevel.Optimal, null, new CancellationToken(true)), "CreateEach cancel");

        // Include parent folder and child file together: parent must be archived before child .zip is created.
        var zipEach = ArchiveService.CreateEach([nestedFile, regularFolder, dotFolder, singleFile], null, false, CompressionLevel.Optimal, null, default);
        Check(zipEach.Failures.Length == 0 && zipEach.Outputs.Length == 4, "CreateEach ZIP source dir count");
        Check(File.Exists(Path.Combine(batchRoot, "메모.zip")) &&
              File.Exists(Path.Combine(batchRoot, "My.Folder.zip")) &&
              File.Exists(Path.Combine(batchRoot, "자료폴더.zip")) &&
              File.Exists(Path.Combine(regularFolder, "하위.zip")),
              "CreateEach ZIP keeps dot folder name and writes beside sources");
        var parentCat = ArchiveService.Read(Path.Combine(batchRoot, "자료폴더.zip"), null, default);
        Check(parentCat.Members.All(m => !m.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)),
              "CreateEach parent archive excludes child archive created in same batch");

        // Collision creates "이름 (2).zip" without overwriting.
        var originalMemoZip = File.ReadAllBytes(Path.Combine(batchRoot, "메모.zip"));
        var collision = ArchiveService.CreateEach([singleFile], null, false, CompressionLevel.Optimal, null, default);
        Check(collision.Failures.Length == 0 && Path.GetFileName(collision.Outputs.Single()) == "메모 (2).zip" &&
              File.ReadAllBytes(Path.Combine(batchRoot, "메모.zip")).SequenceEqual(originalMemoZip),
              "CreateEach avoids overwriting existing archive");

        // Explicit outputDirectory with 7Z format.
        var outDir = Path.Combine(batchRoot, "out7z");
        var sevenEach = ArchiveService.CreateEach([singleFile, dotFolder], outDir, true, CompressionLevel.Optimal, null, default);
        Check(sevenEach.Failures.Length == 0 && sevenEach.Outputs.Length == 2 &&
              File.Exists(Path.Combine(outDir, "메모.7z")) && File.Exists(Path.Combine(outDir, "My.Folder.7z")),
              "CreateEach 7Z to outputDirectory");

        // Prepare archives for ExtractSmartEach.
        var extractRoot = Directory.CreateDirectory(Path.Combine(batchRoot, "extract")).FullName;
        var singleRootSrc = Directory.CreateDirectory(Path.Combine(extractRoot, "단일루트")).FullName;
        var singleRootInner = Directory.CreateDirectory(Path.Combine(singleRootSrc, "One")).FullName;
        File.WriteAllText(Path.Combine(singleRootInner, "a.txt"), "one");
        var singleZip = Path.Combine(extractRoot, "단일.zip");
        ArchiveService.Create(singleZip, [singleRootInner], false, CompressionLevel.Optimal, false, null, default);
        // Create an existing folder "One" to verify collision numbering.
        Directory.CreateDirectory(Path.Combine(extractRoot, "One"));

        var multiRootA = Directory.CreateDirectory(Path.Combine(extractRoot, "srcA")).FullName;
        File.WriteAllText(Path.Combine(multiRootA, "x.txt"), "x");
        var multiRootB = Path.Combine(extractRoot, "y.txt");
        File.WriteAllText(multiRootB, "y");
        var multi7z = Path.Combine(extractRoot, "다중.7z");
        ArchiveService.Create(multi7z, [multiRootA, multiRootB], true, CompressionLevel.Optimal, false, null, default);

        var tarSrc = Directory.CreateDirectory(Path.Combine(extractRoot, "tarsrc")).FullName;
        File.WriteAllText(Path.Combine(tarSrc, "t1.txt"), "1");
        File.WriteAllText(Path.Combine(tarSrc, "t2.txt"), "2");
        var multiTar = Path.Combine(extractRoot, "묶음.tar");
        TarFile.CreateFromDirectory(tarSrc, multiTar, false);

        var corruptZip = Path.Combine(extractRoot, "손상.zip");
        File.WriteAllText(corruptZip, "not a zip");

        var zipBytes = File.ReadAllBytes(singleZip);
        var sevenBytes = File.ReadAllBytes(multi7z);
        var tarBytes = File.ReadAllBytes(multiTar);

        Reject<IOException>(() => ArchiveService.ExtractSmartEach([], null, null, default), "ExtractSmartEach rejects empty");
        Reject<OperationCanceledException>(() => ArchiveService.ExtractSmartEach([singleZip], null, null, new CancellationToken(true)), "ExtractSmartEach cancel");

        var extSummary = ArchiveService.ExtractSmartEach([singleZip, multi7z, multiTar, corruptZip], null, null, default);
        Check(extSummary.Outputs.Length == 3 && extSummary.Failures.Length == 1 && extSummary.Skipped == 0,
              "ExtractSmartEach extracts valid archives and records corrupt failure");
        Check(Path.GetFileName(extSummary.Failures[0].Source) == "손상.zip",
              "ExtractSmartEach failure points to corrupt archive");
        Check(File.Exists(Path.Combine(extractRoot, "One (2)", "a.txt")) &&
              File.Exists(Path.Combine(extractRoot, "다중", "srcA", "x.txt")) &&
              File.Exists(Path.Combine(extractRoot, "다중", "y.txt")) &&
              File.Exists(Path.Combine(extractRoot, "묶음", "t1.txt")) &&
              File.Exists(Path.Combine(extractRoot, "묶음", "t2.txt")),
              "ExtractSmartEach smart-extracts single, multi, and tar archives with collision safety");
        Check(File.ReadAllBytes(singleZip).SequenceEqual(zipBytes) &&
              File.ReadAllBytes(multi7z).SequenceEqual(sevenBytes) &&
              File.ReadAllBytes(multiTar).SequenceEqual(tarBytes),
              "ExtractSmartEach leaves original archives untouched");
    }

    static void TestWindow(string root, Catalog catalog, Member file, TemporaryOpen opener, List<ProcessStartInfo> launches)
    {
        // Load the real theme without starting the updater or accessing normal preferences.
        var app = new Application();
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AppResources.xml")!;
        var theme = XElement.Load(stream);
        theme.Name = theme.Name.Namespace + "ResourceDictionary";
        theme.Attribute(XName.Get("Class", "http://schemas.microsoft.com/winfx/2006/xaml"))!.Remove();
        theme.ReplaceNodes(theme.Elements().Single().Elements().ToArray());
        app.Resources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(theme.ToString());
        var window = new MainWindow(Path.Combine(root, "prefs.json"), opener)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000,
            ShowInTaskbar = false, ShowActivated = false, Width = 850, Height = 570
        };
        window.Show();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(window.Dispatcher));
        void PumpUntil(Func<bool> done)
        {
            var timer = Stopwatch.StartNew();
            while (!done() && timer.Elapsed < TimeSpan.FromSeconds(8))
            {
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Thread.Sleep(5);
            }
            if (!done()) throw new TimeoutException(window.Status.Text);
            window.UpdateLayout();
        }
        var load = window.OpenAsync(catalog.FileName);
        PumpUntil(() => load.IsCompleted);
        load.GetAwaiter().GetResult();
        var grid = window.MemberGrid;
        grid.SelectedItem = catalog.Members.First(m => m.Folder);
        Check(!window.OpenMemberButton.IsEnabled, "no temporary open for folder");
        window.SearchBox.Text = "봄 자료";
        grid.UpdateLayout();
        grid.SelectAll();
        Check(grid.SelectedItems.Count == 2 && !window.OpenMemberButton.IsEnabled && window.SelectedButton.IsEnabled,
            "multi-select remains extractable");
        grid.UnselectAll();
        grid.SelectedItem = file;
        grid.UpdateLayout();
        Check(window.OpenMemberButton.IsEnabled, "temporary open enabled for one item");
        Check(window.OpenMemberButton.ActualWidth > 70 && window.SearchBox.ActualWidth > 180 &&
              window.MemberGrid.ActualHeight > 105, "room for search and temporary open at minimum window size");
        var row = (DataGridRow)grid.ItemContainerGenerator.ContainerFromItem(file);
        int calls = launches.Count;
        void Verify(string method)
        {
            PumpUntil(() => window.BrowserPane.IsEnabled);
            Check(launches.Count == ++calls && File.ReadAllText(launches.Last().FileName) == "B", method);
        }
        row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            { RoutedEvent = Control.MouseDoubleClickEvent });
        Verify("filtered row double-click");
        row.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(row), 0, Key.Enter)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Verify("Enter");
        window.OpenMemberButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verify("temporary open button");

        var uiBatch = Directory.CreateDirectory(Path.Combine(root, "uibatch")).FullName;
        var f1 = Path.Combine(uiBatch, "하나.txt");
        var f2 = Path.Combine(uiBatch, "둘.txt");
        File.WriteAllText(f1, "1");
        File.WriteAllText(f2, "2");
        var createEachTask = window.CreateEachAsync([f1, f2]);
        PumpUntil(() => createEachTask.IsCompleted);
        createEachTask.GetAwaiter().GetResult();
        var z1 = Path.Combine(uiBatch, "하나.zip");
        var z2 = Path.Combine(uiBatch, "둘.zip");
        Check(File.Exists(z1) && File.Exists(z2), "window CreateEachAsync creates archives");
        File.Delete(f1);
        File.Delete(f2);
        var extractEachTask = window.ExtractSmartEachAsync([z1, z2]);
        PumpUntil(() => extractEachTask.IsCompleted);
        extractEachTask.GetAwaiter().GetResult();
        Check(File.ReadAllText(f1) == "1" && File.ReadAllText(f2) == "2", "window ExtractSmartEachAsync restores files");
        window.Close();
    }
}
