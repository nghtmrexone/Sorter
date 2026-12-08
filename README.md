# Sorter

Sorter is a lightweight Windows desktop app that organizes files into folders based on their formats. It can sort files once, watch tracked folders for new downloads, or apply a temporary one-time sort to a folder opened from File Explorer.

## Download

Get **SorterSetup.exe** from the [GitHub Releases](../../releases) page and run it. Choose a parent folder in setup; Sorter creates a `Sorter` subfolder there. The default is `%LOCALAPPDATA%\Programs\Sorter`. If you choose a protected system folder, Windows may ask for administrator permission. Sorter's settings remain in `%LOCALAPPDATA%\SorterDesktop` so they stay writable regardless of the program location.

Setup adds the installation folder to the current user's `PATH`, registers the `sorter` command, adds Start menu shortcuts for Sorter and **Uninstall Sorter**, and adds **Open in Sorter** to File Explorer folders. You can also uninstall from Windows **Installed apps**.

Uninstall removes the program and its Windows integrations. Your tracked-folder settings are kept by default; the uninstaller offers an option to remove them too.

After installation, open a new Command Prompt or PowerShell window and run:

```text
sorter
```

You can also type `sorter` into File Explorer's address bar while viewing a folder. Sorter opens that folder; if it is not tracked yet, you can add it or perform a temporary one-time sort.

> Windows includes the .NET Framework 4.x runtime required by this build. If Sorter does not start, install or repair the .NET Framework 4.8 runtime and try again.

## Default folders

The default profile follows the IDM category names:

| Category | Example formats |
| --- | --- |
| Compressed | ZIP, RAR, 7Z, TAR, ISO |
| Documents | PDF, DOCX, XLSX, PPTX, TXT |
| Program | EXE, MSI, BAT, PS1, JAR |
| Music | MP3, WAV, FLAC, AAC |
| Video | MP4, MKV, AVI, MOV |
| Others | Any remaining supported file type |

The default profile also includes Images and Design as optional format groups in the profile editor. Change the profile, destination folder names, or extensions in Sorter's sorting options.

## Usage

- Add directories you want to manage from the home page. Give long paths a short display name if you prefer.
- Double-click a directory to view it.
- Use **Sort now** to organize its current files.
- Enable automatic sorting and choose when it runs. Sorter waits for new files to finish downloading and skips common temporary download extensions.
- Set ignored file or folder names and customize format groups for each tracked directory.
- Open an untracked folder from Explorer to choose a one-time sort without adding it to your list.
- Use the sun and moon control to switch themes.

Sorter sorts files in the selected directory's top level. It does not recursively reorganize nested folders. Existing files with the same name are kept; the moved file receives a numbered suffix instead of overwriting them.

## Building from source

The project targets Windows Forms on .NET Framework 4.8. Open `Sorter.csproj` in Visual Studio on Windows with the .NET desktop development workload installed, or build it with MSBuild:

```powershell
msbuild Sorter.csproj /p:Configuration=Release
```

The release setup executable is built from `Sorter.cs` as a Windows GUI executable and embedded with `Sorter.ico`. Launching the executable named `SorterSetup.exe` runs setup mode; after installation, the installed copy runs the normal app.

## Test files

Generate sample files in a scratch directory with:

```powershell
.
tools\create_test_files.ps1 -Path "$env:TEMP\SorterTest"
```

Then open that folder in Sorter and test a one-time sort. Review the target folder before using automatic sorting on real downloads.

## Privacy and safety

Sorter runs locally. Folder settings are stored in `%LOCALAPPDATA%\SorterDesktop\folders.xml`. Automatic sorting is optional and can be turned off per directory. The app watches configured folders only when automatic sorting is enabled.

This is a vibe-coded project. It is provided as-is, without warranty. Use it at your own risk, and test it with disposable files before relying on it with important data.

## License

No license has been added yet. All rights reserved unless the repository owner adds a license specifying otherwise.
