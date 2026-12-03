using TalkMe.Bench;

// TalkMe-Benchmark fuer Sprachmodelle.
//   fetch <ordner> <anzahl>          deutsche Testsaetze laden
//   run <modell-id> <ordner>         ein Modell messen (Fehlerquote, Tempo, RAM) - je Modell eigener Prozess
var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TalkMe", "bench", "mls-de");
switch (args.FirstOrDefault())
{
    case "fetch":
        await Fetch.Run(args.Length > 1 ? args[1] : dataDir, args.Length > 2 ? int.Parse(args[2]) : 60);
        break;
    case "run":
        return Runner.Run(args[1], args.Length > 2 ? args[2] : dataDir);
    case "polish": // polish <fixtures> [echte-diktate.txt] [Behutsam|Stark]: Regel-Glaettung, Vorher/Nachher
        return PolishBench.Run(args[1], args.Length > 2 ? args[2] : null,
            args.Length > 3 && Enum.TryParse<TalkMe.Core.PolishStyle>(args[3], out var st) ? st : TalkMe.Core.PolishStyle.Behutsam);
    case "wavs": // wavs <modellordner> <wav-ordner> <ausgabe>: eigene Aufnahmen mit einem Modell erkennen (lokal)
        return WavsBench.Run(args[1], args[2], args[3]);
    case "ki-vergleich": // ki-vergleich <datei> [Behutsam|Stark]: Regeln vs. KI (Datei: roh TAB soll je Zeile)
        return await KiVergleichBench.Run(args[1],
            args.Length > 2 && Enum.TryParse<TalkMe.Core.PolishStyle>(args[2], out var kiStil) ? kiStil : TalkMe.Core.PolishStyle.Behutsam);
    case "cloud-asr": // cloud-asr <wav-ordner> [ElevenLabs|OpenAI|Groq] [referenz.txt]: Wartezeit/Kosten eines Cloud-Erkenners (braucht Schluessel in Umgebungsvariable)
        return await CloudAsrBench.Run(args[1],
            args.Length > 2 && Enum.TryParse<TalkMe.Core.AsrProvider>(args[2], out var prov) ? prov : TalkMe.Core.AsrProvider.ElevenLabs,
            args.Length > 3 ? args[3] : null);
    case "live": // wie run, aber gestueckelt wie in der App
        Runner.Live = true;
        return Runner.Run(args[1], args.Length > 2 ? args[2] : dataDir);
    default:
        Console.WriteLine("fetch [ordner] [anzahl] | run <modell-id> [ordner] | polish <fixtures> | ki-vergleich <datei> | cloud-asr <wav-ordner> [Anbieter] [referenz.txt]");
        break;
}
return 0;
