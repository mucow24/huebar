# Testing Policy

HueBar is small, but the logic that talks to the bridge and persists your credentials
is exactly the kind of thing that breaks silently. This policy keeps that logic honest.

## The rules

1. **All significant logic must be covered by unit and/or integration tests.**
   "Significant" = anything with a branch, a transformation, a parse, or an I/O contract:
   the API client, the room/scene mapper, settings persistence, the pairing loop. Pure UI
   glue (drawing, layout, event wiring) is exempt — see [What we don't test](#what-we-dont-test-and-why).

2. **Tests accompany their code change.** A commit or PR that adds or changes significant
   logic includes the tests for it in the *same* change. "I'll add tests later" is how
   later never comes. CI enforces this by running the suite on every PR.

3. **Use TDD as much as reasonably possible.** For new logic, write the failing test
   first, watch it fail for the right reason, then make it pass. For pre-existing
   untested code, add characterization tests that pin the current *intended* behavior.

4. **No bullshit tests.** A red test must fail *because the behavior under test is wrong*,
   not because a type doesn't exist yet or a module failed to load. "The class I haven't
   written won't compile ⇒ red" is **not** a real red — it proves nothing about the
   feature. Before trusting any red, confirm it is asserting the actual bug or feature and
   would go green only when that behavior is correct. Likewise, don't assert on
   implementation trivia (private field names, call counts that don't matter) — assert on
   observable behavior.

## Where tests live

All logic worth testing lives in **`HueBar.Core`** (a plain `net10.0` library with no
UI-toolkit dependency), so the whole suite runs headlessly on any OS.

- Test project: [`HueBar.Tests`](HueBar.Tests) — [xUnit](https://xunit.net/).
- Run locally: `dotnet test HueBar.sln`
- The suite is a **required status check** on `main` (see [`.github/workflows/ci.yml`](.github/workflows/ci.yml)).
  A PR cannot merge until it passes.

## What we test

| Area | Type | What's covered |
|------|------|----------------|
| `RoomSceneMapper` | unit | Room/Zone filtering, scene→group attachment, sorting, `includeZones` |
| `HueClient` | integration* | Every HTTP method via a fake `HttpMessageHandler`: happy paths, `HueApiException` on error arrays, link-button (type 101), network failure, malformed bodies, and the best-effort `/config` name+id fetch (null on error array / network failure) |
| `AppSettings` | unit | The bridge list + active-bridge pointer (add / re-pair / switch / forget), `IsConnected` via the active bridge, legacy single-bridge → list migration, JSON round-trip, and corrupt/missing-file recovery |
| `BridgePairing` | unit | The retry-until-link-pressed / timeout / bridge-error loop, with an injected clock so it runs instantly |
| `PairResult` / models | unit | Factory methods, `LinkButtonNotPressed`, `[JsonPropertyName]` wiring against real bridge JSON shapes |
| `RoomIconMapper` | unit | The room-class → icon table: that every one of Hue's forty documented `class` values maps to an icon, that the table contains nothing Hue doesn't define (a typo'd key would match nothing while its class fell silently to the fallback), that all forty icons are distinct, case- and whitespace-tolerance, and that anything unclassified — every Zone, every unknown class — lands on `LightGroup` rather than on nothing |
| `TrayMenuModel` | unit | The tray menu's *shape* in every state: the disconnected / no-rooms / rooms branches, a submenu per room with its scenes plus "All off", the ids each command carries, the "Exit is last" and "Settings always reachable" invariants, separator placement, and labels staying verbatim (a room called `Mum & Dad's` must not gain a second ampersand) |

\* "integration" here = the client exercised end-to-end against a stubbed transport, not
the happy-path-only "does it return non-null" variety.

## What we don't test, and why

Being explicit here *is* part of "no bullshit tests" — we don't write hollow tests just to
raise a coverage number on code where the test would assert nothing meaningful:

- **`IconFactory`** — runtime GDI+ drawing. There is no behavioral contract to assert
  beyond "it produced an icon"; a pixel-diff test would be brittle and prove little.
- **`TrayIcon`** — `Shell_NotifyIcon` interop and the anchor window that hosts the flyout.
  Every interesting line is a P/Invoke or a window-message branch; none of it runs without a
  real shell, and a mock of `Shell_NotifyIcon` would only assert that we called the function
  we just wrote a call to. This is verified by running the app: the icon appears, the menu
  opens from both mouse and keyboard, and Exit removes the icon.
- **`TrayMenuFlyout`** — projection of `TrayMenuNode` onto WinUI controls. It is a `switch`
  with one arm per node type and no decisions of its own; the decisions live in
  `TrayMenuModel`, which *is* tested. Note it throws on an unknown node type rather than
  silently dropping it, so a model change that outgrows this layer fails loudly.
- **`RoomIconGeometry`** — vector path data plus one coordinate transform. The data is generated
  verbatim from Google's SVGs rather than typed, so there is no transcription to assert; the
  transform is geometry, and a unit test asserting the same arithmetic it performs would prove
  nothing. It is verified instead by rendering every icon headlessly and checking the result is
  in-bounds and the right way up — which is what caught that Material's grid has its origin at the
  bottom. Note `For` throws on a `RoomIcon` with no artwork rather than returning null, so a member
  added without a path fails loudly instead of leaving a hole in the icon column.
- **`App` / `SettingsWindow` (WinUI)** — UI shells and event wiring. The *logic* they used to
  contain has been extracted into Core and is tested there: the pairing loop in
  `BridgePairing`, the menu's shape in `TrayMenuModel`. What remains is presentation and
  wiring switch/forget/connect to the tested `AppSettings` methods.
- **Theming** — there is nothing to test. WinUI resolves light/dark, high contrast and the
  accent color from the system. The hand-authored palettes this project used to carry (and
  test for contrast) are gone precisely because the OS now supplies them.

- **Trim survival of the WinUI layer** — the suite is Core-only and headless, so it structurally
  cannot see a trimming regression in the UI assemblies. This is not theoretical: a trimmed
  single-file publish strips WinUI's concrete geometry projections, which
  `RoomIconGeometry.For` resolves by name, and every test still passes. `HueBar.Core` is
  `IsTrimmable`, so a reflecting JSON call there fails the build — but nothing equivalent guards
  the WinUI side. **A trimmed release therefore requires a manual pass against a real bridge:**
  open the tray menu, confirm room icons render, open a room submenu, activate a scene, and use
  "All off". The release build ships untrimmed for exactly this reason; see
  [README](README.md#why-the-release-build-is-not-trimmed).

If logic worth testing grows inside any of these, extract it into `HueBar.Core` and test
it there, rather than reaching into the UI to test it in place.
