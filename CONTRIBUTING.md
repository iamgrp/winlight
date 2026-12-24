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
dotnet restore Winlight.UiTests
dotnet list Winlight.sln package --vulnerable --include-transitive
```

After changing anything about the window, also run the user interface tests:

```powershell
dotnet test Winlight.UiTests -c Release
```

They open the real app for about a minute, with their own data. Leave the mouse and keyboard alone meanwhile, because the
launcher closes when you click elsewhere.

`LayoutTests` compares the window with the files in `Winlight.UiTests/ApprovedLayouts`. A failure means the look changed. If a
person has agreed to the new look, accept it and commit the changed files:

```powershell
$env:WINLIGHT_APPROVE_LAYOUT = "1"
dotnet test Winlight.UiTests -c Release --filter LayoutTests
Remove-Item Env:WINLIGHT_APPROVE_LAYOUT
```

## Guidelines

- Keep changes scoped to the feature or bug being addressed.
- Preserve local-first behavior and avoid network dependencies unless they are clearly documented and optional.
- Do not index file contents without explicit user consent and updated privacy documentation.
- Avoid enabling startup behavior by default.
- Add or update tests for search, indexing, persistence, ranking, and user interface behavior.
- Do not change the approved layouts to make a test pass. Change them only when a person has agreed to the new look.

