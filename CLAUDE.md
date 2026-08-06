# HueBar — notes for agents

Small Windows tray app for Philips Hue. Three projects:

- `HueBar.Core` (`net10.0`) — all testable logic: Hue API client, models, settings,
  room/scene mapper, pairing coordinator, tray menu model. **No** UI-toolkit dependency.
- `HueBar` (`net10.0-windows10.0.19041.0`) — WinUI 3 shell: tray icon + `MenuFlyout` +
  settings window. UI glue only.
- `HueBar.Tests` (`net10.0`) — xUnit suite over `HueBar.Core`.

## The menu is the system's, not ours

The tray menu is a real WinUI `MenuFlyout` and the settings window is stock WinUI controls.
Row metrics, hover shapes, corner radii, separators, chevrons, fonts, light/dark, high
contrast and the acrylic backdrop are **the OS's**. A previous iteration hand-painted an
imitation of the Windows 11 menu with a custom `ToolStripRenderer` full of eyeballed
constants; it was deleted, and it is not to come back.

If you find yourself writing a control template, a color palette, a hardcoded row height or
a corner radius to make something "look like Windows" — stop. Use the built-in style
(`{StaticResource AccentButtonStyle}`, `{ThemeResource TextFillColorSecondaryBrush}`, …).
Hand-drawn chrome is the specific failure mode this codebase has already paid for once.

**Content is not chrome.** This rule is about *how things are drawn*, not about *what goes in
them*. The room icons in `RoomIconGeometry` are vector artwork supplied to the system's own icon
column — WinUI still owns the column's width, alignment, tint and the row it sits in. Supplying an
icon, a label or a menu entry is ordinary work. Re-templating the row that holds it is not. Do not
read the paragraph above as a reason to strip the icons out.

## JSON in Core is source-generated, never reflected

Every `System.Text.Json` call in `HueBar.Core` goes through the generated contexts in
[`JsonContexts.cs`](HueBar.Core/JsonContexts.cs) — `HueJsonContext` for bridge wire types,
`AppSettingsJsonContext` for `settings.json`. Do **not** reach for `JsonSerializer.Deserialize<T>(json)`
or `Serialize(obj)`; add a `[JsonSerializable]` entry and use the `JsonTypeInfo` overload.

**Why:** reflection-based serialization cannot survive trimming. The trimmer can't see that a
model's properties are only reached by reflection, so it strips them and deserialization returns
objects with null fields — nothing throws, the app just stops seeing bridges, rooms and scenes.
`HueBar.Core` sets `<IsTrimmable>true</IsTrimmable>` so a reflecting call fails the ordinary build
with `IL2026`. Fix the call; don't suppress the warning.

Two consequences worth knowing: the serializer options live on the context attributes (not in a
`JsonSerializerOptions` field), and no naming policy is set on purpose — existing `settings.json`
files use the property names verbatim, so a camelCase policy would silently stop reading every
file already on disk.

## Testing policy — read before changing logic

This repo has an enforced testing policy: see [`TESTING.md`](TESTING.md). In short:

- All significant logic must be covered by tests, and the tests ship **in the same
  change** as the code.
- Prefer TDD; a red test must fail because the behavior is wrong, not because something
  doesn't compile yet. No hollow/"bullshit" tests.
- Testable logic belongs in `HueBar.Core` so it runs headlessly. If you find yourself
  wanting to test something inside the WinUI layer, extract it into Core first. The tray
  menu's *shape* lives in `TrayMenuModel` for exactly this reason; `TrayMenuFlyout` only
  projects it onto WinUI controls.

`dotnet test HueBar.sln` is a required status check on `main`; PRs cannot merge red.
