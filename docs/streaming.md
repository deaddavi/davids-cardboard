# Low-latency streaming

The capture-and-send pipeline is inspired by low-latency streaming tools such as Parsec, Sunshine/Moonlight, RustDesk and scrcpy.

## Pipeline

1. **DXGI Desktop Duplication capture** (`Streaming/ScreenFrameCapturer.cs`). The desktop frame stays in video memory; a **D3D11 VideoProcessor** resizes it on the GPU straight to `StreamWidth` × proportional height (default 960×600 for a 1680×1050 desktop), then a staging texture copies only the already downscaled image back to RAM. The hardware cursor (which DXGI does not include) is drawn on top of the frame, and encoding is JPEG via GDI+ (quality 70, about 40 KB per frame). If duplication is unavailable (for example an RDP/headless session) the server automatically falls back to **GDI `StretchBlt`** with `COLORONCOLOR` and, as a last resort, GDI+. A runtime DXGI error (locked desktop, resolution change) triggers re-initialisation and then the fallback.
2. **Content-driven capture.** The `StreamBroadcaster` loop runs on a **dedicated thread at `Highest` priority** (the server process itself is at **High** priority, configurable with `Server:HighPriority`), uses a high-resolution timer (`timeBeginPeriod(1)`) and polls DXGI without blocking on every tick. When the screen changes it captures and encodes immediately; when the screen is static it resends the last ready frame without re-encoding. Sent frames remain capped at `StreamFps` (default 30). This keeps the capture/encode tick on schedule even when a game saturates the cores.
3. **Codec selectable from the dashboard** (panel **Compressione streaming**, `GET/POST /api/stream`, stored in `stream.json`). `jpeg` (GDI+ quality 70, ~40 KB per frame) or uncompressed `bmp` (pixel copy, ~0.3–0.6 ms per frame versus ~2.5–3.5 ms for JPEG, but ~1.5–2 MB per frame, i.e. 45–60 MB/s at 30 fps: suitable only for Ethernet or 5 GHz Wi-Fi). Switching is immediate and does not require reconnecting the viewer: `ScreenFrameCapturer` re-encodes the last frame in the new format, and the Android app decodes both automatically (JPEG or BMP, recognised by magic bytes). The dashboard shows the active codec, fps, KB per frame and estimated Mbps.
4. **No-queue delivery.** Every WebSocket session has a channel of **capacity 1 with `DropOldest`** and a dedicated send loop (`ClientHub`): the broadcaster never blocks on a slow phone, old frames are discarded and the latest available frame is always sent, with no backlog on the TCP socket.
5. **Viewer side.** The app decodes to `RGB_565` off the main thread, uses a `DROP_OLDEST` frame buffer, reads the frame state during drawing, and does not recompose the HUD on every frame.

The binary protocol is unchanged by the codec choice: **one frame per WebSocket binary message**.

## Codecs

| Codec | Token | Frame size | Encode cost (dev PC) | Bandwidth at 30 fps | When to use |
|---|---|---|---|---|---|
| JPEG (default) | `jpeg` | ~40 KB | ~2.5–3.5 ms | a few Mbps | Default; works on 2.4 GHz Wi-Fi. |
| BMP (uncompressed) | `bmp` | ~1.5–2 MB | ~0.3–0.6 ms | 45–60 MB/s | CPU-bound scenarios on Ethernet or 5 GHz Wi-Fi only. |

Related configuration: `StreamWidth`, `StreamFps`, `JpegQuality`, `StreamCodec`, `StreamPath`, `HighPriority`, `EnableScreenStream` — see [Server configuration](server.md#configuration).

## Measurements on the development PC

Development machine: Intel Core i7-6600U, Intel HD Graphics 520, Windows 11 Pro, screen 1680×1050 streamed at 960×600 with JPEG quality 70.

| Stage | Time per frame |
|---|---|
| Original GDI+ capture | ~107 ms |
| GDI `StretchBlt` | ~34.5 ms |
| DXGI pipeline (GPU blit 5.4 ms + readback 0.8 ms + JPEG 2.4 ms) | **~8.6 ms** |

In real streaming the server sustains **30 fps** (measured 30.3 fps, median interval 32.9 ms, p95 36.4 ms, first frame ~34 ms) with about 7 % CPU on 4 logical cores.

The remaining bottleneck is no longer capture but JPEG transport over WebSocket/TCP and decoding on the phone. The next step towards lower latency (into the 35–70 ms end-to-end range of scrcpy) would be hardware H.264/HEVC encoding over UDP.

## Notes and limits

- The stream is the whole desktop, scaled proportionally to `StreamWidth`; the Android viewer fits it into each eye's area without cropping up to 100 % SBS scale, and centre-crops above 100 % (see [SBS size and distance](android-app.md#sbs-size-and-distance)).
- Single-monitor capture on the primary desktop; DXGI Desktop Duplication requires a normal interactive desktop session.
- Latency is dominated by the phone's Wi-Fi link when it is slow or unstable. The viewer HUD shows a **Rete xx ms** pill (WebSocket ping/pong round trip): green under 40 ms, yellow up to 90 ms, red above.
- With no connected viewers the capture loop does not send frames; content changes are still tracked cheaply.
