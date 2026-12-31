# Financial calculation tests

Run from the repository root:

```powershell
dotnet test Tests/CalculationTests/CalculationTests.csproj -c Release
```

FsCheck generates 1,000 cases per property and reports a reproducible seed and a reduced failing input.
The tests call the existing production C# models and return allocator, not copies of their implementation.
They cover partial returns, invoice due, mixed tender sales expense summaries, commission and old battery payouts, and cash closing.
Fixed examples cover the approved 449 KD footer, missing opening and rounding boundaries.

These are in-memory tests only. They do not replace SQL posting, migration, browser or PDF acceptance tests.
The test project and packages are excluded from the web application's build/publish items.
