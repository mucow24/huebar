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
- **Scene colour swatches** — each scene shows a small circle of the colours it actually sets,
  swept corner to corner, so a scene can be found by eye ("the pink one") without reading names.
  The colours come from the scene's own palette, converted from CIE xy to sRGB; Hue's built-in
  scenes carry no palette, so those fall back to what the scene does to each lamp.
- **Room and zone icons** — each entry carries an icon matched to the *archetype* your bridge
  reports for it (`bedroom`, `kitchen`, `garden`…), so renaming it in the Hue app never changes its
  icon and non-English names work exactly as well. Zones are archetyped too, so they get real icons
  rather than a generic one. The artwork is Google's Material Symbols, compiled into the app rather
  than shipped as a font — see [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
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
| `HueBar.Core`    | `net10.0`                       | Hue v2 API client, models, settings, area/scene mapper, tray menu model |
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

To cut a release, double-click [`release.bat`](release.bat) in the repo root. It runs the test
suite, publishes a self-contained single-file exe (~87 MB), and drops it in `publish\` named after
the commit it was built from — e.g. `publish\HueBar-127c5b1.exe`. That one file is the entire app.
Pass `arm64` as an argument to target Snapdragon machines; if the working tree has uncommitted
changes the filename picks up a `-dirty` suffix.

The rest of this section covers the underlying `dotnet publish` invocations.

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

Single file — one `.exe` with nothing beside it, which is what [`release.bat`](release.bat)
produces:

```powershell
dotnet publish HueBar/HueBar.csproj -c Release -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true -p:PublishSingleFile=true -p:EnableMsixTooling=true
```

`EnableMsixTooling` is not optional here: the Windows App SDK's single-file targets refuse to
build without it, because it is what embeds `resources.pri` — the Fluent control styles — into
the exe rather than leaving it loose on disk. Omitting it fails the publish outright.

`release.bat` also passes `-p:EnableCompressionInSingleFile=true`, which shrinks the result from
215 MB to 87 MB. Microsoft documents compression as a startup-time cost, but that describes the
default mode where assemblies are decompressed in memory; single-file WinUI forces
`IncludeAllContentForSelfExtract`, which writes the bundle to disk before the app starts, so the
smaller file measured *faster* to launch (~1.5 s warm, ~3.1 s cold) rather than slower.

### Why the release build is not trimmed

`-p:PublishTrimmed=true` takes the exe from 87 MB to ~53 MB, and it is tempting. **Don't add it
without reading this.**

`PublishSingleFile` trims far more aggressively than a folder publish does. Measured on the
actual shipped artifact, a trimmed single-file build strips `Microsoft.WinUI.dll` from 7 MB to
303 KB and removes every concrete geometry projection — `PathGeometry`, `GeometryGroup`,
`RectangleGeometry` and friends — leaving only the abstract `Geometry` base.
[`AreaIconGeometry.For`](HueBar/AreaIconGeometry.cs) resolves one of those by name through
`XamlBindingHelper.ConvertValue`, and it runs for every room submenu. Nothing catches this at
build time, and the Core-only test suite structurally cannot see it. (Note the same check against
a *folder* publish shows `Microsoft.WinUI.dll` untouched at 7 MB — measure the real artifact, not
the folder.)

If you want the size back, root the WinUI assemblies so the trimmer leaves them whole:

```xml
<ItemGroup Condition="'$(PublishTrimmed)'=='true'">
  <TrimmerRootAssembly Include="Microsoft.WinUI" />
  <TrimmerRootAssembly Include="Microsoft.Windows.SDK.NET" />
  <TrimmerRootAssembly Include="WinRT.Runtime" />
</ItemGroup>
```

That lands around 61 MB. WinUI's XAML layer resolves types by name, so it cannot be
member-trimmed. Before shipping such a build, run it against a real bridge and click through the
tray menu, room icons, a room submenu, scene activation and "All off" — startup succeeding proves
nothing about those paths.

### JSON must stay source-generated

Trimming removes code nothing statically references, which is why reflection-based
`System.Text.Json` cannot survive it: the trimmer cannot see that a model's properties are only
reached by reflection, so it strips them and deserialization quietly returns objects with null
fields. Nothing throws; the app just stops seeing your bridges.

Every JSON call in `HueBar.Core` therefore goes through the source-generated contexts in
[`JsonContexts.cs`](HueBar.Core/JsonContexts.cs). `HueBar.Core` sets `<IsTrimmable>true</IsTrimmable>`
so this is enforced: **a plain `JsonSerializer.Serialize`/`Deserialize` call fails the ordinary
`dotnet build` with `IL2026`**, not just a trimmed publish. Route it through a context rather than
suppressing the warning.

Replace `win-x64` with `win-arm64` for Snapdragon machines; otherwise the app runs under
emulation.

These land in `HueBar\bin\Release\net10.0-windows10.0.19041.0\<rid>\publish\`; `release.bat`
collects its exe into `publish\` at the repo root instead. Drop a shortcut to `HueBar.exe` in
`shell:startup` to launch HueBar at login.

## Where's the icon?

Windows 11 puts newly registered tray icons in the **hidden** overflow by default. Click the
`^` chevron next to the clock and drag the lightbulb onto the taskbar to keep it visible.
This is a per-user shell setting; no app can opt itself out of it.

## Notes on the Hue API

Uses the Hue **local API v2** (CLIP over HTTPS). The application key travels in a
`hue-application-key` header rather than in the path:

- Discovery: `GET https://discovery.meethue.com/` — a cloud endpoint older than either API
- Pair: `POST https://<bridge>/api` with `{"devicetype":"huebar#windows"}` (needs link button)
- Rooms / zones: `GET https://<bridge>/clip/v2/resource/room` and `/zone`
- Scenes: `GET https://<bridge>/clip/v2/resource/scene` — each names its area via `group.rid`
- Activate: `PUT https://<bridge>/clip/v2/resource/scene/<id>` with `{"recall":{"action":"active"}}`
- All off: `PUT https://<bridge>/clip/v2/resource/grouped_light/<id>` with `{"on":{"on":false}}`
- Bridge identity: `GET https://<bridge>/clip/v2/resource/bridge` → `bridge_id`

Two things about v2 that shape the code. Every response is the same envelope —
`{"errors":[…],"data":[…]}` — so failure arrives as a populated `errors` array rather than as a
differently-shaped body, and resources carry their own id instead of being keyed by one. And a
room or zone is switched through its `grouped_light` **service**, whose id is not the area's id.

Pairing is the one call that is not v2: Signify kept `POST /api` as the v2 onboarding route, and
the `username` it returns becomes the `hue-application-key`. That is their design, not a leftover.

Rooms and zones are structurally identical in v2 — same fields, same archetype vocabulary, one
`grouped_light` each — so HueBar models them as a single `Area` rather than forcing them apart the
way v1 required. Zones consequently get proper icons, which under v1 they could not.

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
bridge's own `the bridge resource` reports them upper case, so a case-sensitive check would reject a bridge
purely on where its id came from.

**First contact.** Pairing an address typed by hand has no id to check against yet. `BridgeHttp`
opens a short first-contact window on that one address where (1) still applies but (2) is deferred:
a genuine bridge is required, but not a specific one — the user picked which by typing the address.
After pairing, the certificate's name and `the bridge resource`'s `bridgeid` are compared, and pairing is
refused if they disagree. Self-signed certificates are never accepted at first contact.

What first contact does **not** defend against: an on-path attacker who owns a genuine Hue bridge.
Their certificate chains to Signify's root and their `bridgeid` agrees with it, because both claims
come from real hardware they hold — so both checks pass. This is inherent to having no id to pin
against the first time you meet an address, and it is bounded by the user typing that address on
their own network. It ends the moment pairing completes: from then on the id is pinned, and the
same attacker is refused. Closing it entirely would mean having the user type the bridge id printed
on the device and requiring the certificate to match, which is not currently implemented.

Bridge certificates are issued directly by the root today, so the chain is two elements. Any
certificates a bridge sends alongside its leaf are still passed to the chain builder as path
candidates, so issuance through an intermediate would keep working rather than failing everywhere
at once. They confer no trust of their own — the path must still end at one of the roots above.

Pins and the saved bridge list are moved together through `BridgeDirectory`, so forgetting a bridge
cannot leave its identity guarding an address that a replacement bridge later occupies.
