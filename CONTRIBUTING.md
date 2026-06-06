# Contributing

## Setup

Install the .NET SDK version described in `global.json`, then restore the solution:

```powershell
dotnet restore Winlight.sln
```

## Validation

Run these commands before sending changes:

```powershell
dotnet build Winlight.sln -c Release --no-restore
dotnet test Winlight.sln -c Release --no-restore --no-build
dotnet list Winlight.sln package --vulnerable --include-transitive
```

## Guidelines

- Keep changes scoped to the feature or bug being addressed.
- Preserve local-first behavior and avoid network dependencies unless they are clearly documented and optional.
- Do not index file contents without explicit user consent and updated privacy documentation.
- Avoid enabling startup behavior by default.
- Add or update tests for search, indexing, persistence, and ranking behavior.

