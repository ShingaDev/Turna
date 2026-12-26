# Turna for Windows

Turna launches Discord and reports when the updater, app and gateway respond. It checks each destination independently and refreshes the selected routes when the network changes.

[Download for Windows x64](https://github.com/ShingaDev/Turna/releases/download/v0.3.0-preview.1/Turna-0.3.0-preview.1-win-x64.zip) · [Release and checksum](https://github.com/ShingaDev/Turna/releases/tag/v0.3.0-preview.1) · [Türkçe](../README.md) · [MIT](../LICENSE)

![Turna connection screen](images/home.png)

## Start Discord

1. Extract the Windows x64 ZIP and run `Turna.exe` as a standard user. The unsigned preview includes its runtime. The interface is in Turkish.
2. Select **Discord’u aç**. If Discord is already running, quit it from the system tray. Turna waits up to 90 seconds for it to exit.
3. **Discord geçidi açık** means the dedicated desktop connection has received a reply from the gateway. Check the main window in Discord. Quit Discord before stopping the Turna session.

### If the updater keeps retrying

Leave Discord open. Select **Güncelleme takıldı** if available, then **Geçici onarımı başlat**. Review the Windows administrator prompt. This optional repair adds one marked `hosts` entry for `updates.discord.com` for up to three minutes. It applies to every user on the computer.

Choose **Geri al** to end the repair early. After an unexpected power loss use **Ayarlar → Geçici kaydı temizle** to remove the marked entry. An existing mapping for the host is left intact.

## Scope

- **Voice** tracks the connection to the voice server. Audio travels directly over UDP. The optional UDP check contacts a STUN server and cannot measure your call latency.
- **Web** opens Discord, the Roblox website or one HTTPS hostname in a separate browser profile. The Roblox game client is outside this scope.
- **Performance** times 24 requests for a small image. It separates fresh clients from a shared client. Medians and p95 use successful requests only.
- **Privacy** settings control DNS lookups. Your IP address remains visible. Other local processes can access the selected destinations through the open port. The encrypted DNS provider may receive hostnames. Select **Yalnızca sistem DNS’i** for system DNS only.

Turna stores built-in target preferences locally. It keeps custom sites and test results out of the settings file. The browser profile can retain cookies and sign-in state.

## Build

Use Windows x64 and the .NET 10 SDK. Packaging requires PowerShell 7.2 or later.

```powershell
dotnet build Turna.slnx -c Release
dotnet run --project tests/Turna.Tests -c Release --no-build
./scripts/package.ps1
```
