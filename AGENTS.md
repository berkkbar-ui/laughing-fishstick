# Kick Off
Run `dotnet build -c Release` and `dotnet test -c Release --logger "console;verbosity=detailed"` at the root with .NET 8. Keep the 120 Hz rules, seeded randomness and metre/second math in src/FootballSim.Core independent of Godot. Preserve src/FootballSim.Tests contracts. Directory.Build.targets stages GLB fixtures under .build. The network contract lives in tools/network.

Use Godot 4.8 .NET. Keep presentation, camera, HUD, device input and audio in godot/. Run `dotnet build godot/FootballKickOff.csproj`, `godot --headless --path godot --import` and `godot --headless --path godot -- --smoke` and `godot --headless --path godot -- --scenarios` (deterministic gameplay-driven animation checks in godot/Scenarios.cs). Verify the Windows export separately. Rebuild venue GLBs with `blender --background --python tools/blender/generate_all.py`. Rebuild the five skinned footballers, Blender files and godot/Moves.cs with `blender --background --factory-startup --python tools/blender/footballer.py -- squad`. Commit Godot import settings and UID files, exclude .godot caches and build outputs. Keep automated release cleanup restricted to this workflow's own releases.

## Pull requests
Always open a pull request immediately after finishing any task, without asking for confirmation. If the task already has an open pull request, push the changes to that branch and share the PR link.
