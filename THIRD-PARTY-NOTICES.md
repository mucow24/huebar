# Third-party notices

HueBar redistributes the following third-party material. Everything here is compiled into the
application binary; HueBar ships no third-party asset files.

---

## Material Symbols

Forty-one room icons, all in the Rounded style, are taken from Google's Material Symbols and
inlined as vector path data in [`HueBar/RoomIconGeometry.cs`](HueBar/RoomIconGeometry.cs) — one per
room class Hue documents, plus `light_group` for anything the bridge leaves unclassified. That file
names the source icon above each path.

- Project: <https://github.com/google/material-design-icons>
- License: Apache License 2.0
- License text: <https://www.apache.org/licenses/LICENSE-2.0>

The path data is reproduced verbatim from the project's `symbols/web/<name>/materialsymbolsrounded/`
SVGs; only a coordinate transform is applied at runtime, to map Material's 960-unit bottom-origin
grid onto the 16-unit top-origin grid WinUI's icon column uses. No glyph outline is altered.

```
Copyright the Material Symbols authors

Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

    https://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
```
