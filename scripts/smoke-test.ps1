# Smoke test end-to-end del server David's Cardboard.
# Richiede il server in esecuzione con l'endpoint di sviluppo abilitato:
#   $env:Server__EnableDevInputApi = 'true'; .\DavidsCardboard.Server.exe
# Uso:  powershell -ExecutionPolicy Bypass -File scripts\smoke-test.ps1
param(
    [string]$BaseUrl = 'http://127.0.0.1:8765'
)

$ErrorActionPreference = 'Stop'
$script:failures = 0
$script:checks = 0

function Assert-True {
    param([bool]$Condition, [string]$Message)
    $script:checks++
    if ($Condition) {
        Write-Host "  [OK]   $Message" -ForegroundColor Green
    } else {
        Write-Host "  [FAIL] $Message" -ForegroundColor Red
        $script:failures++
    }
}

function Assert-Near {
    param([double]$Actual, [double]$Expected, [double]$Tolerance, [string]$Message)
    $ok = [math]::Abs($Actual - $Expected) -le $Tolerance
    Assert-True $ok ("$Message (atteso $Expected, ottenuto $Actual)")
}

function Send-Input {
    param([string]$Token, [bool]$Down)
    $body = @{ token = $Token; down = $Down } | ConvertTo-Json -Compress
    Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/dev/input" -ContentType 'application/json' -Body $body
}

function Reset-Profile {
    Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/profile/reset" -ContentType 'application/json' -Body '{}' | Out-Null
}

function Get-ActiveActions {
    param($Snapshot)
    return @($Snapshot.activeActions)
}

Write-Host "== David's Cardboard - smoke test su $BaseUrl ==" -ForegroundColor Cyan

# --- Disponibilita' ---------------------------------------------------------
try {
    $status = Invoke-RestMethod -Uri "$BaseUrl/api/status" -TimeoutSec 5
} catch {
    Write-Host "Server non raggiungibile su $BaseUrl. Avvialo prima di eseguire il test." -ForegroundColor Red
    exit 2
}
Assert-True ($status.version -ne $null -and "$($status.version)".Length -gt 0) "GET /api/status risponde (versione $($status.version))"
Assert-True ($status.keyboardHookActive -eq $true) "Hook tastiera globale attivo"
Assert-True ($status.mouseHookActive -eq $true) "Hook mouse globale attivo"
Assert-True ($status.streamingEnabled -eq $true) "Stream schermo attivo ($($status.frameWidth)x$($status.frameHeight))"
Write-Host "  Gamepad virtuale disponibile: $($status.gamepadAvailable) $(if (-not $status.gamepadAvailable) { '(modalita diagnostica: ViGEmBus assente)' } else { '' })"

try {
    Send-Input -Token 'KeyW' -Down $false | Out-Null
} catch {
    Write-Host "POST /api/dev/input non disponibile: avvia il server con Server__EnableDevInputApi=true." -ForegroundColor Red
    exit 2
}

try {
    Reset-Profile

    # --- Stick sinistro: WASD -------------------------------------------------
    Write-Host "-- Stick sinistro (WASD) --"
    $s = Send-Input -Token 'KeyW' -Down $true
    Assert-Near $s.gamepad.leftStickY 1.0 0.0001 "W -> stick sinistro Y = +1"
    Assert-Near $s.gamepad.leftStickX 0.0 0.0001 "W -> stick sinistro X = 0"
    Assert-True ((Get-ActiveActions $s) -contains 'MoveForward') "W -> azione MoveForward attiva"

    $s = Send-Input -Token 'KeyD' -Down $true
    Assert-Near $s.gamepad.leftStickX 0.7071 0.0002 "W+D -> X normalizzato a 0.7071"
    Assert-Near $s.gamepad.leftStickY 0.7071 0.0002 "W+D -> Y normalizzato a 0.7071"

    $s = Send-Input -Token 'KeyW' -Down $false
    $s = Send-Input -Token 'KeyD' -Down $false
    Assert-Near $s.gamepad.leftStickX 0.0 0.0001 "Rilascio di W e D -> stick a zero"

    $s = Send-Input -Token 'KeyA' -Down $true
    Assert-Near $s.gamepad.leftStickX -1.0 0.0001 "A -> stick sinistro X = -1"
    $s = Send-Input -Token 'KeyS' -Down $true
    Assert-Near $s.gamepad.leftStickX -0.7071 0.0002 "A+S -> X = -0.7071"
    Assert-Near $s.gamepad.leftStickY -0.7071 0.0002 "A+S -> Y = -0.7071"
    $s = Send-Input -Token 'KeyA' -Down $false
    $s = Send-Input -Token 'KeyS' -Down $false

    $s = Send-Input -Token 'ArrowUp' -Down $true
    Assert-Near $s.gamepad.leftStickY 1.0 0.0001 "Freccia su (duplicato di W) -> Y = +1"
    $s = Send-Input -Token 'ArrowUp' -Down $false

    $s = Send-Input -Token 'KeyW' -Down $true
    $s = Send-Input -Token 'KeyS' -Down $true
    Assert-Near $s.gamepad.leftStickY 0.0 0.0001 "W+S -> forze opposte si annullano"
    $s = Send-Input -Token 'KeyW' -Down $false
    $s = Send-Input -Token 'KeyS' -Down $false

    # --- Pulsanti e grilletti --------------------------------------------------
    Write-Host "-- Pulsanti e grilletti --"
    $buttons = @(
        @{ Token = 'Space';       Action = 'Jump';     Prop = 'a';            Value = $true  },
        @{ Token = 'ControlLeft'; Action = 'Crouch';   Prop = 'b';            Value = $true  },
        @{ Token = 'KeyE';        Action = 'Interact'; Prop = 'x';            Value = $true  },
        @{ Token = 'KeyR';        Action = 'Reload';   Prop = 'y';            Value = $true  },
        @{ Token = 'KeyF';        Action = 'Fire';     Prop = 'rightTrigger'; Value = 1.0    },
        @{ Token = 'KeyQ';        Action = 'Aim';      Prop = 'leftTrigger';  Value = 1.0    },
        @{ Token = 'ShiftLeft';   Action = 'Sprint';   Prop = 'leftShoulder'; Value = $true  },
        @{ Token = 'Escape';      Action = 'Pause';    Prop = 'start';        Value = $true  }
    )
    foreach ($b in $buttons) {
        $snap = Send-Input -Token $b.Token -Down $true
        $actual = $snap.gamepad.($b.Prop)
        Assert-True (($actual -eq $b.Value)) "$($b.Token) -> $($b.Action) -> gamepad.$($b.Prop) = $($b.Value)"
        Assert-True ((Get-ActiveActions $snap) -contains $b.Action) "$($b.Token) -> azione $($b.Action) attiva"
        $snap = Send-Input -Token $b.Token -Down $false
        $released = $snap.gamepad.($b.Prop)
        $cleared = if ($b.Value -is [bool]) { $released -eq $false } else { $released -eq 0 }
        Assert-True $cleared "Rilascio $($b.Token) -> gamepad.$($b.Prop) azzerato"
    }

    # --- Modifica profilo: spostamento tasto e look ---------------------------
    Write-Host "-- Profilo e look --"
    $profile = Invoke-RestMethod -Uri "$BaseUrl/api/profile"
    $profile.bindings.LookRight = @('KeyL')
    $profile.bindings.LookUp = @('KeyI')
    $body = $profile | ConvertTo-Json -Depth 6
    $saved = Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/profile" -ContentType 'application/json' -Body $body
    Assert-True (($saved.bindings.LookRight -join ',') -eq 'KeyL') "PUT /api/profile: LookRight = KeyL"

    $s = Send-Input -Token 'KeyL' -Down $true
    Assert-Near $s.gamepad.rightStickX 1.0 0.0001 "LookRight (KeyL) -> stick destro X = +1 con sensibilita 1.0"
    Assert-True ((Get-ActiveActions $s) -contains 'LookRight') "LookRight attivo"
    $s = Send-Input -Token 'KeyL' -Down $false

    # Sensibilita 0.5
    $profile.settings.lookSensitivity = 0.5
    $null = Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/profile" -ContentType 'application/json' -Body ($profile | ConvertTo-Json -Depth 6)
    $s = Send-Input -Token 'KeyI' -Down $true
    Assert-Near $s.gamepad.rightStickY 0.5 0.0001 "LookUp con sensibilita 0.5 -> stick destro Y = +0.5"
    $s = Send-Input -Token 'KeyI' -Down $false

    # invertY
    $profile.settings.invertY = $true
    $null = Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/profile" -ContentType 'application/json' -Body ($profile | ConvertTo-Json -Depth 6)
    $s = Send-Input -Token 'KeyI' -Down $true
    Assert-Near $s.gamepad.rightStickY -0.5 0.0001 "invertY=true -> LookUp restituisce stick destro Y = -0.5"
    $s = Send-Input -Token 'KeyI' -Down $false

    # Tasto spostato: KeyL passa da LookRight a Fire
    $profile.settings.invertY = $false
    $profile.settings.lookSensitivity = 1.0
    $profile.bindings.Fire = @('KeyF', 'KeyL')
    $profile.bindings.LookRight = @()
    $null = Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/profile" -ContentType 'application/json' -Body ($profile | ConvertTo-Json -Depth 6)
    $s = Send-Input -Token 'KeyL' -Down $true
    Assert-True ($s.gamepad.rightTrigger -eq 1.0) "KeyL riassegnato -> Fire (rightTrigger = 1)"
    Assert-True (-not ((Get-ActiveActions $s) -contains 'LookRight')) "KeyL non attiva piu' LookRight"
    $s = Send-Input -Token 'KeyL' -Down $false

    # Profilo non valido -> 400 con elenco errori
    $invalid = '{"schemaVersion":1,"name":"Test","bindings":{"MoveForward":["KeyW","KeyW"]},"settings":{"deadzone":0.12,"lookSensitivity":1.0,"invertY":false,"suppressBoundKeys":true}}'
    $badStatus = 0
    try {
        Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/profile" -ContentType 'application/json' -Body $invalid | Out-Null
    } catch {
        $badStatus = [int]$_.Exception.Response.StatusCode
    }
    Assert-True ($badStatus -eq 400) "PUT profilo con tasto duplicato -> HTTP 400"

    # --- Binding mouse (pulsanti e rotellina) ----------------------------------
    Write-Host "-- Binding mouse --"
    $profile = Invoke-RestMethod -Uri "$BaseUrl/api/profile"
    $profile.bindings.Jump = @('Space', 'MouseLeft')
    $profile.bindings.Crouch = @('ControlLeft', 'MouseMiddle')
    $profile.bindings.Interact = @('KeyE', 'MouseBack')
    $profile.bindings.Reload = @('KeyR', 'WheelUp')
    $profile.bindings.Fire = @('KeyF', 'MouseRight')
    $profile.bindings.Aim = @('KeyQ', 'WheelDown')
    $profile.bindings.Sprint = @('ShiftLeft', 'MouseForward')
    $profile.bindings.LookLeft = @('WheelLeft')
    $profile.bindings.LookRight = @('WheelRight')
    $savedMouse = Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/profile" -ContentType 'application/json' -Body ($profile | ConvertTo-Json -Depth 6)
    Assert-True (($savedMouse.bindings.Jump -join ',') -eq 'Space,MouseLeft') "PUT /api/profile: Jump include MouseLeft"
    Assert-True (($savedMouse.bindings.LookRight -join ',') -eq 'WheelRight') "PUT /api/profile: LookRight = WheelRight"

    $mouseButtons = @(
        @{ Token = 'MouseLeft';    Action = 'Jump';      Prop = 'a';            Value = $true  },
        @{ Token = 'MouseMiddle';  Action = 'Crouch';    Prop = 'b';            Value = $true  },
        @{ Token = 'MouseBack';    Action = 'Interact';  Prop = 'x';            Value = $true  },
        @{ Token = 'WheelUp';      Action = 'Reload';    Prop = 'y';            Value = $true  },
        @{ Token = 'MouseRight';   Action = 'Fire';      Prop = 'rightTrigger'; Value = 1.0    },
        @{ Token = 'WheelDown';    Action = 'Aim';       Prop = 'leftTrigger';  Value = 1.0    },
        @{ Token = 'MouseForward'; Action = 'Sprint';    Prop = 'leftShoulder'; Value = $true  },
        @{ Token = 'WheelLeft';    Action = 'LookLeft';  Prop = 'rightStickX';  Value = -1.0   },
        @{ Token = 'WheelRight';   Action = 'LookRight'; Prop = 'rightStickX';  Value = 1.0    }
    )
    foreach ($b in $mouseButtons) {
        $snap = Send-Input -Token $b.Token -Down $true
        $actual = $snap.gamepad.($b.Prop)
        Assert-True (($actual -eq $b.Value)) "$($b.Token) -> $($b.Action) -> gamepad.$($b.Prop) = $($b.Value)"
        Assert-True ((Get-ActiveActions $snap) -contains $b.Action) "$($b.Token) -> azione $($b.Action) attiva"
        $snap = Send-Input -Token $b.Token -Down $false
        $released = $snap.gamepad.($b.Prop)
        $cleared = if ($b.Value -is [bool]) { $released -eq $false } else { $released -eq 0 }
        Assert-True $cleared "Rilascio $($b.Token) -> gamepad.$($b.Prop) azzerato"
    }

    $invalidMouse = '{"schemaVersion":1,"name":"Test","bindings":{"Fire":["KeyF","MouseSide"]},"settings":{"deadzone":0.12,"lookSensitivity":1.0,"invertY":false,"suppressBoundKeys":true}}'
    $badMouseStatus = 0
    try {
        Invoke-RestMethod -Method Put -Uri "$BaseUrl/api/profile" -ContentType 'application/json' -Body $invalidMouse | Out-Null
    } catch {
        $badMouseStatus = [int]$_.Exception.Response.StatusCode
    }
    Assert-True ($badMouseStatus -eq 400) "PUT profilo con token mouse sconosciuto -> HTTP 400"

    $badDevMouse = 0
    try {
        Send-Input -Token 'MouseSide' -Down $true | Out-Null
    } catch {
        $badDevMouse = [int]$_.Exception.Response.StatusCode
    }
    Assert-True ($badDevMouse -eq 400) "POST /api/dev/input con token mouse sconosciuto -> HTTP 400"

    # --- Modalita' capture -------------------------------------------------------
    Write-Host "-- Modalita' capture --"
    $capOn = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/capture" -ContentType 'application/json' -Body '{"active":true}'
    Assert-True ($capOn.active -eq $true) "POST /api/capture {active:true} -> attiva"
    $capOff = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/capture" -ContentType 'application/json' -Body '{"active":false}'
    Assert-True ($capOff.active -eq $false) "POST /api/capture {active:false} -> disattiva"

    # --- WebSocket client: stato, frame JPEG, look ---------------------------
    Write-Host "-- WebSocket (role=client) --"
    Reset-Profile
    $ws = [System.Net.WebSockets.ClientWebSocket]::new()
    $cts = [System.Threading.CancellationTokenSource]::new(20000)
    try {
        $null = $ws.ConnectAsync([Uri]'ws://127.0.0.1:8765/ws?role=client', $cts.Token).GetAwaiter().GetResult()
        Assert-True ($ws.State -eq [System.Net.WebSockets.WebSocketState]::Open) "Handshake WebSocket riuscito"

        $buffer = [byte[]]::new(262144)
        $sawState = $false
        $sawFrame = $false
        $stateHasMoveForward = $false
        $frameBytes = 0
        $deadline = [DateTime]::UtcNow.AddSeconds(4)

        # appena connesso il server invia subito lo stato; poi arriva un frame JPEG
        while ([DateTime]::UtcNow -lt $deadline -and (-not ($sawState -and $sawFrame))) {
            $segment = [ArraySegment[byte]]::new($buffer)
            $receiveTask = $ws.ReceiveAsync($segment, $cts.Token)
            if (-not $receiveTask.Wait(1500)) { continue }
            $result = $receiveTask.Result
            if ($result.MessageType -eq [System.Net.WebSockets.WebSocketMessageType]::Close) { break }
            if ($result.MessageType -eq [System.Net.WebSockets.WebSocketMessageType]::Text) {
                $text = [System.Text.Encoding]::UTF8.GetString($buffer, 0, $result.Count)
                if ($text -match '"type"\s*:\s*"state"') {
                    $sawState = $true
                    if ($text -match '"profile"') { $stateHasMoveForward = $true }
                }
            } elseif ($result.MessageType -eq [System.Net.WebSockets.WebSocketMessageType]::Binary) {
                $frameBytes = $result.Count
                if ($buffer[0] -eq 0xFF -and $buffer[1] -eq 0xD8) { $sawFrame = $true }
            }
        }
        Assert-True $sawState "Il server invia il messaggio JSON di stato alla connessione"
        Assert-True $stateHasMoveForward "Lo stato contiene il profilo del server"
        Assert-True $sawFrame "Ricevuto un frame JPEG (magic FF D8, $frameBytes byte nel primo pacchetto)"

        function Receive-StateWhere {
            param($Socket, [byte[]]$Buf, $Token, [scriptblock]$Predicate, [int]$TimeoutSeconds = 4)
            $whereDeadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
            while ([DateTime]::UtcNow -lt $whereDeadline) {
                $receiveTask = $Socket.ReceiveAsync([ArraySegment[byte]]::new($Buf), $Token)
                if (-not $receiveTask.Wait(1000)) { continue }
                $result = $receiveTask.Result
                if ($result.MessageType -eq [System.Net.WebSockets.WebSocketMessageType]::Close) { return $null }
                if ($result.MessageType -ne [System.Net.WebSockets.WebSocketMessageType]::Text) { continue }
                $text = [System.Text.Encoding]::UTF8.GetString($Buf, 0, $result.Count)
                if ($text -notmatch '"type"\s*:\s*"state"') { continue }
                $parsed = $text | ConvertFrom-Json
                if (& $Predicate $parsed) { return $parsed }
            }
            return $null
        }

        # Head tracking -> stick destro analogico (Server:HeadLook=true di default, MouseLook=false).
        $stLook = Invoke-RestMethod -Uri "$BaseUrl/api/status"
        Assert-True ($stLook.headLookEnabled -eq $true) "GET /api/status espone headLookEnabled = true"
        Assert-True ($stLook.mouseLookEnabled -eq $false) "GET /api/status espone mouseLookEnabled = false (mouse look opt-in)"

        # dx/dy = 13.5 gradi: con deadzone 2 gradi e fondo scala 25 gradi lo stick destro va a +0.5 / -0.5.
        $look = [System.Text.Encoding]::UTF8.GetBytes('{"type":"look","dx":0.235619449,"dy":-0.235619449}')
        $null = $ws.SendAsync([ArraySegment[byte]]::new($look), [System.Net.WebSockets.WebSocketMessageType]::Text, $true, $cts.Token).GetAwaiter().GetResult()
        $lookState = Receive-StateWhere -Socket $ws -Buf $buffer -Token $cts.Token -Predicate {
            param($m)
            [math]::Abs([double]$m.snapshot.gamepad.rightStickX - 0.5) -lt 0.0005 -and
            [math]::Abs([double]$m.snapshot.gamepad.rightStickY + 0.5) -lt 0.0005
        }
        $lookX = if ($null -ne $lookState) { [double]$lookState.snapshot.gamepad.rightStickX } else { [double]::NaN }
        $lookY = if ($null -ne $lookState) { [double]$lookState.snapshot.gamepad.rightStickY } else { [double]::NaN }
        Assert-Near $lookX 0.5 0.0005 "Messaggio look (13.5 gradi a destra) -> stick destro X = +0.5"
        Assert-Near $lookY -0.5 0.0005 "Messaggio look (13.5 gradi in giu') -> stick destro Y = -0.5"
        Assert-True ($ws.State -eq [System.Net.WebSockets.WebSocketState]::Open) "Messaggio look accettato, socket ancora aperto"

        # Senza nuovi movimenti, dopo ~150 ms lo stick torna da solo al centro (auto-recenter).
        $autoCenterState = Receive-StateWhere -Socket $ws -Buf $buffer -Token $cts.Token -Predicate {
            param($m)
            [double]$m.snapshot.gamepad.rightStickX -eq 0.0 -and [double]$m.snapshot.gamepad.rightStickY -eq 0.0
        }
        $autoCenterX = if ($null -ne $autoCenterState) { [double]$autoCenterState.snapshot.gamepad.rightStickX } else { [double]::NaN }
        $autoCenterY = if ($null -ne $autoCenterState) { [double]$autoCenterState.snapshot.gamepad.rightStickY } else { [double]::NaN }
        Assert-Near $autoCenterX 0.0 0.0005 "Auto-recenter dopo la sosta -> stick destro X = 0"
        Assert-Near $autoCenterY 0.0 0.0005 "Auto-recenter dopo la sosta -> stick destro Y = 0"

        # Un nuovo look riparte dal centro: stessa inclinazione -> +0.5 / -0.5, non +1.0.
        $look2 = [System.Text.Encoding]::UTF8.GetBytes('{"type":"look","dx":0.235619449,"dy":-0.235619449}')
        $null = $ws.SendAsync([ArraySegment[byte]]::new($look2), [System.Net.WebSockets.WebSocketMessageType]::Text, $true, $cts.Token).GetAwaiter().GetResult()
        $relookState = Receive-StateWhere -Socket $ws -Buf $buffer -Token $cts.Token -Predicate {
            param($m)
            [math]::Abs([double]$m.snapshot.gamepad.rightStickX - 0.5) -lt 0.0005 -and
            [math]::Abs([double]$m.snapshot.gamepad.rightStickY + 0.5) -lt 0.0005
        }
        $relookX = if ($null -ne $relookState) { [double]$relookState.snapshot.gamepad.rightStickX } else { [double]::NaN }
        $relookY = if ($null -ne $relookState) { [double]$relookState.snapshot.gamepad.rightStickY } else { [double]::NaN }
        Assert-Near $relookX 0.5 0.0005 "Dopo l'auto-recenter un nuovo look riparte dal centro: X = +0.5"
        Assert-Near $relookY -0.5 0.0005 "Dopo l'auto-recenter un nuovo look riparte dal centro: Y = -0.5"

        # lookRecenter riporta subito la posa al centro: stick destro a zero.
        $recenter = [System.Text.Encoding]::UTF8.GetBytes('{"type":"lookRecenter"}')
        $null = $ws.SendAsync([ArraySegment[byte]]::new($recenter), [System.Net.WebSockets.WebSocketMessageType]::Text, $true, $cts.Token).GetAwaiter().GetResult()
        $recenterState = Receive-StateWhere -Socket $ws -Buf $buffer -Token $cts.Token -Predicate {
            param($m)
            [double]$m.snapshot.gamepad.rightStickX -eq 0.0 -and [double]$m.snapshot.gamepad.rightStickY -eq 0.0
        }
        $recenterX = if ($null -ne $recenterState) { [double]$recenterState.snapshot.gamepad.rightStickX } else { [double]::NaN }
        $recenterY = if ($null -ne $recenterState) { [double]$recenterState.snapshot.gamepad.rightStickY } else { [double]::NaN }
        Assert-Near $recenterX 0.0 0.0005 "lookRecenter -> stick destro X = 0"
        Assert-Near $recenterY 0.0 0.0005 "lookRecenter -> stick destro Y = 0"

        # Ping del client -> il server risponde con pong
        $ping = [System.Text.Encoding]::UTF8.GetBytes('{"type":"ping"}')
        $null = $ws.SendAsync([ArraySegment[byte]]::new($ping), [System.Net.WebSockets.WebSocketMessageType]::Text, $true, $cts.Token).GetAwaiter().GetResult()
        $sawPong = $false
        $pongDeadline = [DateTime]::UtcNow.AddSeconds(3)
        while ([DateTime]::UtcNow -lt $pongDeadline -and -not $sawPong) {
            $receiveTask = $ws.ReceiveAsync([ArraySegment[byte]]::new($buffer), $cts.Token)
            if (-not $receiveTask.Wait(1000)) { continue }
            $result = $receiveTask.Result
            if ($result.MessageType -eq [System.Net.WebSockets.WebSocketMessageType]::Text) {
                $text = [System.Text.Encoding]::UTF8.GetString($buffer, 0, $result.Count)
                if ($text -match '"pong"') { $sawPong = $true }
            }
        }
        Assert-True $sawPong "Il server risponde al ping con pong"
        if ($ws.State -eq [System.Net.WebSockets.WebSocketState]::Open) {
            # I frame JPEG continuano ad arrivare: si chiude solo il canale di invio.
            $closeCts = [System.Threading.CancellationTokenSource]::new(2000)
            try {
                $null = $ws.CloseOutputAsync([System.Net.WebSockets.WebSocketCloseStatus]::NormalClosure, 'smoke-test', $closeCts.Token).GetAwaiter().GetResult()
            } catch { }
            $closeCts.Dispose()
        }
    } finally {
        $ws.Dispose()
        $cts.Dispose()
    }

    # --- Pausa del test dei binding ---------------------------------------------
    Write-Host "-- Pausa test dei binding --"
    $null = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/pause" -ContentType 'application/json' -Body '{"paused":false}'

    $s = Send-Input -Token 'KeyW' -Down $true
    Assert-Near $s.gamepad.leftStickY 1.0 0.0001 "Prima della pausa: W -> stick sinistro Y = +1"

    $p = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/pause" -ContentType 'application/json' -Body '{"paused":true}'
    Assert-True ($p.paused -eq $true) "POST /api/pause {paused:true} -> paused = true"
    $st = Invoke-RestMethod -Uri "$BaseUrl/api/status"
    Assert-True ($st.paused -eq $true) "GET /api/status espone paused = true"

    $s = Send-Input -Token 'KeyD' -Down $true
    Assert-Near $s.gamepad.leftStickY 0.0 0.0001 "In pausa: i tasti gia' premuti vengono rilasciati (stick a zero)"
    Assert-True ((Get-ActiveActions $s).Count -eq 0) "In pausa: nessuna azione attiva"
    $s = Send-Input -Token 'Space' -Down $true
    Assert-True ($s.gamepad.a -eq $false) "In pausa: /api/dev/input ignorato (Space non preme A)"

    $capPaused = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/capture" -ContentType 'application/json' -Body '{"active":true}'
    Assert-True ($capPaused.active -eq $false) "In pausa: la modalita' capture non si attiva"

    $badPause = 0
    try {
        Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/pause" -ContentType 'application/json' -Body 'not-json' | Out-Null
    } catch {
        $badPause = [int]$_.Exception.Response.StatusCode
    }
    Assert-True ($badPause -eq 400) "POST /api/pause con JSON non valido -> HTTP 400"

    $badPauseBody = 0
    try {
        Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/pause" -ContentType 'application/json' -Body '{"paused":"forse"}' | Out-Null
    } catch {
        $badPauseBody = [int]$_.Exception.Response.StatusCode
    }
    Assert-True ($badPauseBody -eq 400) "POST /api/pause con valore non booleano -> HTTP 400"

    $t = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/pause" -ContentType 'application/json' -Body '{}'
    Assert-True ($t.paused -eq $false) "POST /api/pause senza 'paused' inverte lo stato (pausa -> ripresa)"

    $s = Send-Input -Token 'KeyW' -Down $true
    Assert-Near $s.gamepad.leftStickY 1.0 0.0001 "Dopo la ripresa: W funziona di nuovo (Y = +1)"
    $s = Send-Input -Token 'KeyW' -Down $false

    $p = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/pause" -ContentType 'application/json' -Body '{"paused":true}'
    $t = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/pause" -ContentType 'application/json' -Body '{}'
    Assert-True ($p.paused -eq $true -and $t.paused -eq $false) "Toggle con {} da attivo a in pausa e ritorno"
    $st = Invoke-RestMethod -Uri "$BaseUrl/api/status"
    Assert-True ($st.paused -eq $false) "GET /api/status espone paused = false dopo la ripresa"

    $htmlPause = Invoke-WebRequest -Uri "$BaseUrl/" -UseBasicParsing
    Assert-True ($htmlPause.Content -match 'pauseBtn' -and $htmlPause.Content -match 'pauseBanner') "Dashboard: pulsante e banner di pausa presenti"
    $cssPause = Invoke-WebRequest -Uri "$BaseUrl/styles.css" -UseBasicParsing
    Assert-True ($cssPause.Content -match '\.pause-btn') "Dashboard: stili di pausa serviti"

    # --- Dashboard ---------------------------------------------------------------
    Write-Host "-- Dashboard --"
    $html = Invoke-WebRequest -Uri "$BaseUrl/" -UseBasicParsing
    Assert-True ($html.StatusCode -eq 200 -and $html.Content -match 'David') "GET / serve la dashboard web"
    $js = Invoke-WebRequest -Uri "$BaseUrl/app.js" -UseBasicParsing
    Assert-True ($js.StatusCode -eq 200 -and $js.Content -match 'resolveKeyCode') "GET /app.js serve lo script aggiornato"
    Assert-True ($html.Content -match 'chipMouse' -and $html.Content -match 'pulsante del mouse') "Dashboard: chip hook mouse e suggerimento mouse presenti"
    Assert-True ($js.Content -match 'MouseLeft' -and $js.Content -match 'WheelUp' -and $js.Content -match 'onCaptureMouseDown') "Dashboard: script con binding mouse e rotellina"
} finally {
    # Ripristina sempre la ripresa del test binding, il profilo predefinito e rilascia eventuali tasti premuti
    try { Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/pause" -ContentType 'application/json' -Body '{"paused":false}' | Out-Null } catch { }
    try { Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/capture" -ContentType 'application/json' -Body '{"active":false}' | Out-Null } catch { }
    foreach ($t in @(
        'KeyW','KeyA','KeyS','KeyD','ArrowUp','Space','ControlLeft','KeyE','KeyR','KeyF','KeyQ','ShiftLeft','Escape','KeyL','KeyI',
        'MouseLeft','MouseRight','MouseMiddle','MouseBack','MouseForward','WheelUp','WheelDown','WheelLeft','WheelRight')) {
        try { Send-Input -Token $t -Down $false | Out-Null } catch { }
    }
    try { Reset-Profile } catch { }
}

Write-Host ""
if ($script:failures -eq 0) {
    Write-Host "Tutti i $($script:checks) controlli superati." -ForegroundColor Green
    exit 0
} else {
    Write-Host "$($script:failures) controlli falliti su $($script:checks)." -ForegroundColor Red
    exit 1
}
