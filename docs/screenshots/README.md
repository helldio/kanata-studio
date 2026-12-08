# README screenshots

These PNGs are unmodified captures of the application rendered by the Avalonia
headless tests. They are tracked here so the public README can display them;
the complete test output under `artifacts/screenshots/` remains ignored.

To refresh the showcase, run this command from the repository root with the
.NET 10 SDK:

```sh
dotnet test tests/KanataStudio.Checks/Screenshots/KanataStudio.Screenshots.csproj
```

Inspect the generated images at full size for readable labels, alignment, and
clipped or overlapping controls before copying these files:

| Generated file in `artifacts/screenshots/` | Published file in this directory |
| --- | --- |
| `01-main-window.png` | `workspace.png` |
| `31-layout-thinkpad-abnt.png` | `thinkpad-abnt.png` |
| `19-action-tap-hold.png` | `tap-hold.png` |
| `03-settings-modal.png` | `profile-settings.png` |
| `23-source-editor.png` | `native-source.png` |

No display server or installed Kanata executable is needed for this command.
The captures show sample profiles, not a user's personal configuration.
