' David's Cardboard Server launcher.
' Starts DavidsCardboard.Server.exe in the background (no console window, the server
' lives in the system tray) and opens the web dashboard. If the server is already
' listening it only opens the dashboard.
' Usage: wscript launch-server.vbs [server-folder]
'        (without arguments the folder that contains this script is used)
Option Explicit

Dim shell, fso, here, serverDir, exePath, baseUrl
Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")
here = fso.GetParentFolderName(WScript.ScriptFullName)
If WScript.Arguments.Count > 0 Then
    serverDir = WScript.Arguments(0)
Else
    serverDir = here
End If
exePath = fso.BuildPath(serverDir, "DavidsCardboard.Server.exe")
baseUrl = "http://127.0.0.1:8765/"

Function IsServerUp()
    Dim request
    On Error Resume Next
    Set request = CreateObject("WinHttp.WinHttpRequest.5.1")
    request.SetTimeouts 300, 300, 300, 800
    request.Open "GET", baseUrl & "api/status", False
    request.Send
    IsServerUp = (Err.Number = 0) And (request.Status = 200)
    Err.Clear
    On Error GoTo 0
End Function

If Not fso.FileExists(exePath) Then
    MsgBox "DavidsCardboard.Server.exe non trovato in " & serverDir, vbCritical, "David's Cardboard"
    WScript.Quit 1
End If

Dim isUp, attempt
isUp = IsServerUp()
If Not isUp Then
    shell.CurrentDirectory = serverDir
    shell.Run """" & exePath & """", 0, False
    ' Attende che il server risponda (circa 15 secondi al massimo).
    For attempt = 1 To 50
        WScript.Sleep 300
        If IsServerUp() Then
            isUp = True
            Exit For
        End If
    Next
End If

If isUp Then
    shell.Run baseUrl, 1, False
Else
    MsgBox "Il server non risponde su " & baseUrl & vbCrLf & _
           "Controlla che la porta 8765 non sia gia' in uso.", vbExclamation, "David's Cardboard"
End If
