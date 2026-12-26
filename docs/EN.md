<p align="center"><img src="images/turna.svg" width="80" alt=""></p>

# Turna for Windows

Turna launches Discord Desktop and checks its update service, API, gateway and CDN separately. It also supports Discord Web, the Roblox website and an exact HTTPS hostname. The Windows interface is in Turkish.

**[Download the Windows x64 preview](https://github.com/ShingaDev/Turna/releases/download/v0.2.0-preview.1/Turna-0.2.0-preview.1-win-x64.zip)** · [Checksums and release notes](https://github.com/ShingaDev/Turna/releases/tag/v0.2.0-preview.1) · [Türkçe](../README.md)

![Turna home screen](images/home.png)

## Start Discord

1. Verify the ZIP against `SHA256SUMS.txt`, extract it and run `Turna.exe` as a normal user. The unsigned preview includes the .NET runtime.
2. Choose **Discord’u aç**. If Discord is already running, quit it from the system tray. Turna waits up to 90 seconds for it to exit and then relaunches it.
3. **Discord geçidi açık** indicates that a desktop gateway connection is open. Leave Turna running. When finished, quit Discord, then select **Oturumu durdur**.

For web access, choose **Oturumu başlat → Web**. Edge or Chrome opens in a separate profile. Cookies may persist under `%LOCALAPPDATA%\Turna\Browser`.

## If the updater keeps retrying

Some Windows Discord builds ignore application proxy settings during updates. Leave the updater running and choose **Geçici onarımı başlat** if necessary. The optional helper requests Windows administrator consent. It temporarily maps **only** `updates.discord.com` to `127.0.0.27` in the Windows hosts file for all users. This requires an available local port 443 and a validated route using encrypted DNS.

The mapping is removed after five seconds of desktop gateway activity, after three minutes, when the session stops or when you select **Geri al**. If a hard shutdown interrupts cleanup, use **Ayarlar → Geçici kaydı temizle**. Existing entries for the update host are left untouched.

## Scope

- Voice signaling can use the local proxy. Discord sends media directly over UDP. A blocked UDP path can still prevent a call. The optional Cloudflare STUN test measures a UDP round trip without using the microphone.
- Built-in checks rank working paths by successful TLS handshakes and then by median connection time. A custom site uses the first working method. Timing a small HTTPS transfer does not measure voice or game latency.
- Turna installs no driver, service or root certificate and leaves system DNS and firewall settings unchanged. Selected hostnames may be sent to Cloudflare or Google. The system-only DNS option disables those lookups.
- Other local programs can access the active loopback listeners. Turna does not hide your IP address. It does not cover the Roblox game client.
- Under **Ölçümler** you can export a redacted PNG or JSON report. Turna does not upload diagnostic reports.

## Build

Use Windows x64, .NET 10 SDK and PowerShell 7.2 or newer.

```powershell
dotnet build Turna.slnx -c Release
dotnet run --project tests/Turna.Tests -c Release
./scripts/package.ps1
```

[Architecture](TASARIM.md) · [Testing](OLCUM.md) · [MIT](../LICENSE)
