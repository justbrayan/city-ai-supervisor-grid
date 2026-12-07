# Headless checks for the Unity core (no Unity needed)

`dotnet run --project Headless/Runner` compiles `Assets/Scripts/Core` as .NET Standard 2.1 / C# 9 (what Unity 6 uses) and runs the
first-slice acceptance checks on the real map files in `Assets/StreamingAssets/Map`. The same checks exist as Unity EditMode tests
(`Assets/Tests/EditMode/FirstSliceTests.cs`). Unity ignores this folder (it is outside `Assets/`).
