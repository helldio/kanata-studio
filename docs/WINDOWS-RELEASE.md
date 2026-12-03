# Windows and WinGet releases

Kanata Studio ships as a self-contained Windows x64 Inno Setup installer for the current user. The WinGet package ID is `helldio.KanataStudio`. Keep the Inno Setup `AppId` and corresponding `ProductCode` stable across releases so Windows and WinGet can identify upgrades. [WinGet manifest format](https://learn.microsoft.com/windows/package-manager/package/manifest)

## Build a release candidate

Run the [project checks](../README.md#run-the-checks) and build from a clean, full Git checkout of the release commit. Use Windows, PowerShell 7, the .NET 10 SDK, and Inno Setup 6. The script uses the standard Inno Setup 6 install location. Pass `-IsccPath` with the path to `ISCC.exe` if the compiler is elsewhere. [Inno Setup downloads](https://jrsoftware.org/inno-setup/downloads)

```powershell
./packaging/windows/Build-Release.ps1
```

The **Build Windows release candidate** GitHub Actions workflow can also build the selected ref. Download its `kanata-studio-windows-release` artifact and use the version directory inside it.

The build uses the Git-derived version for the app, installer, and manifests. Each candidate contains `KanataStudio-<version>-win-x64-setup.exe` and the three WinGet manifests under `manifests/h/helldio/KanataStudio/<version>/`. Local builds write the candidate to `artifacts/windows-release/<version>/`. The installer manifest records the SHA-256 of that candidate's installer.

The installer includes Studio's license, the bundled dependencies' license files, and notices from [upstream packages that omit their license text](../packaging/windows/notices/). Review the shipped notices when updating dependencies.

## Validate the candidate

1. Run `winget validate` against the directory containing the three generated YAML files.
2. On a clean x64 Windows test system, install as a standard user and launch **Kanata Studio** from the Start menu. Confirm the version in **Settings → About Kanata Studio…** and open a test `.kbd` profile. Check the silent install with `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART` and confirm the installed version in Windows' app list.
3. For updates, install the previous release first and confirm the candidate updates the existing entry. Confirm a test profile stored outside the installation directory survives the upgrade and uninstall.

## Publish and submit

1. Create the GitHub release with tag `v<version>` on the commit used to build the candidate. Attach the tested `.exe` as a public release asset. Retain those exact bytes so they match the hash in the manifest. Keep the tag available as the corresponding source for the release.
2. Download the installer from the `InstallerUrl` in the generated manifest and compare `Get-FileHash -Algorithm SHA256` with `InstallerSha256`. On a disposable Windows test system with WinGet, enable local manifests from an elevated prompt with `winget settings --enable LocalManifestFiles`. As the test user, run `winget install --manifest <manifest-directory> --silent` against the generated YAML files and confirm WinGet can list and uninstall the package.
3. Add the generated `manifests/h/helldio/KanataStudio/<version>/` directory to a fork of `microsoft/winget-pkgs` and submit a pull request containing that version's three YAML files. After Microsoft accepts the PR and the catalog refreshes, verify `winget show --id helldio.KanataStudio --exact --source winget`. [Microsoft's submission and sandbox instructions](https://learn.microsoft.com/windows/package-manager/package/repository)
