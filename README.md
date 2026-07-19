# WinToolKit

WinToolKit is a Windows-native toolbox shell for everyday productivity utilities.

The current MVP includes:

- 待办事项: manage local `todo.txt` / `done.txt` files, add custom text tabs, add, complete, delete, search, and archive tasks.
- 更多: notes plus a few planned tool slots for future expansion.

## Requirements

- Windows 10 or later
- .NET 10 SDK

## Run

```powershell
dotnet run --project .\src\WinToolKit\WinToolKit.csproj
```

Todo and notes data are stored under `%LOCALAPPDATA%\WinToolKit`.
The default todo files are stored under `%LOCALAPPDATA%\WinToolKit\todos`, unless an existing `%USERPROFILE%\Documents\sleek\todo.txt` is found.
