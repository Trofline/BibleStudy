using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using BibleStudy.Core.Ai;
using BibleStudy.Core.Materials;

namespace BibleStudy.App;

/// <summary>
/// Files in the AI window: chosen with the paper clip, dropped on it or pasted (a screenshot from the clipboard). A document goes along as its
/// text, a picture as a picture where the AI understands pictures. Nothing is kept: a file lives as long as its conversation.
/// </summary>
public partial class MainWindow
{
    /// <summary>What goes to the AI for one question.</summary>
    sealed record AiQuestion(string Prompt, IReadOnlyList<AiImage> Images);

    const long MaxAttachBytes = 60_000_000;
    static readonly Geometry FileIcon = Geometry.Parse("M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z M14 2v6h6 M8 13h8 M8 17h5"), RemoveIcon = Geometry.Parse("M6 6l12 12 M18 6L6 18");

    void InitAiAttach()
    {
        AiAttachBtn.Click += async (_, _) =>
        {
#if IOS
            // on an iPhone the photos (and so the screenshots) are not among the files: they have a picker of their own
            var menu = new MenuFlyout { Placement = PlacementMode.TopEdgeAlignedLeft };
            var photo = new MenuItem { Header = L("Foto oder Screenshot") };
            photo.Click += async (_, _) => await AttachAsync(_chat, await IosPhotos.PickAsync(AiAttachments.MaxFiles));
            var file = new MenuItem { Header = L("Datei") };
            file.Click += async (_, _) => await PickAiFilesAsync();
            menu.Items.Add(photo); menu.Items.Add(file);
            menu.ShowAt(AiAttachBtn);
            await Task.CompletedTask;
#else
            await PickAiFilesAsync();
#endif
        };

        // a screenshot or copied files: "paste" in the field (text goes into the field as always)
        AiInput.PastingFromClipboard += async (_, _) => await PasteIntoAiAsync();

        if (AiScroll.Parent is not Panel page) return;
        page.Background ??= Brushes.Transparent;   // so that the empty part of the page takes files too
        DragDrop.SetAllowDrop(page, true);
        page.AddHandler(DragDrop.DragOverEvent, (object? _, DragEventArgs e) =>
        {
            if (!e.DataTransfer.Contains(DataFormat.File)) return;
            e.DragEffects = DragDropEffects.Copy; e.Handled = true;
        }, RoutingStrategies.Bubble);
        page.AddHandler(DragDrop.DropEvent, async (object? _, DragEventArgs e) =>
        {
            if (e.DataTransfer.TryGetFiles() is not { Length: > 0 } dropped) return;
            e.Handled = true;
            var chat = _chat;
            await AttachAsync(chat, await dropped.OfType<IStorageFile>().ToList().LocalPathsAsync());
        }, RoutingStrategies.Bubble);
    }

    async Task PickAiFilesAsync()
    {
        var chat = _chat;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = L("Datei oder Bild anhängen"), AllowMultiple = true });
        if (files.Count > 0) await AttachAsync(chat, await files.LocalPathsAsync());
    }

    async Task PasteIntoAiAsync()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } board) return;
        var chat = _chat;
        try
        {
            if (await board.TryGetFilesAsync() is { Length: > 0 } files) { await AttachAsync(chat, await files.OfType<IStorageFile>().ToList().LocalPathsAsync()); return; }
            if (!string.IsNullOrEmpty(await board.TryGetTextAsync())) return;   // Word puts a picture beside its text: the text is meant
            if (await board.TryGetBitmapAsync() is not { } bitmap) return;
            using var memory = new MemoryStream();
            using (bitmap) bitmap.Save(memory);
            if (AiPictures.Prepare(memory.ToArray()) is { } image) AddAiFile(chat, new(L("Bildschirmfoto") + " " + DateTime.Now.ToString("HH.mm.ss"), "", [image]));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { ErrorLog.Write(ex); SetChatStatus(chat, L("Fehler: ") + NetError.Describe(ex)); }
    }

    /// <summary>Reads the files (off the window, a long PDF takes a while) and puts them above the field; what cannot be read is named with its reason.</summary>
    async Task AttachAsync(AiChat chat, IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        SetChatStatus(chat, L("Datei wird gelesen …"));
        var problems = new List<string>();
        foreach (var path in paths)
        {
            var (file, problem) = await Task.Run(() => ReadAiFile(path));
            if (file is not null) problem = AddAiFile(chat, file);
            if (problem is not null) problems.Add(problem);
        }
        SetChatStatus(chat, string.Join("\n", problems.Distinct()));
    }

    /// <returns>Why it was not taken, or null.</returns>
    string? AddAiFile(AiChat chat, AiAttachment file)
    {
        if (chat.Files.Count >= AiAttachments.MaxFiles || chat.Files.Sum(f => f.Images.Count) + file.Images.Count > AiAttachments.MaxImages)
            return L("Mehr als {0} Dateien oder Bilder gehen nicht mit einer Frage.", AiAttachments.MaxFiles);
        chat.Files.Add(file);
        if (chat == _chat) { ShowAiFiles(); UpdateSendButton(); }
        return null;
    }

    static readonly HashSet<string> PlainText = new(StringComparer.OrdinalIgnoreCase) { ".json", ".xml", ".tsv", ".yml", ".yaml", ".log", ".srt", ".vtt", ".tex", ".ics" };

    static (AiAttachment? File, string? Problem) ReadAiFile(string path)
    {
        var name = Path.GetFileName(path);
        try
        {
            if (new FileInfo(path).Length > MaxAttachBytes) return (null, L("{0} ist zu groß für die KI.", name));
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (MaterialReader.Pictures.Contains(ext) || ext is ".heic" or ".heif" or ".avif" or ".tif" or ".tiff")
                return AiPictures.Prepare(File.ReadAllBytes(path)) is { } image ? (new(name, "", [image]), null)
                    : (null, L("{0}: Dieses Bildformat kann BibleStudy nicht lesen. Speichere das Bild als JPG oder PNG.", name));
            if (PlainText.Contains(ext)) return (new(name, MaterialReader.TextOf(path).Trim(), []), null);
            var doc = MaterialReader.Read(path);
            var text = AiAttachments.TextOf(doc);
            if (text.Length > 0 && !(ext == ".pdf" && OnlyPageNames(doc))) return (new(name, text, []), null);
            // a scanned document has no text: the AI gets its pages as pictures
            if (ext == ".pdf" && AiPictures.Pages(File.ReadAllBytes(path), AiAttachments.MaxImages) is { Count: > 0 } pages) return (new(name, "", pages), null);
            return (null, name + ": " + (doc.Problem ?? L("In dieser Datei steht kein Text.")));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ErrorLog.Write(ex);
            return (null, name + ": " + L("Die Datei lässt sich nicht lesen: {0}", NetError.Describe(ex)));
        }

        static bool OnlyPageNames(MaterialDoc doc) => doc.Blocks.All(b => b.Kind == BlockKind.Page || b.Text.Trim().Length == 0);
    }

    /// <summary>The files above the field, each with a ✕ to take it away again.</summary>
    void ShowAiFiles()
    {
        AiFiles.Children.Clear();
        foreach (var file in _chat.Files.ToList())
        {
            var remove = new Button { Classes = { "tool" }, Padding = new(4), Margin = new(4, 0, -4, 0), Content = new Icon { Data = RemoveIcon, IconSize = 11 } };
            ToolTip.SetTip(remove, L("Entfernen"));
            var chat = _chat;
            remove.Click += (_, _) => { chat.Files.Remove(file); ShowAiFiles(); UpdateSendButton(); };
            AiFiles.Children.Add(FileChip(file, remove));
        }
        AiFiles.IsVisible = AiFiles.Children.Count > 0;
    }

    static Border FileChip(AiAttachment file, Control? extra = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        if (file.Images.Count > 0 && Thumb(file.Images[0]) is { } thumb)
            row.Children.Add(new Border { CornerRadius = new(6), ClipToBounds = true, Width = 34, Height = 34, Margin = new(-3, 1, 0, 1), Child = new Image { Source = thumb, Stretch = Stretch.UniformToFill } });
        else row.Children.Add(new Icon { Data = FileIcon, IconSize = 14, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = file.Name, FontSize = 12, MaxWidth = 190, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        if (extra is not null) row.Children.Add(extra);
        var chip = new Border { Classes = { "aifile" }, Child = row };
        ToolTip.SetTip(chip, file.Name);
        return chip;
    }

    static Bitmap? Thumb(AiImage image)
    {
        try { using var s = new MemoryStream(image.Data); return Bitmap.DecodeToWidth(s, 120); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException) { return null; }
    }

    /// <summary>Writes the question into the conversation, the files above it, and says what goes to the AI. The field is free for the next one.</summary>
    /// <param name="room">How many characters of the files the AI can read at once.</param>
    AiQuestion AddQuestion(AiChat chat, string text, int room = 200_000)
    {
        var files = chat.Files.ToList();
        chat.Files.Clear();
        if (chat == _chat) ShowAiFiles();
        var (prompt, shortened) = AiAttachments.Prompt(text, files, room);
        if (files.Count > 0)
        {
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new(40, 2, -6, -8) };
            foreach (var f in files) row.Children.Add(FileChip(f));
            chat.Messages.Children.Add(row);
        }
        var bubble = AddUserMessage(chat, text);
        if (files.Count > 0) bubble.Tag = L("Dateien: {0}", string.Join(", ", files.Select(f => f.Name)));   // for the saved conversation
        if (shortened && !UsesDeviceAi()) AddFileNote(chat, L("Die Dateien sind zu lang für eine Frage. Die KI hat nur den Anfang bekommen."));
        return new(prompt, files.SelectMany(f => f.Images).ToList());
    }

    static void AddFileNote(AiChat chat, string text)
    {
        var note = new TextBlock { Text = text, Classes = { "caption" }, TextWrapping = TextWrapping.Wrap, Margin = new(2, 0) };
        var at = chat.Typing is { } dots && chat.Messages.Children.IndexOf(dots) is >= 0 and var i ? i : chat.Messages.Children.Count;
        chat.Messages.Children.Insert(at, note);
    }

    /// <summary>Why the AI that answers now takes no pictures; null when it does.</summary>
    async Task<string?> NoPicturesAsync()
    {
        if (AppPlatform.IsMobile && !UsesDeviceAi()) await CheckDeviceAiAsync();
        if (UsesDeviceAi()) return L("Die KI dieses Handys liest hier nur Text, keine Bilder. Mit einem eigenen API-Schlüssel geht es, bei Google AI Studio auch kostenlos (Einstellungen → KI).");
        if (UsesApi()) return null;
        if (_settings.AiEngine == AgentCli.Gemini) return L("Gemini CLI nimmt hier keine Bilder an, nur Dokumente mit Text. Mit einem Gemini-Schlüssel aus Google AI Studio geht es (Einstellungen → KI).");
        if (_settings.AiEngine != AgentCli.Ollama) return null;
        _ollama ??= new BibleStudy.Core.OllamaClient(_http);
        return await _ollama.SeesPicturesAsync(_settings.OllamaModel) ? null : L("Dieses Ollama-Modell versteht keine Bilder. Wähle ein Modell, das Bilder kann, zum Beispiel gemma3.");
    }
}
