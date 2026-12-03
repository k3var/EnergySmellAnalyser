# Energy Smell Analyser

A Roslyn analyser that finds energy-wasting patterns in C# code, with code fixes and a WPF desktop app.

| Rule   | Detects                                         | Fix               |
|--------|-------------------------------------------------|-------------------|
| ESA001 | `string +=` inside a loop                       | Use StringBuilder |
| ESA002 | `Count() > 0` (and similar) instead of `Any()`  | Use Any()         |

## Requirements

- Windows (the desktop app uses WPF)
- [.NET 8 SDK](https://dotnet.microsoft.com/download) or later
- .NET Core 3.1 runtime, only needed to run the tests

## Run the desktop app

From the repository root:

```powershell
dotnet run --project EnergySmellAnalyser\EnergySmellAnalyser.App\EnergySmellAnalyser.App.csproj
```

Or open `EnergySmellAnalyser.slnx` in Visual Studio, set **EnergySmellAnalyser.App** as the startup project and press F5.

In the app:

1. Click **Browse…** and pick a folder of C# code, or paste a path and press **Analyse**. `bin` and `obj` folders are skipped.
2. Select a finding to see why it wastes energy and a before/after preview of the fix.
3. Click the fix button (for example **Use Any()**) to rewrite the file on disk. The folder is then analysed again.

The app reads files from disk, so save any edits (Ctrl+S) before analysing. While a folder is open, saving a `.cs` file in it refreshes the results automatically.

The energy figures in the detail panel are placeholders, not measurements.

## Run the tests

```powershell
dotnet test EnergySmellAnalyser\EnergySmellAnalyser.Test\EnergySmellAnalyser.Test.csproj
```

## Project layout

| Project                         | Purpose                                         |
|---------------------------------|-------------------------------------------------|
| `EnergySmellAnalyser`           | The analysers (ESA001, ESA002)                  |
| `EnergySmellAnalyser.CodeFixes` | Code fix providers for both rules               |
| `EnergySmellAnalyser.App`       | WPF app for scanning a folder and applying fixes |
| `EnergySmellAnalyser.Test`      | Unit tests for the analysers and fixes          |
| `EnergySmellAnalyser.Package`   | NuGet packaging                                 |
| `EnergySmellAnalyser.Vsix`      | Visual Studio extension                         |
