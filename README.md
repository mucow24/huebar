# HueBar

A tiny Windows system-tray app for controlling Philips Hue lights. A white lightbulb icon
sits in your notification area; click it to pick a **room** → **scene**.

## Features (MVP)

- **Tray icon** — a simple white lightbulb, drawn at runtime (no image asset to ship).
- **Bridge setup** — auto-discover a bridge (or type its IP), then pair by pressing the bridge's
  physical link button. Needed only the first time you add a bridge.
- **Multiple bridges** — HueBar keeps a list of paired bridges. Add as many as you like and
  switch the active one from the settings panel *instantly* — no link-button press, because each
  bridge's key is already stored. Credentials are saved to `%AppData%\HueBar\settings.json`.
- **Rooms → scenes menu** — left- or right-click the tray icon to get a menu of the active
  bridge's rooms (and zones). Each room expands to its scenes; picking one activates it.
- **Room icons** — each room carries an icon matched to the *class* your bridge reports for it
  (Bedroom, Kitchen, Garden…), so renaming a room in the Hue app never changes its icon and
  non-English names work exactly as well. Zones get a generic light-group icon. The artwork is
  Google's Material Symbols, compiled into the app rather than shipped as a font — see
  [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
- **Light/dark** — nothing to configure. The menu and settings window are WinUI 3, so they
  follow your Windows app-theme setting, accent color and high-contrast mode automatically.

## Requirements

- Windows 10 version 1809 (build 17763) or later; Windows 11 recommended
- Two runtimes, both of which the installer below can satisfy:
  - [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
  - [Windows App Runtime 2.3](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads)
    — required by WinUI 3. Unlike .NET, this is **not** delivered by Windows Update, so it
    must be installed explicitly (or bundled; see [Publish](#publish-a-standalone-exe)).
- A Philips Hue bridge on the same network

## Project layout

| Project          | Target                          | Purpose                                                        |
|------------------|---------------------------------|----------------------------------------------------------------|
| `HueBar.Core`    | `net10.0`                       | Hue v1 API client, models, settings, room/scene mapper, tray menu model |
| `HueBar`         | `net10.0-windows10.0.19041.0`   | WinUI 3 shell: tray icon, `MenuFlyout`, settings window        |
| `HueBar.Tests`   | `net10.0`                       | Dependency-free test runner for the logic in Core              |

The API/mapping logic — and the tray menu's *shape* — live in `HueBar.Core` with **no**
UI-toolkit dependency, so they can be unit-tested headlessly. The WinUI layer only projects
that shape onto real system controls; it contains no drawing code and no styling.

## Build & run

```powershell
dotnet build HueBar.sln
dotnet run --project HueBar          # launches the tray app
dotnet test HueBar.sln               # runs the test suite (xUnit)
```

## Testing

The bridge/client/settings logic lives in `HueBar.Core` and is covered by an xUnit suite
in `HueBar.Tests`. The suite is a **required check** on `main` — PRs can't merge until it
passes. See [`TESTING.md`](TESTING.md) for the policy and what is (and isn't) tested.

## First run

1. The **Settings** window opens automatically.
2. Click **Discover** (or type the bridge IP), then **press the link button on top of your
   bridge** and click **Connect** within ~30 seconds.
3. Once connected, left- or right-click the tray icon to browse rooms and scenes.
4. Added a room or scene in the Hue app? Use **Refresh rooms & scenes** in the tray menu.
5. Have more than one bridge? Add each from **Settings…** (tray menu). They appear in a list;
   click a bridge to make it active — the switch is instant, with no button press.

## Publish a standalone .exe

Framework-dependent — smaller, but the target machine needs **both** the .NET 10 Desktop
Runtime and the Windows App Runtime installed. Without the latter the app exits at startup
with a "this application requires the Windows App Runtime" dialog:

```powershell
dotnet publish HueBar/HueBar.csproj -c Release -r win-x64 --self-contained false
```

Fully self-contained — nothing to pre-install, at the cost of size. This is the option to
use if you want to hand someone a folder and have it just run:

```powershell
dotnet publish HueBar/HueBar.csproj -c Release -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true
```

Both `WindowsAppSDKSelfContained` **and** `--self-contained` are needed: the first bundles
the Windows App Runtime, the second bundles .NET. Setting only one still leaves a
prerequisite behind.

> WinUI 3 does not support `PublishSingleFile`, so the output is a folder rather than a lone
> `.exe`.

Replace `win-x64` with `win-arm64` for Snapdragon machines; otherwise the app runs under
emulation.

The build lands in `HueBar\bin\Release\net10.0-windows10.0.19041.0\<rid>\publish\`. Drop a
shortcut to `HueBar.exe` in `shell:startup` to launch HueBar at login.

## Where's the icon?

Windows 11 puts newly registered tray icons in the **hidden** overflow by default. Click the
`^` chevron next to the clock and drag the lightbulb onto the taskbar to keep it visible.
This is a per-user shell setting; no app can opt itself out of it.

## Notes on the Hue API

Uses the Hue **local API v1**, over HTTPS:

- Discovery: `GET https://discovery.meethue.com/`
- Pair: `POST https://<bridge>/api` with `{"devicetype":"huebar#windows"}` (needs link button)
- Rooms: `GET https://<bridge>/api/<key>/groups` (`type: "Room"` / `"Zone"`)
- Scenes: `GET https://<bridge>/api/<key>/scenes` (`GroupScene`s link to a room via `group`)
- Activate: `PUT https://<bridge>/api/<key>/groups/<id>/action` with `{"scene":"<id>"}`

### Why HTTPS, and how the certificate is checked

Signify have said plain HTTP will be blocked once every bridge carries a signed certificate
([New Hue API](https://developers.meethue.com/new-hue-api/)), so HTTP was a shrinking runway
regardless of which API version we're on.

Bridges are reached by IP, and a bridge's certificate names its **bridge id** rather than any
address — so the platform's own hostname check can never pass, and it is *replaced* rather than
suppressed. `BridgeCertificateValidator` checks two things instead:

1. the certificate chains to one of Signify's two published root CAs, both inlined in
   `HueRootCertificates`; and
2. its common name is the bridge id pinned to that address.

Only Signify can issue a certificate that satisfies (1), and they only issue them to Hue bridges,
so (1) alone establishes "this is a genuine bridge". (2) establishes *which* one.

Two roots, not one: an active CA (`CN=root-bridge`) and a published successor
(`CN=Hue Root CA 01`). Trusting only the active one produces an app that works until the day a
bridge starts presenting the other.

Bridge ids are compared case-insensitively: cloud discovery reports them lower case and the
bridge's own `/config` reports them upper case, so a case-sensitive check would reject a bridge
purely on where its id came from.

**First contact.** Pairing an address typed by hand has no id to check against yet. `BridgeHttp`
opens a short first-contact window on that one address where (1) still applies but (2) is deferred:
a genuine bridge is required, but not a specific one — the user picked which by typing the address.
After pairing, the certificate's name and `/config`'s `bridgeid` are compared, and pairing is
refused if they disagree. Self-issued certificates are never accepted at first contact.

Pins and the saved bridge list are moved together through `BridgeDirectory`, so forgetting a bridge
cannot leave its identity guarding an address that a replacement bridge later occupies.
