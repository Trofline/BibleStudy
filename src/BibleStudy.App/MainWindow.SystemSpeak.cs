#if !MOBILE
using System.Globalization;
using BibleStudy.Core;
using BibleStudy.Core.Models;

namespace BibleStudy.App;

/// <summary>Reading aloud on a Mac and under Linux, with the voice of the system (see <see cref="SystemVoice"/>); the bar and the light on the verse are the same as on Windows.</summary>
public partial class MainWindow
{
    CancellationTokenSource? _systemPiece;   // the piece that is spoken now: cancelled alone when only the speed changes
    List<SystemVoice.Voice>? _systemVoices;
    double _systemPace = 14;                 // letters a second at normal speed, corrected with every piece

    async Task SpeakSystemAsync(string text, CultureInfo? culture, TranslationInfo t)
    {
        if (SystemVoice.Find() is not { } engine)
        {
            StatusText.Text = L("Zum Vorlesen fehlt das kostenlose Programm espeak-ng. Installiere es im Terminal, zum Beispiel mit „sudo apt install espeak-ng“.");
            SpeakBtn.IsChecked = false;
            return;
        }
        var cts = _voiceCts = new CancellationTokenSource();
        var ct = cts.Token;
        _systemPiece = null;   // that of an earlier reading is over
        _speakFull = text; _speakAbs = 0; _speakNatural = false; _speakRestart = false;
        ShowBarMode(true); AudioBar.IsVisible = true; SpeakBtn.IsChecked = true;
        try
        {
            _systemVoices ??= await SystemVoice.VoicesAsync(engine, ct);
            var language = culture?.TwoLetterISOLanguageName ?? t.Language;
            var voice = SystemVoice.Choose(_systemVoices, language);
            if (voice is null && engine.Kind != SystemVoice.Kind.SpeechDispatcher) StatusText.Text = L("Keine Stimme für {0} installiert; es wird die Standardstimme genutzt.", LangLabel(t.LanguageName));
            var from = 0;
            while (from < text.Length)
            {
                var rest = text[from..];
                var chunks = NaturalVoice.Chunks(rest, 200);
                var starts = ChunkStarts(rest, chunks);
                var restart = false;
                for (var i = 0; i < chunks.Count && !restart; i++)
                {
                    using var piece = _systemPiece = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    var begin = from + starts[i];
                    var pace = _systemPace * SystemVoice.WordsPerMinute(_settings.SpeakRate) / SystemVoice.WordsPerMinute(0);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    var speaking = SystemVoice.SpeakAsync(engine, voice?.Name, language, _settings.SpeakRate, chunks[i], piece.Token);
                    // these voices do not say where they are: guessed from the time, never beyond the piece
                    while (await Task.WhenAny(speaking, Task.Delay(150, CancellationToken.None)) != speaking)
                        if (!piece.IsCancellationRequested) _speakAbs = begin + (int)Math.Min(chunks[i].Length - 1, clock.Elapsed.TotalSeconds * pace);
                    try { await speaking; }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { restart = true; }   // another speed: on from the word where it was
                    if (!restart && chunks[i].Length > 60 && clock.Elapsed.TotalSeconds > 1)
                        _systemPace = Math.Clamp(_systemPace * (chunks[i].Length / clock.Elapsed.TotalSeconds) / pace, 5, 40);
                }
                if (!restart) break;
                from = Math.Clamp(_speakAbs, from, text.Length);
                while (from > 0 && from < text.Length && !char.IsWhiteSpace(text[from - 1])) from--;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { StatusText.Text = L("Vorlesen nicht möglich: ") + NetError.Describe(ex); }
        finally
        {
            if (_voiceCts == cts)
            {
                _voiceCts = null; _systemPiece = null;
                SpeakBtn.IsChecked = false; AudioBar.IsVisible = false; _speechMode = false;
                LiveReadingSoon();
            }
        }
    }
}
#endif
