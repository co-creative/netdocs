# Target .NET 10 as well

## Why
The library targeted .NET 11 only, which shuts out applications on .NET 10, the long-term support release.

## What Changes
- `Net.Code.Pdf.Templating` targets `net10.0` and `net11.0`, from the same source without conditions.
- An empty stream (a blank page) is written without a filter: .NET 10 compresses nothing to nothing, which isn't valid Flate data.

## Non-goals
- .NET 8: it lacks APIs the library uses. The CLI, which stays on .NET 11: `dotnet run` and the tool have one target.

## Impact
- API: none. The package holds two builds. CI renders two examples with the .NET 10 build on the .NET 10 runtime and
  compares the bytes. Specs: `package-release`.
