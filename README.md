# FSInfo

FSInfo is a lightweight, read-only Windows viewer for short notes and configuration information
stored in Rich Text Format (RTF).

## Usage

Place `FSInfo.rtf` in the same folder as `FSInfo.exe` and run the executable.
Keep the included `Resources.dll` beside the executable. Choose a build compatible with the .NET
Framework installed on your system.

The main window starts at 300 × 300 pixels, including its frame, and grows to fit the document within
the monitor's work area. Mouse wheel scrolling moves in discrete steps.

Starting the same executable again brings its window to the foreground. Copies in different folders
can run independently.

Right-click the document to copy the selection, select all, search, print, or open About. The same
Find window follows the active text in the viewer, About, and Help. It supports whole-word searches
and regular expressions.

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| Ctrl+A | Select all text. |
| Ctrl+C | Copy the selection and trim surrounding whitespace. |
| Ctrl+F | Open Find. |
| F3 | Find the next match in the current search direction. |
| Shift+F3 | Find the next match in the opposite direction. |
| Ctrl+P | Print the document. |
| Ctrl+W | Toggle word wrap. |
| F1 | Open built-in Help. |
| Esc | Close the viewer. |

## Building

Open `FSInfo.sln` in Visual Studio 2015 and use the **x86** configuration. Install the reference
assemblies for all four targets to build the complete solution. The shared source files are in
`FSInfo.Net48`. The .NET Framework 4.0 Client Profile, 3.5 Client Profile, and 2.0 projects link to them.

The shared `prepare.ps1` extracts application icon index 9 from `Resources\Resources.dll` during
the build. The Find window uses icon index 8. The short built-in Help text is stored in `Program.cs`.

The .NET Framework 4.8 build uses the modern print dialog when available. The older targets use
the classic Windows print dialog.

Build all four projects in **Release**, then run `PackageRelease.ps1` to package the executables
and the MIT license.

## License

FSInfo is licensed under the MIT License. [Full license text](license.txt)
