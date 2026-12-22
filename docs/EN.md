# Turna for Windows

Turna is a standalone, driver-free HTTPS relay for selected sites on Windows. It checks Discord’s API, WebSocket handshake, image CDN and update server separately. A failed check on one service does not block another.

**[Download the Windows x64 preview](https://github.com/ShingaDev/Turna/releases/tag/v0.1.0-preview.1)** · [Türkçe](../README.md) · [MIT](../LICENSE)

![Turna session with five successful checks](images/connected.png)

## Run

1. Compare the ZIP checksum to `SHA256SUMS.txt` and extract the files. The preview is unsigned and includes the .NET runtime.
2. Run `Turna.exe` as a regular user. The Windows interface is in Turkish.
3. Choose Discord, Roblox Web or **Özel site** for an exact host. Select **Oturumu başlat** to start.
4. Choose **Web** for a separate Edge or Chrome profile, or **Uygulamayı aç** for the installed Discord client. Exit an already running Discord client first.
5. Check **Ölçümler** for results and export a redacted PNG or JSON. Close the launched windows and use **Oturumu durdur** to stop.

## What changes

Turna binds to IPv4 loopback on port 17653. It does not install a driver or service, change system DNS, install certificates or alter firewall settings. A PAC script limits browser routing to the selected domains. The experimental desktop launcher uses an explicit HTTP proxy with a restricted host list. Local programs can use the same listener while it is running.

The first attempt uses the system path. On connection failure the selected resolver can receive the hostname over HTTPS. Settings include Cloudflare, Google or system only. A route can split the first TLS handshake into two records or two TCP writes without changing the handshake data. The end client still validates the server certificate.

Neither UDP voice nor the Roblox game client is supported. Turna does not hide your IP or guarantee access. The separate browser profile may retain cookies in `%LOCALAPPDATA%\Turna\Browser`. The app never uploads diagnostics. A local comparison found similar request times to GoodbyeDPI on one network. No general latency advantage has been demonstrated.

## Build

Use Windows, the .NET 10 SDK and PowerShell 7.2 or newer.

```powershell
dotnet build Turna.slnx -c Release
dotnet run --project tests/Turna.Tests -c Release
./scripts/package.ps1
```

The [test guide](OLCUM.md) lists opt-in live checks and the latency protocol. The default test suite runs locally.
