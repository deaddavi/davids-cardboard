namespace DavidsCardboard.Server;

public sealed class ServerOptions
{
    public const string SectionName = "Server";

    /// <summary>Porta HTTP/WebSocket del companion PC.</summary>
    public int Port { get; set; } = 8765;

    /// <summary>Larghezza del frame inviato al visore; l'altezza segue l'aspetto dello schermo.</summary>
    public int StreamWidth { get; set; } = 960;

    /// <summary>
    /// Frame al secondo massimi dello streaming. La cattura DXGI è guidata dagli aggiornamenti
    /// dello schermo, quindi i frame vengono prodotti appena il contenuto cambia (entro questo tetto).
    /// </summary>
    public int StreamFps { get; set; } = 30;

    public int JpegQuality { get; set; } = 70;

    /// <summary>
    /// Codec di compressione predefinito (jpeg | bmp) quando non esiste ancora una scelta
    /// salvata dalla dashboard. Il codec attivo si cambia a runtime da POST /api/stream.
    /// </summary>
    public string StreamCodec { get; set; } = "jpeg";

    /// <summary>Percorso del codec salvato. Vuoto = %LOCALAPPDATA%\DavidsCardboard\stream.json.</summary>
    public string StreamPath { get; set; } = string.Empty;

    /// <summary>
    /// Alza la priorità del processo del server (High) e del thread di cattura/codifica
    /// (Highest): quando il gioco satura la CPU lo streaming non perde frame per scheduling.
    /// </summary>
    public bool HighPriority { get; set; } = true;

    /// <summary>
    /// Mostra l'icona del server nella system tray di Windows (doppio clic: dashboard;
    /// tasto destro: apri dashboard, stato streaming, pausa test binding, esci).
    /// </summary>
    public bool ShowTrayIcon { get; set; } = true;

    public bool EnableScreenStream { get; set; } = true;

    public bool EnableKeyboardHook { get; set; } = true;

    /// <summary>Installa l'hook globale del mouse (pulsanti e rotellina bindabili come i tasti).</summary>
    public bool EnableMouseHook { get; set; } = true;

    /// <summary>Se false (o se ViGEmBus manca) il server funziona comunque in modalità diagnostica.</summary>
    public bool UseVirtualGamepad { get; set; } = true;

    /// <summary>Muove il mouse del PC in base all'orientamento del telefono (opzionale, disattivo di default).</summary>
    public bool MouseLook { get; set; } = false;

    /// <summary>Pixel di movimento mouse per radiante di rotazione della testa.</summary>
    public double MouseLookGain { get; set; } = 900.0;

    /// <summary>Usa l'head tracking del telefono per inclinare lo stick destro analogico del gamepad virtuale.</summary>
    public bool HeadLook { get; set; } = true;

    /// <summary>Inclinazione della testa (gradi) che porta lo stick destro a fondo scala.</summary>
    public double HeadLookMaxAngleDegrees { get; set; } = 25.0;

    /// <summary>Zona morta centrale (gradi) attorno alla posizione di riposo della testa.</summary>
    public double HeadLookDeadzoneDegrees { get; set; } = 2.0;

    /// <summary>Percorso del profilo salvato. Vuoto = %LOCALAPPDATA%\DavidsCardboard\profile.json.</summary>
    public string ProfilePath { get; set; } = string.Empty;

    /// <summary>
    /// Solo per test/sviluppo: abilita POST /api/dev/input per simulare la pressione di tasti
    /// senza tastiera fisica. Tenere false in uso normale.
    /// </summary>
    public bool EnableDevInputApi { get; set; } = false;
}
